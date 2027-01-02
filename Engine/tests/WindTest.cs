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
        slot.rockets[0].location.position=center.LaunchPadLocation.position+new Double2(-55,500).Rotate((center.angle-90)*Math.PI/180);
        slot.rockets[0].location.velocity=Double2.zero;
        var copy=(WorldSave)GameManager.main.GetType().GetMethod("CreateWorldSave",Flags).Invoke(GameManager.main,null);
        copy.rockets[0].location.address="Earth";
        copy.rockets[0].location.position=center.LaunchPadLocation.position+new Double2(55,500).Rotate((center.angle-90)*Math.PI/180);
        copy.rockets[0].location.velocity=Double2.zero;
        slot.rockets=new[]{slot.rockets[0],copy.rockets[0]};
        slot.state.playerAddress="Rocket:0";slot.state.mapView=false;slot.state.cameraDistance=280;
        GameManager.main.LoadSave(slot,false,new MsgNone());
        for(int i=0;i<12;i++)yield return null;
        pilot=PlayerController.main.player.Value as Rocket;
        var planet=center.Planet;
        Set(opts,"station",false);
        double a0=center.LaunchPadLocation.position.AngleRadians;
        for(int k=0;k<2;k++){
            var r=GameManager.main.rockets[k];
            var loc=r.location.Value;
            loc.position=center.LaunchPadLocation.position+new Double2(k==0?-55:55,500).Rotate((center.angle-90)*Math.PI/180);
            loc.velocity=Double2.zero;
            r.physics.SetLocationAndState(loc,true);
        }
        for(int i=0;i<20;i++)yield return null;
        Set(opts,"forces",true);
        Call(mod,"Choose",0);
        for(int i=0;i<8;i++)yield return null;
        Call(mod,"Systems",7,9);Call(mod,"Power",6,6,0);
        double startX=0;
        for(int i=0;i<240;i++){
            yield return new WaitForFixedUpdate();
            if(i%40!=10)continue;
            var f=Get(mod,"field");
            var world=Get(Get(f,"Choice"),"World");
            double dt=(double)Get(f,"Time")-(double)Get(world,"Time");
            foreach(var b in (Array)Get(world,"Items")){
                if((int)Get(b,"Group")==0||Convert.ToInt32(Get(b,"Local"))!=9)continue;
                double x=(double)Get(b,"X")+(double)b.GetType().GetMethod("Travel",Flags).Invoke(b,new object[]{dt});
                if(i==10)startX=x;
                Debug.Log("[MOVE] id="+Get(b,"Id")+" dx="+(x-startX)+" time="+Get(f,"Time"));
            }
            var table=Get(mod,"bodies");
            foreach(var r in GameManager.main.loadedRockets){
                if(!r||!r.rb2d){Debug.Log("[WAIT] missing body");continue;}
                object[] args={r.rb2d,null};
                var hit=table.GetType().GetMethod("TryGetValue").Invoke(table,args);
                Debug.Log("[WIND] step="+i+" pilot="+(r==pilot)+" cached="+hit+" simulated="+r.rb2d.simulated+" velocity="+r.location.velocity.Value+" acceleration="+(args[1]==null?"none":Get(args[1],"lastWind").ToString())+" timestamp="+(args[1]==null?"none":Get(args[1],"lastTime").ToString()));
            }
        }        Debug.Log("[QA] done");Application.Quit();
    }
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static object Get(object obj,string s)=>obj.GetType().GetField(s,Flags)?.GetValue(obj)??obj.GetType().GetProperty(s,Flags).GetValue(obj);
    static void Set(object obj,string s,object value)=>obj.GetType().GetField(s,Flags).SetValue(obj,value);
    static void Call(object obj,string s,params object[] args)=>obj.GetType().GetMethod(s,Flags).Invoke(obj,args);
}










