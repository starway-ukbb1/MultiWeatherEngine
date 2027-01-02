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
        foreach(string name in new[]{"cone","rope","column","wedge","multi","land","water","burst","supercell","snow","fog","rain","dust","line","typhoon"}){
            if(focus&&name!="burst"&&name!="land")continue;
            int form=Array.IndexOf(new[]{"none","rope","cone","column","wedge","multi","land","water"},name);
            int m=form>0?10:name=="burst"?9:name=="supercell"?3:name=="line"?4:name=="typhoon"?7:0;
            double origin=name=="water"?a0+.104:a0;
            if(name=="land"){
                for(int i=0;i<2048;i++){
                    double angle=a0+i*Math.PI/1024;
                    bool inland=true;
                    for(int j=-12;j<=12;j++)
                        if(planet.GetTerrainHeightAtAngle(angle+.002*j,true)<15){inland=false;break;}
                    if(inland){origin=angle;break;}
                }
            }
            Call(mod,"Choose",0);
            for(int k=0;k<8;k++){Move(origin,65,1400);yield return null;}
            if(m==0)Call(mod,"Choose",name=="rain"?4:name=="dust"?8:name=="fog"?7:6);
            else Call(mod,"Systems",m==7?12:7,m);
            Call(mod,"Power",m==7?8:4,6,Math.Max(0,form));
            for(int k=0;k<10;k++)yield return null;
            foreach(int z in form>0?new[]{1050,365}:m==9?focus?new[]{520}:new[]{4200,1300,810,520}:new[]{8700}){
                int n=focus&&m==9?480:48;
                float[] frames=new float[n];
                double a=origin;
                int id=-1;
                for(int k=0;k<n+20;k++){
                    var field=Get(mod,"field");
                    var world=Get(Get(field,"Choice"),"World");
                    double dt=(double)Get(field,"Time")-(double)Get(world,"Time");
                    foreach(var b in (Array)Get(world,"Items")){
                        if((int)Get(b,"Group")==0 || Convert.ToInt32(Get(b,"Local"))!=m || m==0)continue;
                        id=(int)Get(b,"Id");
                        a=((double)Get(b,"X")+(double)b.GetType().GetMethod("Travel",Flags).Invoke(b,new object[]{dt}))/planet.Radius;
                    }
                    double off=form>0?z*.27:m==9?z==810?z*.48:z*.18:0;
                    Move(a+off/planet.Radius,form>0?(z==365?284:220):m==9?Math.Min(360,z*.27):90,z);
                    if(k>=20)frames[k-20]=Time.unscaledDeltaTime*1000;
                    yield return null;
                }
                yield return new WaitForEndOfFrame();
                Array.Sort(frames);
                var sky=Get(mod,"sky");
                var vol=sky.GetType().GetField("volumes",Flags)?.GetValue(sky);
                var col=Get(mod,"field");
                var w=col.GetType().GetMethod("Column",Flags).Invoke(col,new object[]{a});
                var pat=Get(w,"Pattern");
                Debug.Log("[SITE] "+name+" terrain="+planet.GetTerrainHeightAtAngle(a,true)+" large="+Get(pat,"Large"));
                Debug.Log("[VOL] "+name+" z="+z+" id="+id+" form="+Get(pat,"Form")+" actual="+Get(pat,"Meso")+" vertical="+Get(w,"Vertical")+" cover="+Get(w,"Cover")+" base="+Get(w,"CloudBase")+" slices="+(vol==null?0:Get(vol,"Slices"))+" quads="+Get(sky,"Quads")+" ms="+frames[n/2]+" p95="+frames[(int)Math.Ceiling(n*.95)-1]+" count="+n+" max="+frames[n-1]);
                var tex=ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(Application.dataPath,"..","..",tag+"-"+name+"-"+z+".jpg"),tex.EncodeToJPG(94));Destroy(tex);
            }
        }
        Debug.Log("[QA] done");Application.Quit();
    }
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static object Get(object obj,string s)=>obj.GetType().GetField(s,Flags)?.GetValue(obj)??obj.GetType().GetProperty(s,Flags).GetValue(obj);
    static void Set(object obj,string s,object value)=>obj.GetType().GetField(s,Flags).SetValue(obj,value);
    static void Call(object obj,string s,params object[] args)=>obj.GetType().GetMethod(s,Flags).Invoke(obj,args);
}









