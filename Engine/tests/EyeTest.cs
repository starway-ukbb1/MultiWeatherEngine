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
        if (Time.realtimeSinceStartup > start + 280) Application.Quit();
    }
    IEnumerator Start() {
        start=Time.realtimeSinceStartup;
        Application.runInBackground=true;
        Debug.Log("[QA] "+SystemInfo.graphicsDeviceName);
        foreach(var s in new[]{"Sprites/Default","UI/Default","Unlit/Transparent","Particles/Standard Unlit","Hidden/Internal-Colored"}) Debug.Log("[QA] "+s+" "+Shader.Find(s));
        while (!GameManager.main || !WorldView.main || !WorldView.main.ViewLocation.planet) yield return null;
        for(int i=0;i<80;i++) yield return null;
        var v = WorldView.main;
        var mod=GameObject.Find("MultiWeatherEngine Weather").GetComponent<MonoBehaviour>();
        var panel=Get(mod,"panel");
        var pop=Get(panel,"forecast");
        var opts=Get(mod,"settings");Set(opts,"station",true);Set(opts,"enabled",true);
        var pilot=PlayerController.main.player.Value as Rocket;
        var center=Base.planetLoader.spaceCenter;
        var slot=(WorldSave)GameManager.main.GetType().GetMethod("CreateWorldSave",Flags).Invoke(GameManager.main,null);
        slot.rockets[0].location.address="Earth";
        slot.rockets[0].location.position=center.LaunchPadLocation.position+new Double2(-55,45).Rotate((center.angle-90)*Math.PI/180);
        slot.rockets[0].location.velocity=Double2.zero;
        slot.state.playerAddress="Rocket:0";slot.state.mapView=false;slot.state.cameraDistance=280;
        GameManager.main.LoadSave(slot,false,new MsgNone());
        for(int i=0;i<12;i++)yield return null;
        pilot=PlayerController.main.player.Value as Rocket;
        var planet=center.Planet;
        Set(opts,"station",false);
        Call(mod,"Choose",0);yield return null;yield return null;
        Call(mod,"Systems",12,7);Call(mod,"Power",8,6,0);
        PlayerController.main.cameraDistance.Value=90000;
        var far=Get(mod,"far");
        int n=(int)Get(far,"uploads");
        while((int)Get(far,"uploads")<n+2)yield return null;
        Debug.Log("[EYE] data "+JsonUtility.ToJson(planet.data.frontClouds));
        foreach(var layer in UnityEngine.Object.FindObjectsByType<FrontClouds>(FindObjectsSortMode.None)){
            if(layer.name!=planet.codeName+" Front Clouds")continue;
            var mesh=layer.GetComponent<MeshFilter>().sharedMesh;
            Debug.Log("[EYE] layer "+layer.transform.rotation+" scale "+layer.transform.lossyScale+" vertex "+mesh.vertices[0]+" uv "+mesh.uv[0]+" last "+mesh.vertices[mesh.vertexCount-1]+" uv "+mesh.uv[mesh.vertexCount-1]);
        }
        object Column(object f,double a)=>f.GetType().GetMethod("Column",Flags).Invoke(f,new object[]{a});
        var shown=Get(far,"shown");
        var origin=(double)Get(Get(shown,"Choice"),"Origin");
        var pat=Get(Column(shown,origin),"Pattern");
        double a0=(double)Get(pat,"Center");
        double radius=(float)Get(pat,"StormRadius");
        Debug.Log("[EYE] centre "+a0+" origin "+origin+" radius "+radius+" grade "+Get(pat,"Grade"));
        foreach(var stage in new[]{"left","eye","right","orbit","nearWall","nearEye"}){
            float zoom=stage=="orbit"?800000:stage.StartsWith("near")?600:90000;
            float dx=stage=="left"||stage=="nearWall"?.18f:stage=="right"?-.18f:0;
            for(int i=0;i<65;i++){
                pat=Get(Column(Get(mod,"field"),a0),"Pattern");
                a0=(double)Get(pat,"Center");
                double a=a0+dx*radius/planet.Radius;
                var loc=pilot.location.Value;
                loc.position=Double2.CosSin(a,planet.Radius+Math.Max(0,planet.GetTerrainHeightAtAngle(a,true))+90);
                loc.velocity=Double2.zero;pilot.physics.SetLocationAndState(loc,true);
                PlayerController.main.cameraDistance.Value=zoom;
                yield return null;
            }
            yield return new WaitForEndOfFrame();
            var f=Get(far,"shown");
            double phi=pilot.location.position.Value.AngleRadians;
            var w=Column(f,phi);
            float r=.5f*(float)planet.Radius/((float)planet.Radius+planet.data.frontClouds.height);
            float alpha=((Texture2D)planet.frontCloudsMaterial.GetTexture("_CloudsTex")).GetPixelBilinear(.5f+r*(float)Math.Cos(phi),.5f+r*(float)Math.Sin(phi)).a;
            var actual=Get(mod,"flightWeather");
            Debug.Log("[EYE] "+stage+" zoom="+v.viewDistance.Value+" scaled="+v.scaledSpace.Value+" HUD="+Get(panel,"reading")+" hudWind="+Get(panel,"wind")+" hudVis="+Get(Get(mod,"current"),"Visibility")+" phi="+phi+" cover="+Get(w,"Cover")+" alpha="+alpha+" eye="+Get(Get(actual,"Pattern"),"Eye")+" wall="+Get(Get(actual,"Pattern"),"Wall")+" wind="+Get(actual,"Wind")+" rain="+Get(actual,"RainRate")+" visibility="+Get(actual,"Visibility"));
            var tex=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Application.dataPath,"..","..","eye-"+stage+".jpg"),tex.EncodeToJPG(91));Destroy(tex);
        }
        // Move along a single arc in small steps. Keep the same storm id across
        // sector boundaries, independently of the currently dominant system.
        object Storm(object frame,int id,out double centreAngle){
            var world=Get(Get(frame,"Choice"),"World");
            double dt=(double)Get(frame,"Time")-(double)Get(world,"Time");
            foreach(var body in (Array)Get(world,"Items")){
                if(id!=0?(int)Get(body,"Id")!=id:(int)Get(body,"Group")==0||Get(body,"Broad").ToString()!="Typhoon"||(int)Get(body,"Grade")!=8)continue;
                centreAngle=((double)Get(body,"X")+(double)body.GetType().GetMethod("Travel",Flags).Invoke(body,new object[]{dt}))/planet.Radius;
                return body;
            }
            throw new Exception("test storm disappeared");
        }
        var selected=Storm(Get(mod,"field"),0,out double at);
        int tracked=(int)Get(selected,"Id");
        float sr=(float)Get(selected,"Radius");
        void PlaceAt(double a,float zoom){
            var loc=pilot.location.Value;
            loc.position=Double2.CosSin(a,planet.Radius+Math.Max(0,planet.GetTerrainHeightAtAngle(a,true))+90);
            loc.velocity=Double2.zero;pilot.physics.SetLocationAndState(loc,true);
            PlayerController.main.cameraDistance.Value=zoom;
        }
        float Float(object o,string key)=>Convert.ToSingle(Get(o,key));
        for(int i=-155;i<=140;i++){
            var now=Get(mod,"field");
            Storm(now,tracked,out at);
            PlaceAt(at+Math.Max(-140,i)*.0025*sr/planet.Radius,90000);
            yield return null;
            if(i< -140)continue;
            var f=Get(far,"shown");
            double a=pilot.location.position.Value.AngleRadians;
            var w=Column(f,a);
            float r=.5f*(float)planet.Radius/((float)planet.Radius+planet.data.frontClouds.height);
            float alpha=((Texture2D)planet.frontCloudsMaterial.GetTexture("_CloudsTex")).GetPixelBilinear(.5f+r*(float)Math.Cos(a),.5f+r*(float)Math.Sin(a)).a;
            var hud=Get(mod,"current");
            var actual=Get(mod,"flightWeather");
            double error=(a-(double)Get(mod,"forceAngle"))*planet.Radius;
            Debug.Log("[SCAN] "+i+" "+Float(w,"Cover")+" "+alpha+" "+Float(actual,"Wind")+" "+Float(hud,"Wind")+" "+Float(actual,"Visibility")+" "+Float(hud,"Visibility")+" "+error+" "+((double)Get(now,"Time")-(double)Get(f,"Time"))+" "+Time.unscaledDeltaTime*1000);
        }
        foreach(double x in new[]{0,.18}){
            int index=0;
            foreach(int z in new[]{600,5000,7500,16000,50000,90000,800000,90000,50000,16000,7500,5000,600}){
                for(int k=0;k<24;k++){
                    Storm(Get(mod,"field"),tracked,out at);
                    PlaceAt(at+x*sr/planet.Radius,z);yield return null;
                }
                yield return new WaitForEndOfFrame();
                var hud=Get(mod,"current");
                Debug.Log("[ZOOM] "+x+" "+v.viewDistance.Value+" "+v.scaledSpace.Value+" "+Get(panel,"reading")+" "+Get(hud,"Visibility")+" "+Get(hud,"Wind")+" "+Get(far,"appliedAlpha")+" "+Get(mod,"rendering"));
                if(index++<=6){
                    var tex=ScreenCapture.CaptureScreenshotAsTexture();
                    File.WriteAllBytes(Path.Combine(Application.dataPath,"..","..","zoom-"+(x==0?"eye":"wall")+"-"+z+".jpg"),tex.EncodeToJPG(90));Destroy(tex);
                }
            }
        }
        // Re-observe one real sea column. Only the pilot is relocated, not the storm.
        foreach(float h in new[]{90f,30f,10f,2f,1.5f,1f}){
            int stable=0;
            for(int i=0;i<120;i++){
                Storm(Get(mod,"field"),tracked,out at);
                double a=at+.18*sr/planet.Radius;
                var loc=pilot.location.Value;
                loc.position=Double2.CosSin(a,planet.Radius+Math.Max(0,planet.GetTerrainHeightAtAngle(a,true))+h);
                loc.velocity=Double2.zero;pilot.physics.SetLocationAndState(loc,true);
                PlayerController.main.cameraDistance.Value=90;
                yield return new WaitForEndOfFrame();
                stable=Math.Abs(Float(mod,"above")-h)<.15f&&(bool)Get(Get(mod,"surface"),"Sea")?stable+1:0;
                if(stable>=9&&i>=24)break;
                yield return null;
            }
            if(stable<9)throw new Exception("unstable surface placement "+h);
            var obs=mod.GetType().GetMethod("Observer",Flags).Invoke(mod,null);
            var here=Get(mod,"current");
            Debug.Log("[SURF] requested="+h+" height="+Get(mod,"above")+" sea="+Get(Get(mod,"surface"),"Sea")+" wind="+Get(here,"Wind")+" beta="+Get(here,"SprayBeta")+" local="+Get(here,"Visibility")+" ground="+Get(obs,"Visibility")+" groundHud="+Get(panel,"groundRange"));
            var tex=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Application.dataPath,"..","..","spray-"+(int)(h*10)+".jpg"),tex.EncodeToJPG(93));Destroy(tex);
        }
        var profile=mod.GetType().Assembly.GetType("MultiWeatherEngine.CloudProfile").GetMethod("From",BindingFlags.Static|BindingFlags.NonPublic);
        double reference=origin;
        foreach(string name in new[]{"clear","overcast","rain","storm","snow","fog","cell","line","wave","stratus"}){
            int mode=Array.IndexOf(new[]{"auto","clear","fair","overcast","rain","storm","snow","fog"},name);
            int meso=name=="cell"?3:name=="line"?4:name=="wave"?14:20;
            Call(mod,"Choose",0);
            for(int k=0;k<5;k++){PlaceAt(reference,8700);yield return null;}
            if(mode>0)Call(mod,"Choose",mode);
            else Call(mod,"Systems",0,meso);
            Call(mod,"Power",5,6,0);
            int startUploads=(int)Get(far,"uploads");
            for(int k=0;k<420;k++){
                PlaceAt(reference,8700);yield return null;
                var sh=Get(far,"shown");
                if(k>=32&&(int)Get(far,"uploads")>startUploads&&Get(sh,"Key").Equals(Get(Get(mod,"field"),"Key")))break;
            }
            yield return new WaitForEndOfFrame();
            var shownFrame=Get(far,"shown");
            if(!Get(shownFrame,"Key").Equals(Get(Get(mod,"field"),"Key")))throw new Exception("stale orbital snapshot "+name);
            var c=Get(mod,"column");
            var form=profile.Invoke(null,new object[]{c});
            var pixels=(Texture2D)planet.frontCloudsMaterial.GetTexture("_CloudsTex");
            float max=0,total=0,centreAlpha=0;int beyond=0;
            for(int j=0;j<512;j++){
                double a=reference+j*2*Math.PI/512;
                float rr=.5f*(float)planet.Radius/((float)planet.Radius+planet.data.frontClouds.height);
                float alpha=pixels.GetPixelBilinear(.5f+rr*(float)Math.Cos(a),.5f+rr*(float)Math.Sin(a)).a;
                float diff=Math.Abs(alpha-.91f*Float(Column(shownFrame,a),"Cover"));
                if(j==0)centreAlpha=alpha;
                total+=diff;max=Math.Max(max,diff);if(diff>.05f)beyond++;
            }
            Debug.Log("[CLOUD] "+name+" form="+Get(form,"Form")+" cover="+Get(c,"Cover")+" alpha="+centreAlpha+" tower="+Get(form,"Tower")+" layer="+Get(form,"Layer")+" band="+Get(form,"Line")+" base="+Get(c,"CloudBase")+" top="+Get(c,"CloudTop")+" globalMAE="+total/512+" max="+max+" outside5pct="+beyond);
            var tex=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Application.dataPath,"..","..","cloud-"+name+".jpg"),tex.EncodeToJPG(90));Destroy(tex);
        }
        Debug.Log("[QA] done");Application.Quit();
    }
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static object Get(object obj,string s)=>obj.GetType().GetField(s,Flags)?.GetValue(obj)??obj.GetType().GetProperty(s,Flags).GetValue(obj);
    static void Set(object obj,string s,object value)=>obj.GetType().GetField(s,Flags).SetValue(obj,value);
    static void Call(object obj,string s,params object[] args)=>obj.GetType().GetMethod(s,Flags).Invoke(obj,args);
}








