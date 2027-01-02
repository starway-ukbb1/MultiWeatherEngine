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
        var asm=d.Assembly;
        var fusion=asm.GetType("SpinSync.Fusion");
        var scars=asm.GetType("SpinSync.Scars");
        var origMoon=moon.orbit;
        var mass=earth.mass;
        var t=WorldTime.main.worldTime;
        var r=earth.Radius+moon.Radius;
        double a=center.LaunchPadLocation.position.AngleRadians+.02;
        var up=Double2.CosSin(a);
        var h0=earth.GetTerrainHeightAtAngle(a,true);
        moon.orbit=new Orbit(new Location(t,earth,up*(r-1),new Double2(-20,-Math.Sqrt(mass/r)).Rotate(a)),true,false);
        fusion.GetField("Enabled",f).SetValue(null,true);
        Run("Contact",moon,earth,t);
        Run("Tick");
        Debug.Log("[FUSE] mass="+(earth.mass==mass+moon.mass)+" moonHidden="+!moon.mapHolder.gameObject.activeSelf+" status="+d.GetField("Status",f).GetValue(null));
        Debug.Log("[CUT] h0="+h0+" h1="+earth.GetTerrainHeightAtAngle(a,true)+" "+scars.GetField("Note",f).GetValue(null));
        if(!Map.manager.mapMode.Value) Map.manager.ToggleMap();
        yield return new WaitForSecondsRealtime(1);
        foreach(int distance in new[]{30000,1200000}){
            if(distance>100000) {
                var list=(IList)scars.GetField("hits",f).GetValue(null);
                foreach(var hit in list) hit.GetType().GetField("time").SetValue(hit,WorldTime.main.worldTime-80);
            }
            Map.view.view.target.Value=earth.mapPlanet;
            var terrain=earth.mapHolder.GetComponentInChildren<SFS.World.Terrain.DynamicTerrain>();
            Map.view.view.position.Value=distance>100000?Double2.zero:Double2.CosSin(a+terrain.transform.localEulerAngles.z*Math.PI/180)*earth.Radius;
            Map.view.view.distance.Value=distance;
            for(int k=0;k<42;k++)yield return null;
            yield return new WaitForEndOfFrame();
            var tex=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Application.dataPath,"..","impact"+distance+".png"),tex.EncodeToPNG());
            Destroy(tex);
        }
        Run("Reset");
        moon.orbit=origMoon;
        Debug.Log("[RESTORE] mass="+(earth.mass==mass)+" moon="+moon.mapHolder.gameObject.activeSelf+" height="+earth.GetTerrainHeightAtAngle(a,true));
        Application.Quit();
    }
}
