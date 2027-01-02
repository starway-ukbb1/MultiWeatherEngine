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
    Action render;
    void LateUpdate(){var job=render;render=null;job?.Invoke();}
    float start;
    void Update() {
        if (Time.realtimeSinceStartup > start + 330) Application.Quit();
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
        var gm=GameManager.main;
        var create=gm.GetType().GetMethod("CreateWorldSave",Flags);
        var slot=(WorldSave)create.Invoke(gm,null);
        var folder=Path.GetFullPath(Path.Combine(Application.dataPath,"..","..","audit"));
        Directory.CreateDirectory(folder);
        var options=Get(mod,"settings");
        Set(options,"hud",false);Set(options,"forces",true);Set(options,"station",false);
        foreach(var kv in Base.planetLoader.planets)if(kv.Value.AtmosphereHeightPhysics>0)
            Debug.Log("[AIR] "+kv.Key+" air="+kv.Value.AtmosphereHeightPhysics+" radius="+kv.Value.Radius+" rings="+(bool)kv.Value.ringsMaterial+" front="+kv.Value.HasFrontClouds);
        foreach(string name in new[]{"Saturn","Uranus","Neptune","Jupiter","Venus","Mars","Titan","Earth","Sun"}){
            var p=Base.planetLoader.planets[name];
            double a=Math.PI*.5;
            double h=(p.data.hasTerrain?p.GetTerrainHeightAtAngle(a,true):0)+(name=="Sun"?185000:480);
            slot.rockets[0].location.address=name;
            slot.rockets[0].location.position=Double2.CosSin(a,p.Radius+h);
            slot.rockets[0].location.velocity=Double2.zero;
            slot.state.cameraDistance=3800;slot.state.mapAddress="Planet:"+name;
            slot.state.mapView=false;slot.state.playerAddress="Rocket:0";
            gm.LoadSave(slot,false,new MsgNone());
            for(int i=0;i<8;i++)yield return null;
            var pilot=PlayerController.main.player.Value as Rocket;
            Debug.Log("[PLANET] "+name+" active="+v.ViewLocation.planet.codeName+" pilot="+(bool)pilot+" alt="+v.ViewLocation.Height);
            int far=(int)Math.Min(1.4e8,4.4*p.Radius);
            int[] zooms={400,3800,4950,6250,7650,15000,32000,49000,51500,90000,(int)(p.Radius*.4),far,(int)(p.Radius*.4),90000,51500,49000,32000,15000,7650,6250,4950,3800,400};
            var sheet=new Texture2D(3*384,8*216,TextureFormat.RGB24,false);
            for(int i=0;i<zooms.Length;i++){
                if(pilot&&pilot.location&&pilot.location.planet.Value==p){
                    var loc=pilot.location.Value;
                    loc.position=Double2.CosSin(a,p.Radius+h);
                    loc.velocity=Double2.zero;
                    pilot.physics.SetLocationAndState(loc,true);
                }
                PlayerController.main.cameraDistance.Value=zooms[i];
                yield return null;yield return null;
                if(i==11||i==0)yield return new WaitForSecondsRealtime(.15f);
                render=()=>{
                var cam=v.scaledSpace.Value?GameCamerasManager.main.scaledWorld_Camera.camera:v.worldCamera.camera;
                void Render(int width,int height,Texture2D tex,int x,int y){
                    var rt=RenderTexture.GetTemporary(width,height,24);
                    var old=RenderTexture.active;var target=cam.targetTexture;
                    cam.targetTexture=rt;RenderTexture.active=rt;GL.Clear(true,true,Color.black);
                    cam.Render();tex.ReadPixels(new Rect(0,0,width,height),x,y,false);
                    cam.targetTexture=target;RenderTexture.active=old;RenderTexture.ReleaseTemporary(rt);
                }
                Render(384,216,sheet,384*(i%3),216*(7-i/3));
                if(i==1||i==4||i==11||i==10||i==6||i==0){
                    var view=new Texture2D(1280,720,TextureFormat.RGB24,false);
                    Render(1280,720,view,0,0);view.Apply(false);
                    File.WriteAllBytes(Path.Combine(folder,name+"-"+i+".jpg"),view.EncodeToJPG(92));Destroy(view);
                }
                };
                yield return new WaitForEndOfFrame();
                Debug.Log("[ZOOM] "+name+" "+i+" "+v.viewDistance.Value+" actual="+v.ViewLocation.planet.codeName+" scaled="+v.scaledSpace.Value+" sky="+Get(mod,"rendering")+" front="+(p.HasFrontClouds?p.frontCloudsMaterial.GetFloat("_Alpha"):-1)+" wind="+Get(Get(mod,"flightWeather"),"Wind")+" force="+Get(mod,"applied"));
            }
            if(name!="Sun")foreach(double lon in new[]{1.57079632679,.31,-2.4}){
                var loc=pilot.location.Value;
                double alt=(p.data.hasTerrain?p.GetTerrainHeightAtAngle(lon,true):0)+p.AtmosphereHeightPhysics*(lon>1?.015:lon>0?.12:.47);
                loc.position=Double2.CosSin(lon,p.Radius+alt);loc.velocity=Double2.zero;
                pilot.physics.SetLocationAndState(loc,true);
                yield return new WaitForFixedUpdate();yield return null;yield return new WaitForFixedUpdate();yield return null;
                var frame=Get(mod,"field");Set(frame,"Time",Get(mod,"forceTime"));
                var weather=frame.GetType().GetMethod("AtPosition",Flags).Invoke(frame,new[]{Get(mod,"forceAngle"),Get(mod,"forceAltitude"),Get(mod,"forceAgl")});
                var actual=Get(mod,"flightWeather");
                float Error(string k)=>Math.Abs((float)Get(weather,k)-(float)Get(actual,k));
                Debug.Log("[PROBE] "+name+" requested="+lon+","+alt+" actual="+Get(mod,"forceAngle")+","+Get(mod,"forceAltitude")+" wind="+Get(actual,"Wind")+" vertical="+Get(actual,"Vertical")+" force="+Get(mod,"applied")+" error="+(Error("Wind")+Error("Vertical")+Error("Storm")+Error("Cover")));
            }
            sheet.Apply(false);
            File.WriteAllBytes(Path.Combine(folder,name+".jpg"),sheet.EncodeToJPG(90));Destroy(sheet);
        }
        Debug.Log("[QA] done");Application.Quit();
    }
    const BindingFlags Flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
    static object Get(object obj,string s)=>obj.GetType().GetField(s,Flags).GetValue(obj);
    static void Set(object obj,string s,object value)=>obj.GetType().GetField(s,Flags).SetValue(obj,value);
    static void Call(object obj,string s,params object[] args)=>obj.GetType().GetMethod(s,Flags).Invoke(obj,args);
}
