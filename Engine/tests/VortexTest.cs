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
        double a0=center.LaunchPadLocation.position.AngleRadians;
        string tag=File.Exists(Path.Combine(Application.dataPath,"..","old-volume"))?"baseline":"volume";
        bool focus=File.Exists(Path.Combine(Application.dataPath,"..","volume-focus"));
        if(focus)tag="focus";
        void Move(double a,double height,float zoom){
            var loc=pilot.location.Value;
            loc.position=Double2.CosSin(a,planet.Radius+Math.Max(0,planet.GetTerrainHeightAtAngle(a,true))+height);
            loc.velocity=Double2.zero;pilot.physics.SetLocationAndState(loc,true);
            PlayerController.main.cameraDistance.Value=zoom;
        }
        for(int j=0;j<2048;j++){
            double candidate=a0+j*Math.PI/1024;
            if(planet.GetTerrainHeightAtAngle(candidate,true)>30&&planet.GetTerrainHeightAtAngle(candidate-.007,true)>25&&planet.GetTerrainHeightAtAngle(candidate+.007,true)>25){a0=candidate;break;}
        }
        foreach(int mode in new[]{25,9,12}){
            Call(mod,"Choose",0);
            for(int i=0;i<12;i++){Move(a0,90,1400);yield return null;}
            Call(mod,"Systems",mode==25?1:mode==9?7:12,mode==12?7:mode);Call(mod,"Power",6,6,0);
            for(int i=0;i<18;i++){Move(a0,90,1400);yield return null;}
            if(mode==12){
                for(int i=0;i<8;i++){Move(a0+.043,90,30000);yield return null;}
                Call(mod,"Systems",12,7);Call(mod,"Power",5,6,0);
            }
            int shots=0;
            for(int j=0;j<(mode==12?3500:96);j++){
                var frame=Get(mod,"field");
                var world=Get(Get(frame,"Choice"),"World");
                double dt=(double)Get(frame,"Time")-(double)Get(world,"Time");
                double a=a0;float progress=-1;
                foreach(var body in (Array)Get(world,"Items")){
                    if((int)Get(body,"Group")==0||Convert.ToInt32(Get(body,mode==12?"Broad":"Local"))!=mode)continue;
                    object[] args={dt,0f};
                    a=(double)body.GetType().GetMethod("Project",Flags).Invoke(body,args)/planet.Radius;
                    var pair=body.GetType().GetField("Pair",Flags).GetValue(body);
                    if(pair!=null)progress=(float)pair.GetType().GetMethod("Progress",Flags).Invoke(pair,new object[]{dt});
                }
                Move(mode==12?a0+.068:a+(mode==25?180:250)/planet.Radius,mode==25?229:145,mode==12?37000:mode==25?1100:1650);
                yield return null;
                if(mode==12?progress<.05+shots*.21:j!=50)continue;
                yield return new WaitForEndOfFrame();
                var w=frame.GetType().GetMethod("Column",Flags).Invoke(frame,new object[]{a});
                Debug.Log("[VX] mode="+mode+" phase="+progress+" offset="+((a-a0)*planet.Radius)+" type="+Get(Get(w,"Pattern"),"Meso")+" vertical="+Get(w,"Vertical")+" dust="+Get(w,"Dust"));
                var tex=ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(Application.dataPath,"..","..","vx-"+mode+"-"+shots+".jpg"),tex.EncodeToJPG(93));Destroy(tex);
                if(++shots==5||mode!=12)break;
            }
        }        Debug.Log("[QA] done");Application.Quit();
    }
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static object Get(object obj,string s)=>obj.GetType().GetField(s,Flags)?.GetValue(obj)??obj.GetType().GetProperty(s,Flags).GetValue(obj);
    static void Set(object obj,string s,object value)=>obj.GetType().GetField(s,Flags).SetValue(obj,value);
    static void Call(object obj,string s,params object[] args)=>obj.GetType().GetMethod(s,Flags).Invoke(obj,args);
}










