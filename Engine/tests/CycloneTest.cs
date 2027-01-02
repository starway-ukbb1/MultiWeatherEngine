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
        if (Time.realtimeSinceStartup > start + 480) Application.Quit();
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
        int grade=6; object Storm(object frame,int id,out double centreAngle){
            var world=Get(Get(frame,"Choice"),"World");
            double dt=(double)Get(frame,"Time")-(double)Get(world,"Time");
            foreach(var body in (Array)Get(world,"Items")){
                if(id!=0?(int)Get(body,"Id")!=id:(int)Get(body,"Group")==0||Get(body,"Broad").ToString()!="Typhoon"||(int)Get(body,"Grade")!=grade)continue;
                centreAngle=((double)Get(body,"X")+(double)body.GetType().GetMethod("Travel",Flags).Invoke(body,new object[]{dt}))/planet.Radius;
                return body;
            }
            throw new Exception("test storm disappeared");
        }
        double home=center.LaunchPadLocation.position.AngleRadians;
        string tag=File.Exists(Path.Combine(Application.dataPath,"..","old-eye"))?"orig":"rev";
        for(grade=6;grade<=8;grade++){
        Call(mod,"Choose",0);
        for(int i=0;i<10;i++){PlaceAt(home,16000);yield return null;}
        Call(mod,"Systems",12,7);Call(mod,"Power",grade,6,0);
        for(int i=0;i<12;i++)yield return null;
        var selected=Storm(Get(mod,"field"),0,out double at);
        int tracked=(int)Get(selected,"Id");
        float sr=(float)Get(selected,"Radius");
        void PlaceAt(double a,float zoom){
            var loc=pilot.location.Value;
            loc.position=Double2.CosSin(a,planet.Radius+Math.Max(0,planet.GetTerrainHeightAtAngle(a,true))+90);
            loc.velocity=Double2.zero;pilot.physics.SetLocationAndState(loc,true);
            PlayerController.main.cameraDistance.Value=zoom;
        }

        foreach(string view in new[]{"wall","zoom"}){
            int count=view=="wall"?360:240;
            var times=new float[count];int over=0;
            for(int j=-30;j<count;j++){
                Storm(Get(mod,"field"),tracked,out at);
                float z=view=="wall"?16000:30000+21000*(1-Math.Abs(120-Math.Max(j,0))/120f);
                PlaceAt(at+(view=="wall"?.18:0)*sr/planet.Radius,z);
                yield return null;
                if(j>=0){times[j]=Time.unscaledDeltaTime*1000;if(times[j]>33.34f)over++;}
            }
            Array.Sort(times);
            Debug.Log("[BENCH] "+grade+"-"+view+" n="+count+" median="+times[count/2]+" p95="+times[count*95/100-1]+" max="+times[count-1]+" slow="+over);
        }
        foreach(string stage in new[]{"wall8","wall16","left","eye16","eye30","eye40","eye45","eye48","eye51","band","edge","peak"}){
            int zoom=stage=="wall8"?8700:stage=="eye30"?30000:stage=="eye40"?40000:stage=="eye45"?45000:stage=="eye48"?48000:stage=="eye51"?51000:16000;
            double dx=stage=="left"?-.18:stage=="band"?.42:stage=="edge"?.1:stage.StartsWith("eye")?0:.18;
            double a=0;
            if(stage=="peak"){
                float peak=0;
                var frame=Get(mod,"field");
                Storm(frame,tracked,out at);
                for(int j=30;j<=62;j++){
                    var col=frame.GetType().GetMethod("Column",Flags).Invoke(frame,new object[]{at+j*.01*sr/planet.Radius});
                    float b=(float)Get(Get(col,"Pattern"),"Bands");
                    if(b>peak){peak=b;dx=j*.01;}
                }
            }
            for(int i=0;i<24;i++){
                Storm(Get(mod,"field"),tracked,out at);
                a=at+dx*sr/planet.Radius;
                PlaceAt(a,zoom);yield return null;
            }
            yield return new WaitForEndOfFrame();
            var f=Get(mod,"field");
            var w=f.GetType().GetMethod("Column",Flags).Invoke(f,new object[]{a});
            var p=Get(w,"Pattern");
            string key=grade+"-"+stage;
            Debug.Log("[CY] "+key+" grade="+Get(p,"Grade")+" type="+Get(p,"Large")+" eye="+Get(p,"Eye")+" wall="+Get(p,"Wall")+" bands="+Get(p,"Bands")+" cover="+Get(w,"Cover")+" wind="+Get(w,"Wind")+" top="+Get(w,"CloudTop")+" zoom="+v.viewDistance.Value+" disk="+Get(Get(mod,"far"),"appliedAlpha")+" scaled="+v.scaledSpace.Value+" quads="+((bool)Get(mod,"rendering")?Get(Get(mod,"sky"),"Quads"):0));
            var tex=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Application.dataPath,"..","..",tag+"-"+key+".jpg"),tex.EncodeToJPG(92));Destroy(tex);
        }}        Debug.Log("[QA] done");Application.Quit();
    }
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static object Get(object obj,string s)=>obj.GetType().GetField(s,Flags)?.GetValue(obj)??obj.GetType().GetProperty(s,Flags).GetValue(obj);
    static void Set(object obj,string s,object value)=>obj.GetType().GetField(s,Flags).SetValue(obj,value);
    static void Call(object obj,string s,params object[] args)=>obj.GetType().GetMethod(s,Flags).Invoke(obj,args);
}









