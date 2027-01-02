using System;
using SFS;
using SFS.World;
using SFS.WorldBase;
using UnityEngine;
using static MultiWeatherEngine.SkyBatch;

namespace MultiWeatherEngine
{
    // Original metre-scale scenery in the launch site's local tangent frame.
    internal sealed class Station : IDisposable
    {
        internal Double2 position;
        internal bool near;
        internal float range;
        internal Weather reading;
        internal readonly Weather[] outlook=new Weather[3];
        Planet home;
        double azimuth,altitude;
        Site site;
        Quaternion orientation;
        // Same local frame and depth as the rendered building.
        internal Vector2 Project(Camera camera,float x,float y){
            Vector2 origin=WorldView.ToLocalPosition(position);
            return camera.WorldToScreenPoint(new Vector3(origin.x,origin.y,.14f)+orientation*new Vector3(x,y,0));
        }
        SkyBatch building,instruments;
        float next,spin,wind;
        int oldMode=-1;
        float dailyRefresh;
        sealed class Daily {
            internal volatile bool Ready;
            internal float Rain,Snow;
            internal int Key;
        }
        Daily pending;
        internal float dailyRain,dailySnow;

        internal void Leave() {near=false;next=-1;}
        internal void Update(WeatherController app,Camera cam,bool active)
        {
            var center=Base.planetLoader.spaceCenter;
            if(center==null || center.Planet!=app.planet){Leave();return;}
            if(home!=app.planet)
            {
                home=app.planet;
                var pad=center.LaunchPadLocation.position;
                double phi=(center.angle-90)*Math.PI/180;
                azimuth=(pad+new Double2(-126,0).Rotate(phi)).AngleRadians;
                altitude=home.GetTerrainHeightAtAngle(azimuth,true);
                site=app.grid.At(azimuth,out _);
                position=Double2.CosSin(azimuth,home.Radius+altitude);
                orientation=Quaternion.Euler(0,0,(float)(azimuth*Mathf.Rad2Deg)-90f);
                Leave();
            }
            var player=PlayerController.main?PlayerController.main.player.Value:null;
            range=player && player.location && player.location.planet.Value==home ?
                (float)(player.location.position.Value-position).magnitude:float.PositiveInfinity;
            bool was=near;
            Vector2 local=WorldView.ToLocalPosition(position);
            float dist=WorldView.main.viewDistance.Value;
            near=active && app.settings.station && range<=(was?210:165) && dist<(was?1200:850);
            bool draw=dist<5500 && ((Vector2)cam.transform.position-local).sqrMagnitude<Mathf.Pow(dist*cam.aspect+60,2);
            if(!draw && !near)return;
            int mode=app.field.Key;
            if(pending!=null&&pending.Ready){
                if(pending.Key==mode){dailyRain=pending.Rain;dailySnow=pending.Snow;}
                pending=null;
            }
            if(!was && near || mode!=oldMode || Time.unscaledTime>=next)
            {
                if(mode!=oldMode || !was)dailyRefresh=0;
                oldMode=mode;next=Time.unscaledTime+.28f;
                reading=app.At(azimuth,(float)altitude+10,10,site,0);
                if(near)for(int i=0;i<3;i++)outlook[i]=app.At(azimuth,(float)altitude+10,10,site,60+120*i);
                if(near&&pending==null&&Time.unscaledTime>=dailyRefresh){
                    dailyRefresh=Time.unscaledTime+90;
                    var job=pending=new Daily{Key=mode};
                    Snapshot f=app.field;
                    double a=azimuth;float h=(float)altitude+10;Site ground=site;
                    System.Threading.ThreadPool.QueueUserWorkItem(_=>{
                        try{
                            for(int i=0;i<192;i++){
                                float later=450*(i+Forecast.Cell(1951,i,0));
                                f.Choice.World=f.Choice.World.Until(f.Time+later,false);
                                var weather=f.Read(a,h,10,ground,later);
                                job.Rain+=weather.RainRate*.125f;
                                job.Snow+=weather.SnowRate*.125f;
                            }
                        }catch(Exception){job.Key=~mode;}
                        finally{job.Ready=true;}
                    });
                }
            }
            if(!draw)return;
            if(building==null)
            {
                var shader=Shader.Find("Sprites/Default")??Shader.Find("UI/Default");
                building=new SkyBatch(Texture2D.whiteTexture,shader,490,3000);
                instruments=new SkyBatch(Texture2D.whiteTexture,shader,42,3000);
                Build();building.Upload(120);
            }
            var world=new Vector3(local.x,local.y,.14f);
            building.World(cam,world,orientation);
            if(dist>1800)return;
            Animate(app.field.Time);
            world.z=.11f;instruments.World(cam,world,orientation);
        }
        static Color ColorOf(int c)=>new Color32((byte)(c>>16),(byte)(c>>8),(byte)c,255);
        void Block(float x,float y,float width,float h,int c)=>building.Stamp(Solid,x+width*.5f,y+h*.5f,width,h,ColorOf(c));
        void Beam(float x,float y,float u,float v,float w,int c)=>building.Line(Solid,x,y,u-x,v-y,w,ColorOf(c));
        const int cream=0xe9e5df,white=0xfaf7f1,gray=0x999590,trim=0x726e6b,iron=0x504e4e,
            slate=0x455058,steel=0xb6b2ac,red=0xb65942;
        void Build()
        {
            // Open lattice mast, bracing and guy wires behind the operations room.
            Beam(16,34,8,0,.064f,trim); Beam(16,34,24,0,.064f,trim);
            for(int i=0;i<10;i++)
            {
                float y=i*3.65f,a=2.15f-i*.17f,b=a-.17f;
                int color=i>=6 && i%2==1?red:trim;
                Beam(16-a,y,16+b,y+3.65f,.16f,color);
                Beam(16+a,y,16-b,y+3.65f,.16f,color);
                Beam(16-a,y,16-b,y+3.65f,.39f,color);
                Beam(16+a,y,16+b,y+3.65f,.39f,color);
                Block(16-a,y,a*2,.18f,iron);
            }
            Block(15.87f,36.4f,.26f,3.7f,iron);
            Block(14.6f,36.5f,2.8f,.33f,trim);
            Block(14.2f,31,5.6f,.3f,iron);
            Block(18.9f,30.9f,.17f,1.6f,iron);
            Block(18.7f,32.25f,.57f,.55f,red);
            Block(13.8f,-.28f,4.4f,1.45f,gray);
            // Utility wing, insulated wall panels and a recessed segmented service door.
            Block(-24,-.74f,35,1.8f,trim);Block(-23.4f,.4f,33.8f,8.9f,cream);
            Block(-23.4f,.4f,33.8f,2.1f,0xb6ab9c);Block(-23.4f,2.42f,33.8f,.15f,white);
            for(int i=0;i<18;i++)Block(-23.3f+1.93f*i,2.62f,.042f,6.63f,0xcfcac3);
            Block(-23.7f,9.08f,34.4f,.48f,gray);Block(-23.7f,9.51f,34.4f,.18f,white);
            Block(-22.3f,.12f,7.9f,7.7f,trim);Block(-21.95f,.13f,7.25f,7.12f,0x888683);
            for(int i=1;i<9;i++)Block(-21.98f,.08f+i*.8f,7.29f,.072f,iron);
            Block(-22.3f,7.65f,7.9f,.19f,white);
            for(int i=0;i<3;i++)
            {
                float x=3.2f+2.05f*i;
                Block(x,4,1.6f,2.38f,trim);Block(x+.13f,4.12f,1.34f,2.05f,slate);
                Block(x+.13f,5.63f,1.34f,.5f,0x798c96);Block(x-.06f,3.96f,1.72f,.13f,white);
            }
            // Instrument lab and glazed observation gallery.
            Block(-12.7f,-.3f,14.4f,15.1f,white);Block(-12.36f,0,13.74f,14.6f,cream);
            Block(-11.44f,.1f,3.94f,9.55f,steel);Block(-10.95f,0,2.96f,5.41f,iron);
            Block(-10.73f,.09f,2.51f,5.06f,gray);Block(-10.49f,3,2,.95f,slate);
            Block(-7.15f,0,.26f,9.75f,gray);
            Block(-6,3.89f,6.3f,2.7f,0x656263);
            for(int j=0;j<7;j++)Block(-5.9f,4.14f+j*.345f,6,.115f,steel);
            Block(-13.4f,9.81f,15.8f,.88f,trim);
            Block(-13,10.65f,15,3.64f,iron);
            for(int i=0;i<7;i++)
            {
                float x=-12.76f+i*2.08f;
                Block(x,10.95f,1.87f,3.05f,slate);
                Block(x,12.04f,1.87f,1.96f,0x75848a);
                Block(x,13.29f,1.87f,.71f,0x89979c);
            }
            Block(-13.5f,14.27f,16,.76f,gray);Block(-13.5f,14.84f,16,.29f,white);
            Block(-10.9f,15.13f,10.6f,1.63f,steel);
            Block(-10,16.7f,8.8f,1.3f,iron);
            // Faceted weather radar dome shaded in narrow vertical strips.
            for(int i=0;i<80;i++)
            {
                float a=Mathf.PI*i/80,b=Mathf.PI*(i+1)/80;
                float x0=-5.6f-5.48f*Mathf.Cos(a),x1=-5.6f-5.48f*Mathf.Cos(b);
                float f=-Mathf.Cos((a+b)*.5f);
                Color lit=Color.Lerp(ColorOf(0xb2aeaa),ColorOf(white),.16f+.84f*Mathf.Sqrt(Mathf.Max(0,1-(f+.19f)*(f+.19f))));
                building.Section(x0,x1,21.5f,5.48f*Mathf.Sin(a),5.48f*Mathf.Sin(b),Color.Lerp(lit,ColorOf(gray),.42f),lit);
            }
            Block(-11.08f,21.29f,10.96f,.115f,0xbbb9b6);
            Block(-11.08f,21.43f,10.96f,.082f,white);
            Block(-10.42f,18.65f,9.64f,.065f,gray);
            Block(-10.42f,24.2f,9.64f,.063f,0xd4d0ca);
            Block(-20.6f,9.68f,.17f,10,iron);Block(-21.2f,16.1f,1.38f,.25f,trim);
            Block(-20.67f,19.42f,.31f,.45f,red);
            Block(6.3f,9.68f,.22f,6.9f,trim);Block(6.22f,16.29f,.38f,.44f,iron);
        }
        void Animate(double seconds)
        {
            instruments.Begin();
            float dt=Mathf.Min(Time.deltaTime,.1f);
            wind=Mathf.Lerp(wind,reading.Wind,1-Mathf.Exp(-dt*4));
            spin=Mathf.Repeat(spin+dt*(.18f+Mathf.Abs(wind)*.96f),Mathf.PI*2);
            for(int i=0;i<3;i++)
            {
                float x=Mathf.Sin(spin+i*2.0944f)*1.56f;
                instruments.Line(Solid,16,39.9f,x,.055f,.15f,ColorOf(iron));
                instruments.Stamp(Solid,16+x,39.94f,.61f,.53f,ColorOf(trim));
                instruments.Stamp(Solid,16+x,40.15f,.62f,.12f,ColorOf(white));
            }
            float dx=(float)Math.Tanh(wind*.21f),x0=6.42f,y0=16.09f;
            for(int i=0;i<6;i++)
            {
                float dy=-(1-Mathf.Abs(dx))*.82f+.107f*Mathf.Sin((float)(seconds*4%6.283)-i);
                instruments.Line(Solid,x0,y0,dx*.93f,dy,1.28f-.117f*i,ColorOf(i%2==0?red:white));
                x0+=dx*.89f;y0+=dy*.97f;
            }
            instruments.Upload(120);
        }
        public void Dispose(){building?.Dispose();instruments?.Dispose();}
    }
}

