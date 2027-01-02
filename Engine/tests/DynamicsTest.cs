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
        if (Time.realtimeSinceStartup > start + 100) Application.Quit();
    }
    IEnumerator Start() {
        start=Time.realtimeSinceStartup;
        Application.runInBackground=true;
        Debug.Log("[QA] "+SystemInfo.graphicsDeviceName);
        foreach(var s in new[]{"Sprites/Default","UI/Default","Unlit/Transparent","Particles/Standard Unlit","Hidden/Internal-Colored"}) Debug.Log("[QA] "+s+" "+Shader.Find(s));
        while (!GameManager.main || !WorldView.main || !WorldView.main.ViewLocation.planet) yield return null;
        for(int i=0;i<80;i++) yield return null;
        var mod=GameObject.Find("SpinSync").GetComponent<MonoBehaviour>();
        var pilot=PlayerController.main.player.Value as Rocket;
        var center=Base.planetLoader.spaceCenter;
        var slot=(WorldSave)GameManager.main.GetType().GetMethod("CreateWorldSave",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public).Invoke(GameManager.main,null);
        slot.rockets[0].location.address="Earth";
        slot.rockets[0].location.position=center.LaunchPadLocation.position+new Double2(-150,70).Rotate((center.angle-90)*Math.PI/180);
        slot.rockets[0].location.velocity=slot.rockets[0].location.position.normalized*(-35);
        slot.state.playerAddress="Rocket:0";slot.state.mapView=false;slot.state.cameraDistance=280;
        GameManager.main.LoadSave(slot,false,new MsgNone());
        for(int i=0;i<12;i++)yield return null;
        pilot=PlayerController.main.player.Value as Rocket;
        var d=mod.GetType().Assembly.GetType("SpinSync.Dynamics");
        var f=BindingFlags.Static|BindingFlags.NonPublic;
        object Run(string method,params object[] args)=>d.GetMethod(method,f).Invoke(null,args);
        var earth=Base.planetLoader.planets["Earth"];
        var moon=Base.planetLoader.planets["Moon"];
        var venus=Base.planetLoader.planets["Venus"];
        var orig=earth.orbit;
        Run("Start");
        yield return new WaitForSecondsRealtime(5);
        Debug.Log("[DYN] drop changed="+(earth.orbit!=orig)+" status="+d.GetField("Status",f).GetValue(null));
        Run("Reset");
        Run("Start");
        double t=WorldTime.main.worldTime;
        var l=earth.GetLocation(t);
        var old=l.velocity;
        Run("Push",earth,new Double2(100,0));
        Run("Tick");
        Debug.Log("[DYN] impulse="+(earth.GetLocation(t).velocity-old).x+" expected="+(100*6.67430e7/earth.mass));
        Run("Reset");
        Debug.Log("[DYN] reset="+(earth.orbit==orig));
        foreach(var a in new[]{moon,venus}){
            Run("Start");
            var original=a.orbit;
            var parent=a==moon;
            var x=parent?Double2.zero:earth.GetLocation(t).position;
            var v=parent?Double2.zero:earth.GetLocation(t).velocity;
            var r=earth.Radius+a.Radius;
            var vel=parent?new Double2(-20,-Math.Sqrt(earth.mass/r)):new Double2(-20,0);
            a.orbit=new Orbit(new Location(t,a.parentBody,x+new Double2(r-1,0),v+vel),true,false);
            Run("Contact",a,earth,t);
            var u=a.GetLocation(t).velocity-(parent?Double2.zero:earth.GetLocation(t).velocity);
            Debug.Log("[DYN] "+a.codeName+" rebound="+u.x+" expected=11 status="+d.GetField("Status",f).GetValue(null));
            Run("Reset");
            a.orbit=original;
        }
        Run("Start");
        var vo=venus.orbit;
        var m=moon.GetLocation(t);
        var e=earth.GetLocation(t);
        var centerPos=e.position+m.position;
        var centerVel=e.velocity+m.velocity;
        venus.orbit=new Orbit(new Location(t,venus.parentBody,centerPos+new Double2(venus.Radius+moon.Radius-1,0),centerVel-new Double2(20,0)),true,false);
        d.GetField("last",f).SetValue(null,t-.01);
        Run("Tick");
        var rel=venus.GetLocation(t).velocity-earth.GetLocation(t).velocity-moon.GetLocation(t).velocity;
        Debug.Log("[DYN] cross="+rel.x+" expected=11 status="+d.GetField("Status",f).GetValue(null));
        Run("Reset");
        venus.orbit=vo;
        Application.Quit();
    }
}

