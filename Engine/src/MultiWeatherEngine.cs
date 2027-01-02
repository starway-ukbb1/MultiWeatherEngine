using System;
using System.IO;
using UnityEngine;
using SFS.World;
using SFS.WorldBase;
using SFS.World.Maps;
using SFS.Input;

[assembly: System.Reflection.AssemblyTitle("MultiWeatherEngine")]
[assembly: System.Reflection.AssemblyVersion("2.5.0.0")]
[assembly: System.Reflection.AssemblyCompany("starway")]
namespace MultiWeatherEngine
{
    public sealed class MultiWeatherEngineMod : ModLoader.Mod
    {
        public override string ModNameID => "MultiWeatherEngine";
        public override string DisplayName => "MultiWeatherEngine";
        public override string ModVersion => "2.5";
        public override string Author => "starway";
        public override string MinimumGameVersionNecessary => "1.7.00.0";
        public override string Description => "Dynamic skies, precipitation and optional winds. F7 调试  F8 气象条  F9 预报";
        public override void Load()
        {
            var root=new GameObject("MultiWeatherEngine Weather");
            UnityEngine.Object.DontDestroyOnLoad(root);
            root.AddComponent<WeatherController>().Initialize(ModFolder);
        }
    }

    [Serializable]
    internal sealed class Options
    {
        public bool enabled=true, hud=true, sound=true, flash=true, forces=true;
        public int quality=0, mode=0, seed=2001, large=0, meso=0;
        public bool station=true;
        public int synopticPower,localPower,funnel;
        internal int Key=>mode+10*large+1000*meso+100000*synopticPower+1000000*localPower+10000000*funnel;
        public float volume=.54f, windStrength=1f, period=210f;
        internal void Validate()
        {
            mode=Mathf.Clamp(mode,0,8); quality=Mathf.Clamp(quality,0,3);
            large=Mathf.Clamp(large,0,Pattern.LargeNames.Length-1);
            meso=Mathf.Clamp(meso,0,Pattern.MesoNames.Length-1);
            synopticPower=Mathf.Clamp(synopticPower,0,8);localPower=Mathf.Clamp(localPower,0,6);
            if(meso==(int)Meso.Tornado&&localPower==1)localPower=2;
            funnel=Mathf.Clamp(funnel,0,7);
            if(mode==0&&meso!=0)large=(int)Scale.Host((Large)large,(Meso)meso);
            if(large!=(int)Large.Typhoon)synopticPower=Math.Min(synopticPower,6);
            volume=Limit(volume,0,1,.54f); windStrength=Limit(windStrength,0,1,1f);
            period=Limit(period,30,3600,210);
        }
        static float Limit(float v,float min,float max,float other)=>
            float.IsNaN(v) || float.IsInfinity(v) ? other : Mathf.Clamp(v,min,max);
    }

    [DefaultExecutionOrder(1000)]
    public sealed partial class WeatherController : MonoBehaviour
    {
        internal Options settings=new Options();
        internal Weather current,column;
        internal Climate zone;
        internal int budget=2;
        internal bool inAir, failedSave;
        internal float height,above;
        internal Planet planet;
        string file;
        Weather target,visual;
        internal double angle; double terrainAngle;
        WeatherClock timeline;
        internal bool compressed;
        int seed;
        float air,terrainHeight,lastSample;
        bool terrainWet,terrainKnown;
        float FloorAt(double a,out bool sea){
            float raw=planet.data.hasTerrain?(float)planet.GetTerrainHeightAtAngle(a,false):0;
            sea=planet.data.hasWater&&raw<0;
            return sea?0:raw;
        }
        float frameMean=1f/60, slowTime,fastTime;
        bool reset=true,rendering;
        Sky sky;
        CloudBelts belts;
        Ambience ambience;
        Panel panel;
        internal readonly Station station=new Station();
        Site surface;
        internal SurfaceGrid grid;
        internal Snapshot field;
        internal Scenario choice;
        bool anchorPending=true,insert,retune,clearManual;
        int group,revision;
        internal Weather flightWeather;
        internal double forceTime,forceAngle;
        internal float forceAltitude,forceAgl;
        internal Vector2 applied;
        sealed class WindCache {
            internal double angle;
            internal bool wet;
            internal float floor,next,width,length,depth;
            internal int count;
            internal bool surveyed;
            internal Vector2 lastWind;
            internal double lastTime;
        }
        System.Runtime.CompilerServices.ConditionalWeakTable<Rigidbody2D,WindCache> bodies=new System.Runtime.CompilerServices.ConditionalWeakTable<Rigidbody2D,WindCache>();
        void ResetBodies()=>bodies=new System.Runtime.CompilerServices.ConditionalWeakTable<Rigidbody2D,WindCache>();
        OrbitalClouds far;
        internal readonly GiantClouds bands=new GiantClouds();
        Texture2D atlas;
        Texture2D Atlas => atlas?atlas:(atlas=SkyBatch.LoadAtlas());

        internal void Initialize(string folder)
        {
            file=Path.Combine(folder,"settings.json");
            var source=File.Exists(file)?file:Path.Combine(folder,"..","Cirrus","settings.json");
            if(File.Exists(source))
            {
                try { JsonUtility.FromJsonOverwrite(File.ReadAllText(source),settings); if(source!=file)Save(); }
                catch(Exception e) {Debug.LogWarning("[MultiWeatherEngine] settings: "+e.Message);}
            }
            else Save();
            settings.Validate();
            panel=new Panel(this);
            WeatherSaves.Install(this);
            Debug.Log("[MultiWeatherEngine] Weather online. F7 panel / F8 HUD / F6 preset");
        }
        internal void Save()
        {
            try
            {
                File.WriteAllText(file,JsonUtility.ToJson(settings,true));
                failedSave=false;
            }
            catch(Exception e) {failedSave=true;Debug.LogWarning("[MultiWeatherEngine] settings: "+e.Message);}
        }
        internal void Choose(int mode)
        {
            if(!Atmospheres.Allow(zone,mode)){
                for(int i=0;i<8&&!Atmospheres.Allow(zone,mode);i++)mode=mode%8+1;
            }
            clearManual=mode==0;insert=retune=false;
            settings.mode=mode; settings.large=settings.meso=0; settings.enabled=true;
            settings.localPower=settings.synopticPower=settings.funnel=0;
            anchorPending=true;lastSample=-100;
            Save();
        }
        internal void Systems(int large,int meso)
        {
            settings.mode=0;settings.enabled=true;
            if(zone!=Climate.Temperate){
                if(!Atmospheres.Option(zone,true,large))large=(int)Large.Low;
                if(!Atmospheres.Option(zone,false,meso))meso=(int)Meso.LowJet;
            }
            settings.large=large;settings.meso=meso;
            insert=large+meso>0;clearManual=!insert;
            settings.Validate();
            anchorPending=true;lastSample=-100;
            Save();
        }
        internal void Power(int broad,int local,int shape)
        {
            retune=true;settings.synopticPower=broad;settings.localPower=local;settings.funnel=shape;
            settings.Validate();lastSample=-100;Save();
        }
        internal Weather At(double longitude,float elevation,float agl,Site local,float later)
        {
            return field.Read(longitude,elevation,agl,local,later);
        }
        // Same surface and weather time as the HUD, independent of craft altitude.
        internal Weather Observer(){
            float ground=terrainHeight;
            Site site=surface;
            if(!terrainKnown)ground=FloorAt(angle,out site.Sea);
            return At(angle,ground+1.5f,1.5f,site,0);
        }
        internal Weather Predict(float later)
        {
            return At(angle,Mathf.Max(height,terrainHeight),above,surface,later);
        }
        void Budget(float dt)
        {
            if(settings.quality!=0) {budget=settings.quality-1;return;}
            frameMean=Mathf.Lerp(frameMean,Mathf.Min(dt,.09f),Mathf.Min(1,dt*1.4f));
            slowTime=frameMean>.027f?slowTime+dt:0;
            fastTime=frameMean<.019f?fastTime+dt:0;
            if(slowTime>2 && budget>0) {budget--;slowTime=0;}
            if(fastTime>7 && budget<2) {budget++;fastTime=0;}
        }
        void LateUpdate()
        {
            try {Tick();}
            catch(Exception e)
            {
                Debug.LogError("[MultiWeatherEngine] Weather disabled for this session: "+e);
                enabled=false;
            }
        }
        void Tick()
        {
            var view=WorldView.main;
            var gm=GameManager.main;
            var clock=WorldTime.main;
            var loc=view?view.ViewLocation:null;
            if(!gm || !view || !clock || loc==null || !loc.planet || !Map.manager || !view.worldCamera)
            {
                Leave();activeWeather=null;planet=null;grid=null;reset=true;inAir=false;return;
            }
            bool map=Map.manager.mapMode.Value;
            bool active=!map && ScreenManager.main && ScreenManager.main.CurrentScreen==gm.world_Input;
            if(active)
            {
                if(Input.GetKeyDown(KeyCode.F7))panel.Toggle();
                if(Input.GetKeyDown(KeyCode.F9))panel.ForecastKey(Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift));
                if(Input.GetKeyDown(KeyCode.F8)){settings.hud=!settings.hud;Save();}
                if(Input.GetKeyDown(KeyCode.F6))
                    Choose(Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift)?0:settings.mode%8+1);
            }


            double world=clock.worldTime;
            if(!haveClock){timeline.Sync(world);haveClock=true;}
            if(world<timeline.World-.001)Restore(world,null);
            double elapsed=world-timeline.World;
            float step=timeline.Advance(world,Time.unscaledDeltaTime);
            compressed=elapsed>step+.001;
            double now=timeline.Time;
            float dt=Math.Min(.09f,step);
            // Advance every visited atmosphere even in map view, space or vacuum.
            foreach(var state in climates.Values)
                if(now>=state.Choice.World.Time+Population.Step)state.Choice.World=state.Choice.World.Until(now);
            if(planet!=loc.planet){
                Leave();planet=loc.planet;activeWeather=null;
                flightWeather=default;applied=Vector2.zero;ResetBodies();terrainHeight=0;reset=true;anchorPending=true;
                sky?.Reset();ambience?.Silence();surface=default;choice=default;current=target=default;
                air=planet.codeName=="Sun"?0:(float)planet.AtmosphereHeightPhysics;
                grid=air>0?new SurfaceGrid(planet):null;
                zone=Forecast.Classify(planet.codeName,planet.GetAtmosphericDensity(0),planet.data.hasWater);
                seed=Forecast.Seed(planet.codeName,settings.seed);
                group=0;revision++;
                settings.mode=settings.large=settings.meso=0;
                settings.synopticPower=settings.localPower=settings.funnel=0;
                if(grid!=null){
                    if(!climates.TryGetValue(planet.codeName,out activeWeather)||
                        Math.Abs(activeWeather.Choice.World.Radius-planet.Radius)>.01){
                        activeWeather=new PlanetWeather();
                        activeWeather.Choice.World=Population.Start(now,planet.Radius,seed,zone,grid.At(0,out _).Oceans,settings.period);
                        climates[planet.codeName]=activeWeather;
                    }else anchorPending=false;
                    choice=activeWeather.Choice;group=activeWeather.Group;seed=choice.World.Seed;
                    settings.mode=activeWeather.Mode;settings.large=activeWeather.Large;settings.meso=activeWeather.Meso;
                    settings.synopticPower=choice.LargeLevel;settings.localPower=choice.LocalLevel;settings.funnel=choice.Shape;
                }
            }else if(activeWeather!=null)choice.World=activeWeather.Choice.World;
            height=(float)loc.Height;
            // Visibility follows the atmospheric column even if the tracked
            // craft sinks or clips through terrain. FixedUpdate uses real altitude.
            inAir=air>0 && height<air;
            if(anchorPending){
                var craft=PlayerController.main?PlayerController.main.player.Value as Rocket:null;
                choice.Origin=craft&&craft.location&&craft.location.planet.Value==planet?
                    craft.location.position.Value.AngleRadians:loc.position.AngleRadians;
                choice.Start=now;anchorPending=false;
            }
            choice.LargeLevel=settings.synopticPower;choice.LocalLevel=settings.localPower;choice.Shape=settings.funnel;
            if(choice.World!=null){
                var population=choice.World.Until(now);
                if(clearManual)population=population.Configure(0,choice,true);
                if(insert)population=population.Add(now,choice,(Large)settings.large,(Meso)settings.meso,++group);
                else if(retune)population=population.Configure(group,choice);
                if(insert||retune||clearManual)revision++;
                insert=retune=clearManual=false;
                choice.World=population;Record();
            }
            field=new Snapshot{Zone=zone,Seed=seed,Time=now,Period=choice.World?.period??settings.period,Air=air,Mode=(Mode)settings.mode,
                Large=(Large)settings.large,Meso=(Meso)settings.meso,Choice=choice,Grid=grid,Key=unchecked(settings.Key+revision*100000007)};
            panelLongitude=loc.position.AngleRadians;
            float zoom=view.viewDistance.Value;
            if(!map && settings.enabled && air>0 && planet.HasFrontClouds && zone==Climate.Temperate)
            {
                if(far==null)far=new OrbitalClouds();
                far.Draw(this,zoom,loc.position.AngleRadians,height);
            }
            else far?.Hide();
            if(!map&&settings.enabled&&zone.Bands()&&air>0&&planet.HasFrontClouds)bands.Draw(planet,field);
            else bands.Hide();
            if(!map&&settings.enabled&&air>0&&zone!=Climate.Temperate){
                if(belts==null)belts=new CloudBelts(Atlas);
                belts.Draw(field,view.scaledSpace.Value?GameCamerasManager.main.scaledWorld_Camera.camera:view.worldCamera.camera,
                    loc.position.AngleRadians,height,zoom);
            }else belts?.Hide();
            if(!inAir || !settings.enabled || (map && !settings.forces))
            {
                if(rendering) {ambience?.Silence();sky?.Reset();rendering=false;}
                reset=true;station.Leave();
                panel.Update(active);
                return;
            }
            // A zoom change only switches renderers. The HUD still samples the
            // real column. Snap a relocated craft rather than blending across km.
            double nextAngle=loc.position.AngleRadians;
            if(Math.Abs(Math.IEEERemainder(nextAngle-angle,2*Math.PI))*planet.Radius>1500)reset=true;
            angle=nextAngle;
            float realtime=Time.unscaledTime;
            surface=grid?.At(angle,out _)??default;
            if(reset || step>.04f || realtime-lastSample>=.04f || current.Funnel>.01f || Math.Abs(angle-terrainAngle)*planet.Radius>18)
            {
                if(!planet.data.hasTerrain || height>planet.maxTerrainHeight+air*.4f)
                    {terrainHeight=0;terrainKnown=false;terrainAngle=angle;}
                else if(reset || !terrainKnown || Math.Abs((angle-terrainAngle)*planet.Radius)>Math.Max(3,above*.065f))
                {
                    terrainAngle=angle;
                    terrainHeight=FloorAt(angle,out terrainWet);terrainKnown=true;
                }
                above=Mathf.Max(0,height-terrainHeight);
                if(terrainKnown)surface.Sea=terrainWet;
                target=Predict(0);
                column=zone==Climate.Temperate?field.Column(angle):target;
                lastSample=realtime;
            }
            above=Mathf.Max(0,height-terrainHeight);
            if(terrainKnown)surface.Sea=terrainWet;
            current=target;
            // HUD and forecasts use the physical column. Only the painted scene
            // is smoothed. Avoid trailing a narrow wall during fast flight.
            if(reset || view.scaledSpace.Value)visual=current;
            else {
                visual.Approach(current,Mathf.Max(1-Mathf.Exp(-dt*6f),Forecast.Ramp(.01f,.12f,Mathf.Abs(visual.Cover-current.Cover))));
                visual.SprayBeta=current.SprayBeta;visual.Funnel=current.Funnel;visual.Wind=current.Wind;visual.Vertical=current.Vertical;visual.Gust=current.Gust;
            }
            reset=false;
            if(view.scaledSpace.Value){
                if(rendering){ambience?.Silence();sky?.Reset();rendering=false;}
                station.Leave();panel.Update(active);return;
            }
            Camera camera=view.worldCamera.camera;
            if(!map && camera && camera.isActiveAndEnabled)station.Update(this,camera,active);
            else station.Leave();
            panel.Update(active);
            float blend=planet.HasFrontClouds?Mathf.Abs(planet.data.frontClouds.positionZ)+1:8000;
            if(map || !camera || !camera.isActiveAndEnabled ||
                height>air*.66f || zoom>blend*Sky.Limit(zone))
            {
                if(rendering){ambience?.Silence();sky?.Reset();rendering=false;}
                return;
            }
            if(sky==null)sky=new Sky(Atlas);
            rendering=true;
            Budget(Time.unscaledDeltaTime);
            float nx=(float)Math.Cos(angle),ny=(float)Math.Sin(angle);
            float vx=(float)(loc.velocity.x*ny-loc.velocity.y*nx);
            float vy=(float)(loc.velocity.x*nx+loc.velocity.y*ny);
            // Framing offsets (e.g. EVA) shift the camera relative to the tracked location.
            Vector2 offset=(Vector2)camera.transform.position-WorldView.ToLocalPosition(loc.position);
            float floor=height-terrainHeight+offset.x*nx+offset.y*ny;
            float tilt=(float)(angle*Mathf.Rad2Deg)-90f;
            double longitude=angle-(offset.x*ny-offset.y*nx)/planet.Radius;
            float deck=zone!=Climate.Temperate?air*Atmospheres.Deck(zone)*.39f:planet.HasAtmosphereVisuals?planet.data.atmosphereVisuals.CLOUDS.startHeight:air*.04f;
            bool bolt=sky.Render(planet,terrainHeight,field,camera,visual,zone,Mathf.Max(height,terrainHeight),air,floor,tilt,vx,vy,dt,budget,settings.flash,
                longitude,planet.Radius,now,Mathf.Clamp(deck,air*.018f,air*.085f),zoom/blend);
            var audio=SFS.Audio.AudioSettings.main;
            float volume=settings.sound && audio && Time.timeScale>0 ?
                settings.volume*audio.soundVolume.Value*(1-Forecast.Ramp(.13f,.46f,height/air)):0;
            if(volume>.001f)
            {
                if(ambience==null)ambience=new Ambience(gameObject);
                ambience.Tick(current,bolt,volume,Time.unscaledDeltaTime);
            }
            else ambience?.Silence();
        }
        readonly System.Collections.Generic.List<Collider2D> hull=new System.Collections.Generic.List<Collider2D>(64);
        float length,width,depth;
        void Measure(Rocket rocket,WindCache cache){
            var body=rocket.rb2d;
            if(rocket.partHolder.parts.Count==cache.count && Time.unscaledTime<cache.next){
                length=cache.length;width=cache.width;depth=cache.depth;return;
            }
            cache.count=rocket.partHolder.parts.Count;cache.next=Time.unscaledTime+.4f;
            body.GetAttachedColliders(hull);
            Vector2 x=body.transform.right,y=body.transform.up;
            Vector2 ax=new Vector2(Mathf.Abs(x.x),Mathf.Abs(x.y)),ay=new Vector2(ax.y,ax.x);
            Vector2 min=Vector2.positiveInfinity,max=Vector2.negativeInfinity;
            float weight=0,weightedDepth=0;
            foreach(var item in hull){
                if(!item||item.isTrigger||!item.enabled)continue;
                Bounds b=item.bounds;
                Vector2 c=(Vector2)b.center-body.position,e=b.extents;
                Vector2 center=new Vector2(Vector2.Dot(c,x),Vector2.Dot(c,y));
                Vector2 extent=new Vector2(Vector2.Dot(e,ax),Vector2.Dot(e,ay));
                // Side-by-side boosters widen the stack without adding the
                // same amount of depth along the camera axis.
                float area=extent.x*extent.y;
                weight+=area;weightedDepth+=2*extent.x*area;
                min=Vector2.Min(min,center-extent);max=Vector2.Max(max,center+extent);
            }
            width=max.x-min.x;length=max.y-min.y;
            if(!(width>.01f&&length>.01f)){
                length=Mathf.Max(1,rocket.GetSizeRadius()*2);width=.25f*length;
            }
            depth=Mathf.Min(Mathf.Min(width,length),weight>0?weightedDepth/weight:width);
            cache.length=length;cache.width=width;cache.depth=depth;
        }
        // Approximate a 3D envelope from a 2D stack. Resolve broadside and
        // axial projected areas independently, including their different Cd.
        Vector2 Drag(Vector2 flow,Vector2 up,float mass){
            float side=Mathf.Abs(flow.x*up.y-flow.y*up.x);
            float axial=Mathf.Abs(Vector2.Dot(flow,up));
            float cdAreaSpeed=depth*(.95f*length*side+.42f*.785398f*width*axial);
            return flow*(.5f*1.225f*cdAreaSpeed/(1000f*mass));
        }
        void FixedUpdate()
        {
            applied=Vector2.zero;
            if(!settings.enabled || !settings.forces || !planet || grid==null ||
                !WorldTime.main || !WorldTime.main.realtimePhysics.Value || !PlayerController.main ||
                !SandboxSettings.main || SandboxSettings.main.settings==null ||
                SandboxSettings.main.settings.noAtmosphericDrag)return;
            Snapshot frame=field;frame.Time=compressed?timeline.Time:timeline.At(WorldTime.main.worldTime);
            var pilot=PlayerController.main.player.Value as Rocket;
            ApplyWind(pilot,frame,true);
            if(GameManager.main)foreach(var other in GameManager.main.loadedRockets)
                if(other!=pilot)ApplyWind(other,frame,false);
        }
        void ApplyWind(Rocket rocket,Snapshot sample,bool controlled){
            if(!rocket || !rocket.rb2d || !rocket.rb2d.simulated || rocket.floating || !rocket.location ||
                rocket.location.planet.Value!=planet)return;
            var position=rocket.location.position.Value;
            double alt=position.magnitude-planet.Radius;
            if(!(alt>0 && alt<air))return;
            double a=position.AngleRadians;
            var cache=bodies.GetOrCreateValue(rocket.rb2d);
            if(!cache.surveyed || Math.Abs(a-cache.angle)*planet.Radius>4){
                cache.angle=a;cache.surveyed=true;
                cache.floor=FloorAt(a,out cache.wet);
            }
            float h=Mathf.Max(0,(float)alt-cache.floor);
            // Terrain affects sampling only. Nonzero AddForce wakes a resting rocket.
            double rho=planet.GetAtmosphericDensity(alt)/Math.Max(1e-9,planet.GetAtmosphericDensity(0));
            if(!(rho>0))return;
            var site=grid.At(a,out _);site.Sea=cache.wet;
            Weather w=sample.Read(a,(float)alt,h,site);
            if(controlled){flightWeather=w;forceTime=sample.Time;forceAngle=a;forceAltitude=(float)alt;forceAgl=h;}
            Vector2 normal=position.ToVector2.normalized,axis=new Vector2(normal.y,-normal.x);
            Vector2 velocity=rocket.location.velocity.Value.ToVector2;
            Vector2 wind=axis*w.Wind+normal*w.Vertical;
            // SFS already supplies drag in still air. Add only the moving-air difference.
            Vector2 relative=wind-velocity;
            float particles=w.Rain*.025f+w.Snow*.013f+w.Dust*.026f+w.Ice*.045f+w.Hail*.072f+w.Fog*.006f;
            float mass=rocket.rb2d.mass;
            if(!(mass>0))return;
            Measure(rocket,cache);
            Vector2 up=rocket.rb2d.transform.up;
            Vector2 extra=Drag(relative,up,mass)+Drag(velocity,up,mass);
            if(zone==Climate.Temperate){
                float densityChange=Mathf.Clamp((1+w.Pattern.Pressure/1013f)*288.15f/
                    Mathf.Max(185,288.15f+w.Pattern.Temperature)-1,-.14f,.14f);
                extra*=1+densityChange;
            }
            Vector2 impact=relative-normal*(w.Hail>.1f?29:9);
            extra+=Drag(impact,up,mass)*(1.5f*particles);
            extra+=normal*w.Gust*(.049f+.045f*Mathf.Abs(w.Pattern.Shear)+.07f*w.Inside);
            float scale=settings.windStrength*Atmospheres.Density(zone)*Mathf.Clamp01((float)rho);
            Vector2 acceleration=extra*scale;
            if(float.IsNaN(acceleration.sqrMagnitude)||float.IsInfinity(acceleration.sqrMagnitude))return;
            cache.lastWind=acceleration;cache.lastTime=sample.Time;
            if(controlled)applied=acceleration;
            rocket.rb2d.AddForce(acceleration*mass,ForceMode2D.Force);
        }
        void Leave()
        {
            if(rendering){ambience?.Silence();sky?.Reset();rendering=false;}
            far?.Hide();bands.Hide();belts?.Hide();station.Leave();panel?.Update(false);
        }
        void OnDisable() {Leave();}
        void OnDestroy() {panel?.Dispose();station.Dispose();bands.Dispose();belts?.Dispose();far?.Dispose();sky?.Dispose();ambience?.Dispose();if(atlas)Destroy(atlas);}
    }
}







