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
        Set(opts,"station",false);
        Call(panel,"Toggle");
        void Tap(int x,int y){
            Set(panel,"click",new Vector2(x,y));Set(panel,"clicked",true);Set(panel,"refresh",-1f);
        }
        yield return Shot("manager-home");
        Tap(160,245);yield return Shot("manager-add");
        Tap(160,245);yield return Shot("manager-add2");
        Tap(320,80);yield return Shot("manager-all");
        Tap(318,121);yield return Shot("manager-manual");
        Tap(113,255);yield return Shot("manager-selected");
        int id=(int)Get(panel,"selected");
        if(id==0)throw new Exception("select");
        Tap(318,548);yield return Shot("manager-grade");
        object Read(int key){
            var w=Get(Get(mod,"choice"),"World");
            return w.GetType().GetMethod("Find",Flags).Invoke(w,new object[]{key});
        }
        if((int)Get(Read(id),"Grade")!=6)throw new Exception("grade");
        Tap(82,597);yield return Shot("manager-pin");
        var dragStart=((Rect)Get(panel,"region")).position+new Vector2(35,20);
        Call(panel,"DragHeader",dragStart,true,true);
        Call(panel,"DragHeader",new Vector2(480,46),false,true);
        Call(panel,"DragHeader",new Vector2(480,46),false,false);
        yield return Shot("manager-drag");
        if(Math.Abs(((Rect)Get(panel,"region")).x-445)>1)throw new Exception("drag");
        Tap(279,597);yield return Shot("manager-confirm");
        if((int)Get(Read(id),"Id")!=id)throw new Exception("premature");
        Tap(279,597);yield return Shot("manager-deleted");
        if((int)Get(Read(id),"Id")!=0)throw new Exception("delete");
        Debug.Log("[QA] done");Application.Quit();
    }
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static object Get(object obj,string s)=>obj.GetType().GetField(s,Flags)?.GetValue(obj)??obj.GetType().GetProperty(s,Flags).GetValue(obj);
    static void Set(object obj,string s,object value)=>obj.GetType().GetField(s,Flags).SetValue(obj,value);
    static void Call(object obj,string s,params object[] args)=>obj.GetType().GetMethod(s,Flags).Invoke(obj,args);
}

