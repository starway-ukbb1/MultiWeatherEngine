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
        slot.rockets[0].location.position=center.LaunchPadLocation.position+new Double2(-55,45).Rotate((center.angle-90)*Math.PI/180);
        slot.rockets[0].location.velocity=Double2.zero;
        slot.state.playerAddress="Rocket:0";slot.state.mapView=false;slot.state.cameraDistance=280;
        GameManager.main.LoadSave(slot,false,new MsgNone());
        for(int i=0;i<12;i++)yield return null;
        pilot=PlayerController.main.player.Value as Rocket;
        var p=pilot.location.planet.Value;
        string label=mod.GetType().Assembly.GetType("SpinSync.WaterAlignment")==null?"before":"after";
        if(!Map.manager.mapMode.Value) Map.manager.ToggleMap();
        yield return new WaitForSecondsRealtime(1);
        double angle=0;
        for(int k=0;k<3600;k++){
            double a=k*Math.PI/1800;
            if(p.GetTerrainHeightAtAngle(a,false)<-50 && p.GetTerrainHeightAtAngle(a+.02,false)>0){angle=a;break;}
        }
        var t=p.mapHolder.GetComponentInChildren<SFS.World.Terrain.DynamicTerrain>();
        foreach(int distance in new[]{1000000,120000,18000,3500,1000001}){
            Map.view.view.target.Value=p.mapPlanet;
            Map.view.view.position.Value=distance>500000?Double2.zero:Double2.CosSin(angle+t.transform.localEulerAngles.z*Math.PI/180)*p.Radius;
            Map.view.view.distance.Value=distance;
            for(int j=0;j<50;j++)yield return null;
            yield return new WaitForEndOfFrame();
            var tex=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Application.dataPath,"..",label+distance+".png"),tex.EncodeToPNG());
            Destroy(tex);
            int count=0;
            float max=0;
            foreach(var tr in t.GetComponentsInChildren<Transform>()){
                if(tr.name!="Water")continue;
                count++;
                max=Mathf.Max(max,Quaternion.Angle(tr.localRotation,Quaternion.identity));
            }
            Debug.Log("[WATER] "+label+" zoom="+distance+" angle="+angle+" count="+count+" max="+max);
        }
        Application.Quit();
    }
}
