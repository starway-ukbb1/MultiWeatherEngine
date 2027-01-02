using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using HarmonyLib;
using SFS.World;
using UnityEngine;

namespace MultiWeatherEngine
{
    internal sealed partial class Population
    {
        // Save the beginning of the current step, including the derivatives.
        // The shared clock supplies the exact sub-step offset after restoration.
        internal void Write(BinaryWriter w){
            w.Write(Time);w.Write(Radius);w.Write(Seed);w.Write((int)zone);w.Write(oceans);w.Write(period);
            w.Write(serial);w.Write(BigMerges);w.Write(SmallMerges);w.Write(Deaths);w.Write(Births);
            w.Write(Items.Length);
            foreach(var b in Items){
                w.Write(b.Id);w.Write(b.Grade);w.Write(b.Shape);w.Write(b.Parent);w.Write(b.AbsorbedBy);w.Write(b.Group);
                w.Write((int)b.Broad);w.Write((int)b.Local);w.Write(b.X);w.Write(b.Radius);
                w.Write(b.Velocity);w.Write(b.Acceleration);w.Write(b.Steering);w.Write(b.Age);w.Write(b.Duration);
                w.Write(b.Energy);w.Write(b.Gain);w.Write(b.Fade);w.Write(b.Merge);
            }
        }
        internal static Population Read(BinaryReader r,double now,string name){
            double t=r.ReadDouble(),radius=r.ReadDouble();
            int seed=r.ReadInt32();var zone=(Climate)r.ReadInt32();ulong oceans=r.ReadUInt64();float period=r.ReadSingle();
            int serial=r.ReadInt32(),big=r.ReadInt32(),small=r.ReadInt32(),dead=r.ReadInt32(),born=r.ReadInt32(),count=r.ReadInt32();
            if(!(now-t>=0&&now-t<Step+.001&&radius>0&&radius<1e15&&period>=30&&period<=3600)
                ||count<0||count>100000||!Enum.IsDefined(typeof(Climate),zone))throw new InvalidDataException("frame");
            var list=new List<Body>(count);
            for(int i=0;i<count;i++){
                var b=new Body{Id=r.ReadInt32(),Grade=r.ReadInt32(),Shape=r.ReadInt32(),Parent=r.ReadInt32(),
                    AbsorbedBy=r.ReadInt32(),Group=r.ReadInt32(),Broad=(Large)r.ReadInt32(),Local=(Meso)r.ReadInt32(),
                    X=r.ReadDouble(),Radius=r.ReadSingle(),Velocity=r.ReadSingle(),Acceleration=r.ReadSingle(),
                    Steering=r.ReadSingle(),Age=r.ReadSingle(),Duration=r.ReadSingle(),Energy=r.ReadSingle(),
                    Gain=r.ReadSingle(),Fade=r.ReadSingle(),Merge=r.ReadSingle()};
                if(!(Math.Abs(b.X)<radius*4&&b.Radius>0&&b.Duration>0&&b.Age>=0&&b.Energy>=0&&b.Fade>=0&&
                    Math.Abs(b.Velocity)+Math.Abs(b.Acceleration)+Math.Abs(b.Steering)+Math.Abs(b.Gain)+Math.Abs(b.Merge)<1e6)||
                    (uint)b.Broad>=Pattern.LargeNames.Length||(uint)b.Local>=Pattern.MesoNames.Length||
                    b.Grade<1||b.Grade>(b.Broad==Large.Typhoon?8:6)||(uint)b.Shape>7)throw new InvalidDataException("body");
                list.Add(b);
            }
            if(zone==Climate.Giant||zone==Climate.Frozen){
                var revised=Forecast.Classify(name,0,false);
                if(revised.Giant()||revised==Climate.Titan)zone=revised;
            }
            return new Population(t,radius,seed,zone,oceans,period,list,serial,big,small,dead,born);
        }
    }

    internal sealed class PlanetWeather
    {
        internal Scenario Choice;
        internal int Group,Mode,Large,Meso;
        internal void Write(BinaryWriter w){
            w.Write(Group);w.Write(Mode);w.Write(Large);w.Write(Meso);
            w.Write(Choice.Origin);w.Write(Choice.Start);w.Write(Choice.LargeLevel);w.Write(Choice.LocalLevel);w.Write(Choice.Shape);
            Choice.World.Write(w);
        }
        internal static PlanetWeather Read(BinaryReader r,double now,string name){
            var p=new PlanetWeather{Group=r.ReadInt32(),Mode=r.ReadInt32(),Large=r.ReadInt32(),Meso=r.ReadInt32()};
            p.Choice=new Scenario{Origin=r.ReadDouble(),Start=r.ReadDouble(),LargeLevel=r.ReadInt32(),
                LocalLevel=r.ReadInt32(),Shape=r.ReadInt32(),World=Population.Read(r,now,name)};
            if((uint)p.Mode>8||(uint)p.Large>=Pattern.LargeNames.Length||(uint)p.Meso>=Pattern.MesoNames.Length||
                (uint)p.Choice.Shape>7||(uint)p.Choice.LocalLevel>6||(uint)p.Choice.LargeLevel>(p.Large==(int)MultiWeatherEngine.Large.Typhoon?8:7)||
                !(Math.Abs(p.Choice.Origin)<100&&Math.Abs(p.Choice.Start)<1e18))throw new InvalidDataException("selection");
            return p;
        }
    }

    public sealed partial class WeatherController
    {
        Dictionary<string,PlanetWeather> climates=new Dictionary<string,PlanetWeather>();
        bool haveClock;
        PlanetWeather activeWeather;
        internal void Record(){
            if(activeWeather==null)return;
            activeWeather.Choice=choice;activeWeather.Group=group;activeWeather.Mode=settings.mode;
            activeWeather.Large=settings.large;activeWeather.Meso=settings.meso;
        }
        internal byte[] SnapshotBytes(double world){
            if(!haveClock)return null;
            Record();
            using(var ms=new MemoryStream())
            using(var w=new BinaryWriter(ms)){
                w.Write("MultiWeatherEngine.1");w.Write(world);w.Write(timeline.Time);w.Write(climates.Count);
                foreach(var item in climates){w.Write(item.Key);item.Value.Write(w);}
                w.Write(0x43575231);
                return ms.ToArray();
            }
        }
        internal void Restore(double world,byte[] bytes){
            Leave();planet=null;grid=null;activeWeather=null;choice=default;field=default;
            current=target=default;ResetBodies();reset=true;anchorPending=true;
            insert=retune=clearManual=false;group=0;revision++;
            timeline.Sync(world);haveClock=true;
            climates=new Dictionary<string,PlanetWeather>();
            settings.mode=settings.large=settings.meso=0;
            if(bytes==null)return;
            using(var r=new BinaryReader(new MemoryStream(bytes,false))){
                string format=r.ReadString(); if((format!="MultiWeatherEngine.1"&&format!="Cirrus.1")||!(Math.Abs(r.ReadDouble()-world)<.00001))throw new InvalidDataException("slot time");
                double time=r.ReadDouble();int count=r.ReadInt32();
                if(!(Math.Abs(time)<1e18)||count<0||count>1024)throw new InvalidDataException("clock");
                var loaded=new Dictionary<string,PlanetWeather>();
                for(int i=0;i<count;i++){string name=r.ReadString();loaded.Add(name,PlanetWeather.Read(r,time,name));}
                if(r.ReadInt32()!=0x43575231||r.BaseStream.Position!=bytes.Length)throw new InvalidDataException("truncated");
                climates=loaded;timeline.Time=time;
                Debug.Log("[MultiWeatherEngine] restored "+count+" atmospheres at "+time.ToString("R"));
            }
        }
    }

    // SavingCache.GetCopy preserves WorldState identity. Bind bytes to that object
    // before SFS dispatches its asynchronous save, including cached revert saves.
    internal static class WeatherSaves
    {
        const string FileName="MultiWeatherEngine.weather";
        static readonly ConditionalWeakTable<WorldSave.WorldState,byte[]> data=new ConditionalWeakTable<WorldSave.WorldState,byte[]>();
        static readonly object gate=new object();
        static WeatherController app;
        internal static void Install(WeatherController controller){
            app=controller;
            var h=new Harmony("multiweatherengine.weather.v25");
            void Hook(Type type,string method,string handler){
                h.Patch(AccessTools.Method(type,method),postfix:new HarmonyMethod(typeof(WeatherSaves),handler));
            }
            Hook(typeof(GameManager),"CreateWorldSave",nameof(Capture));
            Hook(typeof(WorldSave),"Save",nameof(Write));
            Hook(typeof(WorldSave),"TryLoad",nameof(Read));
            Hook(typeof(GameManager),"LoadSave",nameof(Load));
            h.Patch(AccessTools.Method(typeof(FlightInfoDrawer),"Update"),prefix:new HarmonyMethod(typeof(WeatherSaves),nameof(FlightReadout)));
        }
        // SFS 1.7 splits the localized zero-value label on an ASCII colon
        // when the tracked craft disappears. Some translations use another separator.
        static bool FlightReadout(FlightInfoDrawer __instance){
            if(!app||!app.enabled||!app.settings.enabled||!PlayerController.main||!WorldTime.main||
                PlayerController.main.player.Value is Rocket)return true;
            __instance.massText.Text=__instance.thrustText.Text=__instance.thrustToWeightText.Text="–";
            __instance.partCountText.Text="0";
            double speed=WorldTime.main.timewarpSpeed;
            __instance.timewarpText.Text=(speed>1?Math.Ceiling(speed):speed)+"x";
            return false;
        }
        static void Capture(WorldSave __result){
            try{
                var bytes=app.SnapshotBytes(__result.state.worldTime);
                if(bytes!=null)data.Add(__result.state,bytes);
            }catch(Exception ex){Debug.LogWarning("[MultiWeatherEngine] capture: "+ex);}
        }
        static void Write(IFolder path,WorldSave worldSave){
            try{
                if(!data.TryGetValue(worldSave.state,out var bytes))return;
                lock(gate){
                    var file=path.GetFileUnsafe(FileName);
                    if(Directory.Exists(path.Path)){
                        string dest=Path.Combine(path.Path,FileName),temp=dest+".tmp";
                        File.WriteAllBytes(temp,bytes);
                        if(File.Exists(dest))File.Replace(temp,dest,null);else File.Move(temp,dest);
                    }else file.WriteBytes(bytes);
                }
            }catch(Exception ex){Debug.LogWarning("[MultiWeatherEngine] write: "+ex);}
        }
        static void Read(IFolder path,WorldSave worldSave,bool __result){
            if(!__result||worldSave==null)return;
            try{
                lock(gate){
                    var file=path.GetFileUnsafe(FileName);
                    if(!file.Exists())file=path.GetFileUnsafe("Cirrus.weather");
                    if(file.Exists()&&file.GetSize()<16000000)data.Add(worldSave.state,file.ReadBytes());
                }
            }catch(Exception ex){Debug.LogWarning("[MultiWeatherEngine] read: "+ex);}
        }
        static void Load(WorldSave save){
            try{
                data.TryGetValue(save.state,out var bytes);
                app.Restore(save.state.worldTime,bytes);
            }catch(Exception ex){Debug.LogWarning("[MultiWeatherEngine] restore: "+ex.Message);}
        }
    }
}
