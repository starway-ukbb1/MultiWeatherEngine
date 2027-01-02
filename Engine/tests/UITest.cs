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
        void Move(double dx){
            var loc=pilot.location.Value;
            loc.position=center.LaunchPadLocation.position+new Double2(dx,45).Rotate((center.angle-90)*Math.PI/180);
            loc.velocity=Double2.zero;
            pilot.physics.SetLocationAndState(loc,true);
            PlayerController.main.cameraDistance.Value=280;
        }
        IEnumerator Shot(string name){
            for(int i=0;i<10;i++)yield return null;
            yield return new WaitForSecondsRealtime(.35f);
            yield return new WaitForEndOfFrame();
            Debug.Log("[UI] "+name+" owned="+Get(pop,"owned")+" near="+Get(Get(mod,"station"),"near")+" debug="+Get(panel,"open")+" planet="+v.ViewLocation.planet.codeName);
            var card=(RectTransform)Get(pop,"card");
            Debug.Log("[SIZE] "+name+" zoom="+v.viewDistance.Value+" pixels="+card.rect.size*card.lossyScale.x+" position="+card.position);
            var tex=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Application.dataPath,"..","..",name+".jpg"),tex.EncodeToJPG(94));Destroy(tex);
        }
        Move(-55);yield return Shot("ui-station");
        Call(panel,"Toggle");yield return Shot("ui-both");
        Call(panel,"Toggle");
        Call(pop,"Details");yield return Shot("ui-more");
        Call(pop,"Details");
        Move(-55);PlayerController.main.cameraDistance.Value=560;yield return Shot("ui-mid");
        Move(-55);PlayerController.main.cameraDistance.Value=840;yield return Shot("ui-far");
        Move(-100);PlayerController.main.cameraDistance.Value=180;yield return Shot("ui-near");
        Call(panel,"Toggle");
        Move(410);yield return Shot("ui-away");
        Call(panel,"ForecastToggle");yield return Shot("ui-local");
        Call(panel,"ForecastToggle");yield return Shot("ui-close");
        Call(panel,"Toggle");Move(-55);yield return Shot("ui-return");
        Set(opts,"station",false);Call(panel,"Toggle");
        Call(mod,"Choose",5);
        double pad=center.LaunchPadLocation.position.AngleRadians;
        double sea=pad;
        for(int i=1;i<500;i++){
            sea=pad-i*120/center.Planet.Radius;
            if(center.Planet.GetTerrainHeightAtAngle(sea,false)<-10)break;
        }
        foreach(string stage in new[]{"water","ground","rise"}){
            double a=stage=="water"?sea:pad;
            double height=stage=="water"?-5:center.Planet.GetTerrainHeightAtAngle(a,true)+(stage=="ground"?-4:30);
            for(int i=0;i<18;i++){
                var loc=pilot.location.Value;loc.position=Double2.CosSin(a,center.Planet.Radius+height);
                loc.velocity=Double2.zero;pilot.physics.SetLocationAndState(loc,true);
                PlayerController.main.cameraDistance.Value=280;
                yield return null;
            }
            yield return new WaitForEndOfFrame();
            Debug.Log("[SURFACE] "+stage+" actual="+v.ViewLocation.Height+" floor="+Get(mod,"terrainHeight")+" wet="+Get(Get(mod,"surface"),"Sea")+" sky="+Get(mod,"rendering")+" rain="+Get(Get(mod,"current"),"Rain")+" force="+Get(mod,"applied"));
            var tex=ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Application.dataPath,"..","..","ui-"+stage+".jpg"),tex.EncodeToJPG(94));Destroy(tex);
        }
        Debug.Log("[QA] done");Application.Quit();
    }
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static object Get(object obj,string s)=>obj.GetType().GetField(s,Flags)?.GetValue(obj)??obj.GetType().GetProperty(s,Flags).GetValue(obj);
    static void Set(object obj,string s,object value)=>obj.GetType().GetField(s,Flags).SetValue(obj,value);
    static void Call(object obj,string s,params object[] args)=>obj.GetType().GetMethod(s,Flags).Invoke(obj,args);
}
