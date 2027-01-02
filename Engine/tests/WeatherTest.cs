// Only for an isolated copy of SFS. This assembly never ships with MultiWeatherEngine.
using System;
using System.Collections;
using System.IO;
using UnityEngine;
using SFS.World;
using SFS;
using System.Reflection;
using SFS.World.Maps;

public class WeatherTest : ModLoader.Mod {
    public override string ModNameID => "MultiWeatherEngineTest";
    public override string DisplayName => "MultiWeatherEngine Test";
    public override string Author => "Test";
    public override string ModVersion => "1.0";
    public override string MinimumGameVersionNecessary => "1.7";
    public override string Description => "Flight smoke test";
    public override void Load() {
        if (!File.Exists(Path.Combine(ModFolder, "test-only"))) return;
        var root = new GameObject("FlightTest");
        UnityEngine.Object.DontDestroyOnLoad(root);
        root.AddComponent<TestFlight>();
    }
}

[DefaultExecutionOrder(2000)]
public class TestFlight : MonoBehaviour {
    float start;
    void Update() {
        if (Time.realtimeSinceStartup > start + 150) Application.Quit();
    }
    IEnumerator Start() {
        start=Time.realtimeSinceStartup;
        Application.runInBackground=true;
        Debug.Log("[QA] "+SystemInfo.graphicsDeviceName);
        foreach(var s in new[]{"Sprites/Default","UI/Default","Unlit/Transparent","Particles/Standard Unlit","Hidden/Internal-Colored"}) Debug.Log("[QA] "+s+" "+Shader.Find(s));
        while (!GameManager.main || !WorldView.main || !WorldView.main.ViewLocation.planet) yield return null;
        for(int i=0;i<80;i++) yield return null;
        var v = WorldView.main;
        var p = v.ViewLocation.planet;
        if(File.Exists(Path.Combine(Application.dataPath,"..","probe4"))){
            foreach(var entry in Base.planetLoader.planets){
                var body=entry.Value;
                if(body.AtmosphereHeightPhysics<=0)continue;
                Debug.Log("[QA] BODY "+entry.Key+" "+body.codeName+" R "+body.Radius+" air "+body.AtmosphereHeightPhysics+" terrain "+body.data.hasTerrain+" water "+body.data.hasWater+" front "+(body.HasFrontClouds?JsonUtility.ToJson(body.data.frontClouds):"no")+" atm "+(body.HasAtmosphereVisuals?JsonUtility.ToJson(body.data.atmosphereVisuals.CLOUDS):"no"));
            }
            Debug.Log("[QA] TEST location "+p.codeName+" "+v.ViewLocation.Height);
            var plugin=GameObject.Find("MultiWeatherEngine Weather").GetComponent<MonoBehaviour>();
            yield return Capture("oldJ");
            plugin.enabled=false;yield return null;yield return null;
            yield return Capture("nativeJ");
            Debug.Log("[QA] done");Application.Quit();yield break;
        }
        if(File.Exists(Path.Combine(Application.dataPath,"..","save-test"))){
            var controller=GameObject.Find("MultiWeatherEngine Weather").GetComponent<MonoBehaviour>();
            Debug.Log("[QA] TEST loaded "+p.codeName+" at "+v.ViewLocation.Height+" enabled="+controller.enabled);
            if(File.Exists(Path.Combine(Application.dataPath,"..","reload-test"))){
                var set=(IDictionary)Get(controller,"climates");
                Debug.Log("[QA] TEST restart "+set.Count+" Earth group "+Get(set["Earth"],"Group")+" Jupiter present "+set.Contains("Jupiter")+" Mars present "+set.Contains("Mars"));
                Debug.Log("[QA] done");Application.Quit();yield break;
            }
            var renderer=Get(controller,"bands");
            var giantFilter=(MeshFilter)Get(renderer,"filter");
            Debug.Log("[QA] TEST giant "+giantFilter+" mesh "+(giantFilter?giantFilter.sharedMesh.name:"missing")+" texture "+p.frontCloudsMaterial.GetTexture("_CloudsTex"));
            yield return Capture("jupiter41");
            object State(string name)=>((IDictionary)Get(controller,"climates"))[name];
            object WorldOf(string name)=>Get(Get(State(name),"Choice"),"World");
            void Visit(string name){
                var body=Base.planetLoader.planets[name];
                v.SetViewLocation(new Location(body,new Double2(0,body.Radius+900),new Double2(0,0)));
                // A live player can reclaim the view in the location-change event.
                if(v.ViewLocation.planet!=body)
                    typeof(WorldView).GetProperty("ViewLocation").GetSetMethod(true).Invoke(v,new object[]{new Location(body,new Double2(0,body.Radius+900),new Double2(0,0))});
                Call(controller,"Tick");
                Debug.Log("[QA] TEST visiting "+name+" actual "+Get(controller,"planet")+" atmospheres="+((IDictionary)Get(controller,"climates")).Count);
            }
            byte[] Data(double t)=>(byte[])controller.GetType().GetMethod("SnapshotBytes",Flags).Invoke(controller,new object[]{t});
            void TimeSkip(int sec){
                var timeline=Get(controller,"timeline");
                Set(timeline,"Time",(double)Get(timeline,"Time")+sec);
                Set(controller,"timeline",timeline);Call(controller,"Tick");
            }
            var gm=GameManager.main;
            var create=gm.GetType().GetMethod("CreateWorldSave",Flags);
            Visit("Earth");
            Call(controller,"Systems",7,10);Call(controller,"Power",4,5,3);Call(controller,"Tick");
            var before=WorldOf("Earth");
            Visit("Jupiter");
            TimeSkip(70);
            var after=WorldOf("Earth");
            Debug.Log("[QA] TEST away Earth elapsed "+((double)Get(after,"Time")-(double)Get(before,"Time")));
            Visit("Earth");
            Debug.Log("[QA] TEST return frame same "+object.ReferenceEquals(after,WorldOf("Earth"))+" group "+Get(State("Earth"),"Group"));
            Visit("Mars");Visit("Jupiter");
            var slot=Base.worldBase.paths.GetQuicksavePath("MultiWeatherEngineTestSlot");
            var save=(WorldSave)create.Invoke(gm,null);
            save.state.playerAddress="Rocket:0";
            double time=save.state.worldTime;
            var expected=Data(time);
            TimeSkip(120);var future=Data(time);
            WorldSave.Save(slot,true,save,false);
            Debug.Log("[QA] TEST saved "+slot.Path+" bytes "+expected.Length+" file "+slot.GetFileUnsafe("MultiWeatherEngine.weather").Exists());
            if(!WorldSave.TryLoad(slot,true,new MsgNone(),out var loaded))throw new Exception("slot failed");
            gm.LoadSave(loaded,false,new MsgNone());
            var restored=Data(time);
            SFS.WorldBase.SavingCache.main.SaveWorldPersistent(loaded,true,true,false,false);
            var copy=SFS.WorldBase.SavingCache.main.LoadWorldPersistent(new MsgNone(),true,true);
            Debug.Log("[QA] TEST cache identity "+object.ReferenceEquals(copy.state,loaded.state));
            Debug.Log("[QA] TEST exact restore "+System.Linq.Enumerable.SequenceEqual(expected,restored)+" bytes "+restored.Length);
            Visit("Jupiter");TimeSkip(120);
            Debug.Log("[QA] TEST exact future "+System.Linq.Enumerable.SequenceEqual(future,Data(time)));
            Visit("Earth");Visit("Jupiter");
            yield return new WaitForSecondsRealtime(.8f);
            Debug.Log("[QA] TEST persistent "+Base.worldBase.paths.worldPersistentPath.GetFileUnsafe("MultiWeatherEngine.weather").Exists());
            Debug.Log("[QA] done");Application.Quit();yield break;
        }
        var clouds=p.data.atmosphereVisuals.CLOUDS;
        Debug.Log("[QA] cloud parameters "+clouds.startHeight+" "+clouds.height+" "+clouds.width+" "+clouds.alpha+" FOG "+p.data.atmosphereVisuals.FOG.Evaluate(200));
        Debug.Log("[QA] pad "+Base.planetLoader.spaceCenter.LaunchPadLocation.position+" center "+v.ViewLocation.position);
        Debug.Log("[QA] at "+p.codeName+" height "+v.ViewLocation.Height+" air "+p.AtmosphereHeightPhysics+" density "+p.GetAtmosphericDensity(0)+" ground "+v.ViewLocation.GetTerrainHeight(true)+" zoom "+v.viewDistance.Value+" "+Time.timeScale);
        foreach(var c in Camera.allCameras) Debug.Log("[QA] camera "+c.name+" "+c.cullingMask+" "+c.depth+" "+c.transform.position+" fov "+c.fieldOfView+" ortho "+c.orthographic);
        foreach(var l in RenderSortingManager.main.layers) Debug.Log("[QA] queue "+l+" "+RenderSortingManager.main.GetRenderQueue(l));
        foreach(var m in new[]{p.atmosphereMaterial,p.frontCloudsMaterial,p.terrainMaterial,p.waterMaterial}) if(m) Debug.Log("[QA] mat "+m+" "+m.renderQueue);
        Debug.Log("[QA] z "+p.data.atmosphereVisuals.GRADIENT.positionZ+" frames "+Time.frameCount); yield return Capture("base");
        var root=GameObject.Find("MultiWeatherEngine Weather");
        if(!root){Debug.LogError("[QA] missing mod"); Application.Quit();yield break;}
        var mod=root.GetComponent<MonoBehaviour>();
        var panel=Get(mod,"panel");
        Debug.Log("[QA] panel="+panel+" enabled="+mod.enabled+" HUD="+Get(panel,"visible")+" active="+SFS.Input.ScreenManager.main.CurrentScreen+" running="+Get(mod,"rendering"));
        var settings=Get(mod,"settings");
        if (File.Exists(Path.Combine(Application.dataPath,"..","probe-native-only"))) {
            mod.enabled=false;
            Debug.Log("[QA] front cloud parameters "+JsonUtility.ToJson(p.data.frontClouds)+" grad "+JsonUtility.ToJson(p.data.atmosphereVisuals.GRADIENT));
            var fm=p.frontCloudsMaterial;
            var tex=fm.GetTexture("_CloudsTex");
            Debug.Log("[QA] tex "+tex+" "+tex.width+" "+tex.height+" "+fm.shader);
            var sample=new Texture2D(512,512,TextureFormat.RGBA32,false);
            for(int y=0;y<512;y++)for(int x=0;x<512;x++){
                bool off=(x<256 && y<256);
                Color color= off?Color.clear:x<256?Color.red:y<256?Color.blue:Color.green;
                if(x%64<4 || y%64<4)color=Color.white;
                sample.SetPixel(x,y,color);
            }
            sample.Apply();fm.SetTexture("_CloudsTex",sample);
            foreach(int z in new[]{25000,160000,1100000}) {
                PlayerController.main.cameraDistance.Value=z;
                yield return null;yield return null;
                Debug.Log("[QA] range "+z+" scaled "+v.scaledSpace.Value+" alpha "+p.frontCloudsMaterial.GetFloat("_Alpha"));
                yield return Capture("native"+z);
            }
            fm.SetTexture("_CloudsTex",Texture2D.blackTexture);yield return Capture("nativeBlack");
            fm.SetTexture("_CloudsTex",tex);yield return Capture("nativeOrig");
            Debug.Log("[QA] done");Application.Quit();yield break;
        }
        Set(settings,"quality",3);Set(settings,"forces",true);
        Call(mod,"Choose",0);
        IEnumerator MapReady(){
            yield return null;
            float begin=Time.realtimeSinceStartup;
            var renderer=Get(mod,"far");
            while(Time.realtimeSinceStartup-begin<6){
                var shown=Get(renderer,"shown");
                if((int)Get(shown,"Key")== (int)Get(Get(mod,"field"),"Key") && Get(shown,"Grid")!=null &&
                    (double)Get(Get(shown,"Choice"),"Start")==(double)Get(Get(Get(mod,"field"),"Choice"),"Start"))break;
                yield return null;
            }
            var visible=Get(renderer,"shown");
            Debug.Log("[QA] audit cloud ready "+Get(visible,"Key")+" requested "+Get(Get(mod,"field"),"Key")+" after "+(Time.realtimeSinceStartup-begin)+" s");
            yield return null;
        }
        // A previous pass may have left the camera in scaled space.
        PlayerController.main.cameraDistance.Value=245;
        yield return null;yield return null;yield return null;
        var site=Get(mod,"station");
        var anchor=(Double2)Get(site,"position");
        if(anchor.magnitude<p.Radius*.9){
            var pad=Base.planetLoader.spaceCenter.LaunchPadLocation.position;
            double azimuth=pad.AngleRadians+126/p.Radius;
            anchor=Double2.CosSin(azimuth,p.Radius+p.GetTerrainHeightAtAngle(azimuth,true));
        }
        if(anchor.magnitude<p.Radius*.9){Debug.LogError("[QA] missing anchor");Application.Quit();yield break;}
        var pilot=PlayerController.main.player.Value as Rocket;
        void Move(double x,double y,int zoom){
            var loc=pilot.location.Value;
            loc.position=anchor+new Double2(x,y);
            loc.velocity=new Double2(0,0);
            pilot.physics.SetLocationAndState(loc,true);
            PlayerController.main.cameraDistance.Value=zoom;
            Set(mod,"reset",true);
        }
        if(pilot==null){Debug.LogError("[QA] No pilot");Application.Quit();yield break;}
        if(File.Exists(Path.Combine(Application.dataPath,"..","range-test"))){
            bool before=File.Exists(Path.Combine(Application.dataPath,"..","baseline"));
            Set(settings,"quality",2);
            Move(126,25,10160);yield return null;
            Call(mod,"Systems",7,10);Call(mod,"Power",6,0,0);
            yield return MapReady();
            foreach(int z in new[]{10160,350,1250,3300,5500,7500,9200,12000,16000,24000,36000,49000,52000}){
                Move(126,25,z);yield return null;yield return null;
                yield return Capture((before?"old":"new")+z);
                var weather=Get(mod,"current");
                Debug.Log("[QA] range "+z+" active "+Get(mod,"rendering")+" funnel "+Get(weather,"Funnel")+" type "+Get(Get(weather,"Pattern"),"Form"));
            }
            if(!before)for(int form=1;form<=7;form++){
                Move(126,25,10160);yield return null;
                Call(mod,"Systems",7,10);Call(mod,"Power",6,4,form);yield return null;yield return null;
                yield return Capture("shape"+form);
                Move(126,45,1250);yield return null;yield return Capture("near"+form);
            }
            Debug.Log("[QA] done");Application.Quit();yield break;
        }
        Move(105,27,230);
        yield return null;
        Call(mod,"Systems",7,10);
        Call(mod,"Power",4,4,2);
        yield return new WaitForSecondsRealtime(.43f);
        Call(panel,"Toggle");yield return null;yield return null;
        var canvas=(Canvas)Get(panel,"canvas");
        Debug.Log("[QA] UI "+canvas+" visible "+canvas.enabled+" elements "+canvas.GetComponentsInChildren<UnityEngine.UI.Text>().Length);
        // A hidden Windows player skips overlay presentation. Render the same canvas in
        // its own depth-clearing pass for the test screenshot.
        ui=new GameObject("UI capture").AddComponent<Camera>();
        ui.enabled=false;ui.cullingMask=1<<28;
        ui.clearFlags=CameraClearFlags.Depth;
        foreach(Transform x in canvas.GetComponentsInChildren<Transform>(true))x.gameObject.layer=28;
        canvas.renderMode=RenderMode.ScreenSpaceCamera;
        canvas.worldCamera=ui;
        canvas.planeDistance=1;
        canvas.scaleFactor=1280f/Screen.width;
        Canvas.ForceUpdateCanvases();
        yield return Capture("panel");
        if(File.Exists(Path.Combine(Application.dataPath,"..","global-test"))){
            void Report(string label){
                var live=Get(Get(mod,"choice"),"World");
                var pattern=Get(Get(mod,"current"),"Pattern");
                Debug.Log("[QA] TEST "+label+" global "+Get(live,"BigCount")+" / "+Get(live,"SmallCount")+
                    " overlap "+Get(pattern,"BroadCount")+" / "+Get(pattern,"LocalCount")+" merged "+Get(live,"BigMerges")+" / "+Get(live,"SmallMerges")+
                    " deaths "+Get(live,"Deaths")+" dx="+Get(pattern,"CoreDistance")+" velocity="+Get(pattern,"TrackSpeed")+" force="+Get(mod,"applied"));
            }
            Report("start");
            Move(126,80,10200);yield return null;
            foreach(int kind in new[]{1,4,3,10}){
                Call(mod,"Systems",7,kind);Call(mod,"Power",4,4,3);
                yield return null;yield return null;
            }
            Set(panel,"refresh",-1f);yield return null;
            yield return Capture("group");
            Call(panel,"Toggle");
            Report("added");
            var watch=new System.Diagnostics.Stopwatch();
            var update=(Action)Delegate.CreateDelegate(typeof(Action),mod,mod.GetType().GetMethod("Tick",Flags));
            watch.Start();for(int i=0;i<90;i++)update();watch.Stop();
            Debug.Log("[QA] TEST average ms "+watch.Elapsed.TotalMilliseconds/90);
            foreach(int delta in new[]{15,45,60,120,600,1200}){
                var timer4=Get(mod,"timeline");
                Set(timer4,"Time",(double)Get(timer4,"Time")+delta);
                Set(mod,"timeline",timer4);
                Move(126,80,10200);yield return null;yield return null;
                Call(mod,"FixedUpdate");Report("advance "+delta);
                yield return Capture("evolve"+delta);
            }
            Move(126,80,300000);yield return null;yield return new WaitForSecondsRealtime(1);
            yield return Capture("global");
            Debug.Log("[QA] done");Application.Quit();yield break;
        }
        Set(panel,"expanded",true);Set(panel,"refresh",-1f);yield return null;
        Set(panel,"page",1);Set(panel,"refresh",-1f);yield return null;
        foreach(Transform x in canvas.GetComponentsInChildren<Transform>(true))x.gameObject.layer=28;
        yield return Capture("large");
        Set(panel,"page",2);Set(panel,"refresh",-1f);yield return null;
        foreach(Transform x in canvas.GetComponentsInChildren<Transform>(true))x.gameObject.layer=28;
        yield return Capture("systems");
        void SelectButton(float x,float y){
            var p=((Rect)Get(panel,"region")).position+new Vector2(x,y);
            p*=(float)Get(panel,"scale");
            var hitPoint=new SFS.Input.TouchPosition(new Vector2(p.x,Screen.height-p.y));
            var target=SFS.Input.TouchElements.RaycastElements(hitPoint);
            if(target==panel)target.OnInputEnd(new SFS.Input.OnInputEndData(SFS.Input.InputType.MouseLeft,hitPoint,true));
        }
        SelectButton(172,281);yield return null;yield return null;
        SelectButton(172,99);yield return null;yield return null;
        SelectButton(56,320);yield return null;yield return null;
        Debug.Log("[QA] manual systems "+Get(settings,"large")+" + "+Get(settings,"meso"));
        Call(mod,"Choose",0);
        Set(panel,"page",0);Set(panel,"refresh",-1f);yield return null;
        var r=(Rect)Get(panel,"region");
        float scale=(float)Get(panel,"scale");
        var at=(r.position+new Vector2(280,272))*scale;
        var hit=new SFS.Input.TouchPosition(new Vector2(at.x,Screen.height-at.y));
        var picked=SFS.Input.TouchElements.RaycastElements(hit);
        if(picked==panel)picked.OnInputEnd(new SFS.Input.OnInputEndData(SFS.Input.InputType.MouseLeft,hit,true));
        yield return null;yield return null;
        Debug.Log("[QA] input "+picked+" storm selection "+Get(settings,"mode"));
        Call(panel,"Toggle"); Call(mod,"Systems",12,7);Call(mod,"Power",5,5,0);
        Move(60,30,132);
        yield return new WaitForSecondsRealtime(.64f);
        Debug.Log("[QA] station "+anchor+" near "+Get(site,"near")+" dist "+Get(site,"range")+" popup "+Get(panel,"popup"));
        yield return Capture("station");
        Debug.Log("[QA] TEST station precipitation "+Get(site,"dailyRain")+" and "+Get(site,"dailySnow"));
        Move(55,26,1350);yield return new WaitForSecondsRealtime(.35f);
        Debug.Log("[QA] zoom retract "+Get(panel,"popup"));
        Move(55,26,260);yield return new WaitForSecondsRealtime(.34f);
        Debug.Log("[QA] zoom restore "+Get(panel,"popup"));
        Move(185,40,250);yield return null;yield return null;
        Debug.Log("[QA] hysteresis "+Get(site,"near"));
        Move(230,40,250);yield return new WaitForSecondsRealtime(.5f);
        Debug.Log("[QA] retract "+Get(panel,"popup")+" near "+Get(site,"near"));
        canvas.renderMode=RenderMode.ScreenSpaceOverlay;
        Destroy(ui.gameObject);ui=null;
        Call(mod,"Choose",2);
        yield return MapReady();
        Move(-26,21,63);yield return null;yield return Capture("stationDetail");
        Move(-85,14,230);yield return null;yield return Capture("vab");
        foreach(int z in new[]{26,260,1100,3000,5000,6250,7500,9000,16000,49000,52000,160000,700000,1100000,1300000}){
            Move(6,25,z);
            yield return null;yield return null;
            yield return Capture("zoom"+z);
            Debug.Log("[QA] zoom "+z+" scaled "+v.scaledSpace.Value+" front "+p.frontCloudsMaterial.GetFloat("_Alpha"));
        }
        Call(mod,"Choose",1);yield return MapReady();
        yield return Capture("clear");
        Call(mod,"Choose",5);yield return MapReady();
        yield return Capture("stormGlobal");
        Call(mod,"Choose",0);yield return MapReady();
        yield return Capture("autoGlobal");
        var lastMap=Get(Get(mod,"far"),"shown");
        var atColumn=lastMap.GetType().GetMethod("Column",Flags);
        double sum=0,alpha=0,sxy=0,sxx=0,syy=0;
        for(int sample=0;sample<512;sample++){
            double phi=sample*Math.PI/256;
            var column=atColumn.Invoke(lastMap,new object[]{phi});
            float density=(float)Get(column,"Cover");
            float r0=.5f*(float)p.Radius/((float)p.Radius+p.data.frontClouds.height);
            float opacity=((Texture2D)p.frontCloudsMaterial.GetTexture("_CloudsTex")).GetPixelBilinear(
                .5f+r0*(float)Math.Cos(phi),.5f+r0*(float)Math.Sin(phi)).a;
            sum+=density;alpha+=opacity;sxy+=density*opacity;sxx+=density*density;syy+=opacity*opacity;
        }
        Debug.Log("[QA] audit 512 longitude cloud-alpha correlation "+((512*sxy-sum*alpha)/Math.Sqrt((512*sxx-sum*sum)*(512*syy-alpha*alpha))));
        Call(mod,"Systems",12,7);Call(mod,"Power",6,5,0);
        yield return MapReady();
        var far=Get(mod,"far");
        var shownSnapshot=Get(far,"shown");
        var localForecast=shownSnapshot.GetType().GetMethod("Column",Flags);
        var homeAngle=(double)Get(Get(shownSnapshot,"Choice"),"Origin");
        var rainwall=localForecast.Invoke(shownSnapshot,new object[]{homeAngle});
        var center=(double)Get(Get(rainwall,"Pattern"),"Center");
        foreach(double radians in new[]{center-.045,center,center+.045}){
            var result=localForecast.Invoke(shownSnapshot,new object[]{radians});
            var cloudTex=(Texture2D)p.frontCloudsMaterial.GetTexture("_CloudsTex");
            float radial=.5f*(float)p.Radius/((float)p.Radius+p.data.frontClouds.height);
            var clr=cloudTex.GetPixelBilinear(.5f+radial*(float)Math.Cos(radians),.5f+radial*(float)Math.Sin(radians));
            Debug.Log("[QA] audit surface "+radians+" cloud "+Get(result,"Cover")+" wind "+Get(result,"Wind")+" cloudTex "+clr.a);
        }
        Debug.Log("[QA] TEST dynamic material "+p.frontCloudsMaterial.GetTexture("_CloudsTex")+" uploads "+Get(far,"uploads"));
        
        foreach(int z in new[]{1100,5000,6250,7500,16000,49000,52000,200000,350000,750000,1150000}){
            Move(0,40,z);yield return null;yield return null;
            yield return Capture("cyclone"+z);
        }
        Move(12,74,355);
        yield return null;yield return null;
        yield return Capture("eyewall");
        Call(mod,"Systems",7,10);Set(mod,"reset",true);
        yield return null;yield return Capture("tornado");
        for(int shape=1;shape<=7;shape++){
            if(shape==7){
                double seaAngle=anchor.AngleRadians;
                int n=0;
                while(n++<160 && p.GetTerrainHeightAtAngle(seaAngle,false)>-20)seaAngle-=.003;
                var ocean=pilot.location.Value;
                ocean.position=Double2.CosSin(seaAngle,p.Radius+92);ocean.velocity=Double2.zero;
                pilot.physics.SetLocationAndState(ocean,true);
                PlayerController.main.cameraDistance.Value=380;Set(mod,"reset",true);
                yield return null;yield return null;
                Debug.Log("[QA] TEST water terrain "+p.GetTerrainHeightAtAngle(seaAngle,false));
            }else Move(12,74,shape==4||shape==5?650:365);
            yield return null;
            Call(mod,"Systems",7,10);Call(mod,"Power",4,4,shape);
            yield return null;yield return null;
            Debug.Log("[QA] audit tornado "+shape+" intensity "+Get(Get(mod,"current"),"Funnel")+" resolved "+Get(Get(Get(mod,"current"),"Pattern"),"Form")+" d "+Get(Get(Get(mod,"current"),"Pattern"),"CoreDistance"));
            yield return Capture("twister"+shape);
        }
        Move(68,44,255);yield return null;yield return null;
        SFS.Audio.AudioSettings.main.soundVolume.Value=.15f;
        foreach(int mode in new[]{2,3,4,5,6,7,8,1}){
            Call(mod,"Choose",mode);
            Set(mod,"reset",true);
            yield return null;yield return null;
            if(mode==5){
                var sky=Get(mod,"sky");
                Set(sky,"wait",0f);
                yield return null;
                yield return Capture("bolt");
                yield return new WaitForSecondsRealtime(1);
            }
            yield return Capture("mode"+mode);
            Debug.Log("[QA] preset "+mode+" quads="+Get(mod,"sky").GetType().GetProperty("Quads").GetValue(Get(mod,"sky"))+" budget "+Get(mod,"budget"));
        }
        Map.manager.ToggleMap();
        yield return null;yield return null;
        Debug.Log("[QA] TEST map original "+p.frontCloudsMaterial.GetTexture("_CloudsTex")+" alpha "+p.atmosphereMaterial.GetFloat("_Alpha"));
        Debug.Log("[QA] map rendering="+Get(mod,"rendering")+" HUD="+Get(panel,"visible"));
        Map.manager.ToggleMap();yield return null;yield return null;
        Call(mod,"Choose",5);Set(mod,"reset",true);
        yield return null;
        var action=(Action)Delegate.CreateDelegate(typeof(Action),mod,mod.GetType().GetMethod("Tick",Flags));
        mod.enabled=false;
        var timer=new System.Diagnostics.Stopwatch();
        foreach(int quality in new[]{1,3}){
            Set(settings,"quality",quality);
            timer.Reset();
            double[] values=new double[90];
            for(int i=0;i<100;i++){
                yield return null;
                double before=timer.Elapsed.TotalMilliseconds;
                if(i>=10)timer.Start();
                action();
                timer.Stop();
                if(i>=10)values[i-10]=timer.Elapsed.TotalMilliseconds-before;
            }
            Array.Sort(values);
            Debug.Log("[QA] 90 ticks storm Q"+quality+" mean ms "+timer.Elapsed.TotalMilliseconds/90+" median "+values[45]+" p95 "+values[85]);
        }
        mod.enabled=true;
        if(PlayerController.main.player.Value is Rocket rocket) {
            Set(settings,"forces",true);
            var loc=rocket.location.Value;
            loc.position+=new Double2(0,1350);
            loc.velocity=new Double2(0,25);
            rocket.physics.SetLocationAndState(loc,true);
            PlayerController.main.cameraDistance.Value=25;
            Set(mod,"reset",true);
            for(int i=0;i<35;i++)yield return null;
            Set(Get(mod,"sky"),"wait",0f);
            yield return Capture("flight");
            Debug.Log("[QA] flight at "+v.ViewLocation.Height+" velocity "+v.ViewLocation.velocity.x+" ground "+Get(mod,"above")+" forces="+Get(settings,"forces"));
            Move(0,80,320);yield return null;yield return null;
            var same=Get(mod,"field");
            // Run the real force path at identical position and velocity before the next physics step.
            int acted=0,responded=0;
            for(int item=1;item<=45;item++){
                var snapshot=Get(mod,"field");
                Set(snapshot,"Mode",Enum.ToObject(Get(snapshot,"Mode").GetType(),0));
                Set(snapshot,"Large",Enum.ToObject(Get(snapshot,"Large").GetType(),item<=21?item:0));
                Set(snapshot,"Meso",Enum.ToObject(Get(snapshot,"Meso").GetType(),item<=21?0:item-21));
                float contrast=0,peak=0;
                foreach(double dx in new[]{0.0,52.0,950.0,5300.0}){
                    var target=Get(snapshot,"Choice");
                    Set(target,"Origin",rocket.location.position.Value.AngleRadians+dx/p.Radius);
                    Set(target,"Start",WorldTime.main.worldTime);
                    Set(target,"Shape",2);
                    Vector2 weak=Vector2.zero;
                    foreach(int level in new[]{1,6}){
                        Set(target,"LargeLevel",item<=21?level:4);
                        Set(target,"LocalLevel",item<=21?4:level);
                        Set(snapshot,"Choice",target);
                        Set(mod,"field",snapshot);Call(mod,"FixedUpdate");
                        var force=(Vector2)Get(mod,"applied");
                        peak=Mathf.Max(peak,force.magnitude);
                        if(level==1)weak=force;
                        else contrast=Mathf.Max(contrast,(weak-force).magnitude);
                    }
                }
                if(peak>0)acted++;
                if(contrast>1e-6f)responded++;
                else Debug.Log("[QA] TEST flat response "+item+" peak "+peak+" delta "+contrast);
            }
            Set(mod,"field",same);
            Debug.Log("[QA] TEST physics 45 active "+acted+" grade-dependent "+responded);
            Move(0,80,320);yield return null;
            Call(mod,"Systems",7,10);Call(mod,"Power",5,5,2);
            for(int i=0;i<5;i++)yield return null;
            Debug.Log("[QA] TEST force "+Get(mod,"applied")+" wind "+Get(Get(mod,"flightWeather"),"Wind")+" HUD "+Get(Get(mod,"current"),"Wind"));
            PlayerController.main.cameraDistance.Value=160000;
            for(int i=0;i<8;i++)yield return null;
            Debug.Log("[QA] TEST force at orbit zoom "+Get(mod,"applied")+" wind "+Get(Get(mod,"flightWeather"),"Wind"));
            Set(settings,"forces",false);Call(mod,"FixedUpdate");Debug.Log("[QA] TEST off "+Get(mod,"applied"));
            PlayerController.main.cameraDistance.Value=16000;
            yield return null;yield return null;
            Debug.Log("[QA] far rendering="+Get(mod,"rendering"));
        }
        Call(mod,"Choose",0);
        Debug.Log("[QA] done");
        Application.Quit();
    }
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static object Get(object obj,string s)=>obj.GetType().GetField(s,Flags).GetValue(obj);
    static void Set(object obj,string s,object value)=>obj.GetType().GetField(s,Flags).SetValue(obj,value);
    static void Call(object obj,string s,params object[] args)=>obj.GetType().GetMethod(s,Flags).Invoke(obj,args);
    IEnumerator Capture(string name) {
        var c=WorldView.main.scaledSpace.Value?GameCamerasManager.main.scaledWorld_Camera.camera:WorldView.main.worldCamera.camera;
        var rt=RenderTexture.GetTemporary(1280,720,24);
        c.targetTexture=rt;
        pending=c;shot=name;
        yield return null;
        yield return new WaitForEndOfFrame();
        pending=null;
        var old=RenderTexture.active;
        RenderTexture.active=rt;
        var view=new Texture2D(1280,720,TextureFormat.RGB24,false);
        view.ReadPixels(new Rect(0,0,1280,720),0,0);
        view.Apply();
        RenderTexture.active=old;
        c.targetTexture=null;
        RenderTexture.ReleaseTemporary(rt);
        File.WriteAllBytes(Path.Combine(Application.dataPath,"..","..",name+"-world.jpg"),view.EncodeToJPG(93));
        Destroy(view);
        yield return null;
    }
    string shot;
    Camera pending,ui;
    void LateUpdate() {
        if(!pending)return;
        var target=pending.targetTexture;
        var old=RenderTexture.active;
        RenderTexture.active=target;
        GL.Clear(true,true,Color.green);
        pending.Render();
        if(ui){
            ui.targetTexture=target;
            ui.GetComponent<Camera>().aspect=1280f/720;
            ui.Render();
            ui.targetTexture=null;
        }
        var read=new Texture2D(1280,720,TextureFormat.RGB24,false);
        RenderTexture.active=target;
        read.ReadPixels(new Rect(0,0,1280,720),0,0); read.Apply();
        RenderTexture.active=old;
        Debug.Log("[QA] readback: "+read.GetPixel(600,620)+" enabled "+pending.enabled+" near "+pending.nearClipPlane+" far "+pending.farClipPlane);
        File.WriteAllBytes(Path.Combine(Application.dataPath,"..","..",shot+"-manual-world.jpg"),read.EncodeToJPG(93));
        Destroy(read);
    }
}


