using System;
using System.Collections.Generic;
using static MultiWeatherEngine.Forecast;

namespace MultiWeatherEngine
{
    // Body coordinates are signed metres around the whole circumference.
    // The player and the rendering camera never enter a simulation step.
    // Rebuilt from the saved pair IDs, ephemerides and fade on every snapshot.
    internal sealed class OrbitPair {
        internal double separation;
        internal float dv,da,fade,duration,hand,minimum;
        internal float Progress(double dt)=>Clamp(1-fade+(float)dt/duration);
        internal double Shift(bool donor,double dt,out float depth){
            float t=Progress(dt),blend=Ramp(0,.24f,t);
            double d=separation+dt*(dv+.5*da*dt);
            double angle=hand*Math.PI*2*(t+.32*t*t);
            double r=(d+minimum*blend*hand)*(1-t*t);
            double along=r*Math.Cos(angle);
            double sway=.32*blend*along;
            depth=(float)(r*Math.Sin(angle)*(donor?.68:-.32));
            return donor?along-d-sway:-sway;
        }
    }
    internal struct Body
    {
        internal int Id,Grade,Shape,Parent,AbsorbedBy,Group;
        internal Large Broad;
        internal Meso Local;
        internal double X;
        internal float Radius,Velocity,Acceleration,Steering,Age,Duration,Energy,Gain,Fade,Merge;
        internal OrbitPair Pair;
        internal bool Swirl=>Broad==Large.Typhoon||Broad==Large.Cyclone||Broad==Large.Low||
            Broad==Large.Cutoff||Broad==Large.High||Broad==Large.Block||Broad==Large.Subtropical||
            Local==Meso.Tornado||Local==Meso.DustDevil||Local==Meso.Supercell;
        internal double Project(double dt,out float depth){
            depth=0;
            return X+Travel(dt)+(Pair==null?0:Pair.Shift(AbsorbedBy!=0,dt,out depth));
        }
        internal float Track(float dt)=>Pair==null?Speed(dt):
            (float)((Project(dt+.005,out _)-Project(dt-.005,out _))*100);
        internal bool Big=>Broad!=0;
        internal float Speed(float dt)=>Velocity+Acceleration*dt;
        internal double Travel(double dt)=>dt*(Velocity+.5*Acceleration*dt);
        internal float Weight(float dt){
            float phase=(Age+dt)/Duration;
            return Ramp(0,.16f,phase)*(1-Ramp(.72f,1,phase))*
                Math.Max(0,Energy+Gain*dt)*Math.Max(0,Fade-(AbsorbedBy==0?0:dt/(Big?100:40)));
        }
    }

    // Published frames are immutable. The simulation, renderer and short forecasts
    // share the same deterministic successor chain. A long forecast owns its branch.
    internal sealed partial class Population
    {
        internal const int Step=10;
        internal readonly double Radius,Length,Time;
        internal readonly int Seed,BigCount,SmallCount,BigMerges,SmallMerges,Deaths,Births;
        internal readonly Body[] Items;
        readonly Climate zone;
        readonly ulong oceans;
        internal readonly float period;
        readonly int serial;
        Population next;
        Population(double time,double radius,int seed,Climate climate,ulong sea,float period,
            List<Body> bodies,int serial,int bigMerges=0,int smallMerges=0,int deaths=0,int births=0){
            Time=time;Radius=radius;Length=2*Math.PI*radius;Seed=seed;zone=climate;oceans=sea;
            this.period=period;this.serial=serial;BigMerges=bigMerges;SmallMerges=smallMerges;
            Deaths=deaths;Births=births;
            Items=bodies.ToArray();
            for(int i=0;i<Items.Length;i++)Items[i].Pair=null;
            for(int i=0;i<Items.Length;i++){
                ref var b=ref Items[i];
                if(!b.Swirl||b.AbsorbedBy==0)continue;
                for(int j=0;j<Items.Length;j++){
                    ref var q=ref Items[j];
                    if(q.Id!=b.AbsorbedBy||!q.Swirl||q.Pair!=null||q.AbsorbedBy!=0)continue;
                    b.Pair=q.Pair=new OrbitPair{separation=Wrap(b.X-q.X),dv=b.Velocity-q.Velocity,
                        da=b.Acceleration-q.Acceleration,fade=b.Fade,duration=b.Big?100:40,
                        minimum=Math.Min(b.Radius,q.Radius)*.075f,hand=(b.Id%2==0?1:-1)};
                    break;
                }
            }
            foreach(var b in Items)if(b.Big)BigCount++;
            SmallCount=Items.Length-BigCount;
        }
        internal static Population Start(double now,double radius,int seed,Climate climate,ulong sea,float period,bool warm=true){
            var f=new Population(Math.Floor(now/Step)*Step-(warm?2400:0),radius,seed,climate,sea,period,new List<Body>(),0);
            return f.Until(now,false);
        }
        internal Population Until(double seconds,bool cache=true){
            var f=this;
            while(seconds>=f.Time+Step){
                if(!cache){f=f.Advance();continue;}
                var previous=f;
                lock(previous){if(previous.next==null)previous.next=previous.Advance();f=previous.next;}
            }
            return f;
        }
        // Bake a conservative longitude index only for frequently sampled frames.
        // A single-point forecast skips the index. Include travel until the next step.
        volatile Body[][] sectors;
        int queries;
        internal Body[] Nearby(double angle){
            const int N=64;
            if(sectors==null){
                if(System.Threading.Interlocked.Increment(ref queries)<5)return Items;
                var index=new Body[N][];
                var buffer=new List<Body>();
                for(int k=0;k<N;k++){
                    buffer.Clear();
                    double center=(k+.5)*Length/N;
                    foreach(var b in Items){
                        double reach=b.Radius+.5*Length/N+Step*Math.Max(Math.Abs(b.Velocity),Math.Abs(b.Speed(Step)));
                        if(b.Pair!=null||Math.Abs(Wrap(b.X-center))<=reach)buffer.Add(b);
                    }
                    index[k]=buffer.ToArray();
                }
                sectors=index;
            }
            return sectors[(int)Math.Floor(angle*(N/(Math.PI*2)))&(N-1)];
        }
        internal double Wrap(double x)=>x-Math.Floor(x/Length+.5)*Length;
        internal float Offset(Body b,double at,double lon)=>(float)Wrap(b.Project(at-Time,out _)-lon*Radius);
        float Random(int id,int salt)=>Cell(Seed+salt,id,0);
        bool Sea(double x)=>(oceans&(1UL<<((int)Math.Floor(64*x/Length)&63)))!=0;
        // Advect the impact point with its parent plus a propagating gust front.
        internal static float BurstOffset(Body b)=>Math.Sign(b.Steering)*Dynamics.BurstRadius(b.Radius)*(1.4f+.85f*Cell(412,b.Id,1));
        static float BurstMotion(float host,float steering){
            float dir=Math.Abs(host)>3?Math.Sign(host):Math.Sign(steering);
            return host*.84f+dir*(6+.32f*Math.Abs(steering));
        }
        Body Create(int id,double x,Large l,Meso m,int grade){
            bool big=l!=0;
            float scale=zone.Giant()?(float)Math.Max(1,Radius/700000):(float)Math.Min(1,Radius/260000);
            float drift=(Random(id,71)<.42f?-1:1)*(3+Random(id,72)*(big?15:21));
            if(zone!=Climate.Temperate&&zone!=Climate.Frozen)
                drift=.24f*drift-.81f*Atmospheres.Jet(zone,x/Radius,Time,Atmospheres.Deck(zone));
            if(m==Meso.DustDevil)drift*=.43f;
            return new Body{Id=id,X=Wrap(x),Broad=l,Local=m,Grade=grade,Velocity=drift,Steering=drift,
                Radius=m==Meso.DustDevil?220:scale*(big?58000+67000*Random(id,11):m==Meso.Tornado?6100+3100*Random(id,11):8500+16300*Random(id,11)),
                Duration=(m==Meso.DustDevil?110+240*Random(id,12):big?1450+2200*Random(id,12):m==Meso.Tornado?170+520*Random(id,12):370+780*Random(id,12))*
                    Math.Max(.65f,Math.Min(1.8f,period/210)),
                Energy=.34f+.36f*Random(id,19),Fade=1};
        }
        // Explicit insertion adds a new independent group, never replaces other storms.
        internal Population Add(double now,Scenario c,Large l,Meso m,int group){
            var list=new List<Body>(Items);
            int id=serial;
            l=Scale.Host(l,m);
            if(l==0)return this;
            if(zone!=Climate.Temperate&&zone!=Climate.Frozen&&!Atmospheres.Option(zone,true,(int)l))l=Large.Low;
            double x=c.Origin*Radius;
            int grade=c.LargeLevel>0?Math.Min(l==Large.Typhoon?8:6,c.LargeLevel):l==Large.Typhoon?5:4;
            var parent=Create(++id,x,l,0,grade);
            if(!zone.Giant())parent.Radius=(float)Math.Min(Radius*.27,78000);
            if(l==Large.Typhoon)parent.X+=parent.Radius*.34*Math.Sin(.58);
            parent.Group=group;parent.Shape=c.LocalLevel;
            parent.Age=.25f*parent.Duration;parent.Energy=1;
            parent.X=Wrap(parent.X-parent.Velocity*(now-Time));
            list.Add(parent);
            if(m!=0&&m!=Meso.Spiral){
                var b=Create(++id,x,0,m,c.LocalLevel==0?4:c.LocalLevel);
                b.Group=group;b.Parent=parent.Id;b.Shape=c.Shape;b.Energy=1;b.Age=.19f*b.Duration;
                b.Velocity=m==Meso.Burst?BurstMotion(parent.Velocity,b.Steering):.62f*parent.Velocity+.38f*b.Steering;
                if(m==Meso.Tornado){
                    long stamp=(long)Math.Floor(now*100);
                    b.X+=(Cell(Seed,id,stamp)<.5f?-1:1)*(620+1750*Cell(Seed+23,id,stamp));
                }
                if(m==Meso.Burst)b.X+=BurstOffset(b);
                b.X=Wrap(b.X-b.Velocity*(now-Time));
                list.Add(b);
            }
            return Copy(list,id);
        }
        Population Copy(List<Body> list,int count)=>new Population(Time,Radius,Seed,zone,oceans,period,list,count,
            BigMerges,SmallMerges,Deaths,Births+count-serial);
        internal Population Configure(int group,Scenario c,bool clear=false){
            var list=new List<Body>(Items.Length);
            foreach(var old in Items){
                var b=old;
                if(clear && b.Group!=0)continue;
                if(!clear && b.Group==group && group!=0){
                    b.Grade=b.Big?(c.LargeLevel>0?Math.Min(c.LargeLevel,b.Broad==Large.Typhoon?8:6):b.Broad==Large.Typhoon?5:4):c.LocalLevel==0?4:c.LocalLevel;
                    b.Shape=b.Big?c.LocalLevel:c.Shape;
                }
                list.Add(b);
            }
            return Copy(list,serial);
        }
        internal Body Find(int id){
            if(id>0)foreach(var b in Items)if(b.Id==id)return b;
            return default;
        }
        // Grade zero removes only the specified body. Unsupported children lose
        // weather output and follow normal decay/reassignment on the next step.
        internal Population Edit(int id,int grade,double now){
            var target=Find(id);
            if(target.Id==0||grade<0||grade>(target.Broad==Large.Typhoon?8:6))return this;
            var list=new List<Body>(Items.Length);
            foreach(var old in Items){
                var b=old;
                if(b.Id==id){
                    if(grade==0)continue;
                    b.Grade=b.Local==Meso.Tornado?Math.Max(2,Math.Min(b.Shape>=6?3:6,grade)):grade;
                }else if(grade==0){
                    if(b.Parent==id)b.Parent=0;
                    if(b.AbsorbedBy==id||target.Pair!=null&&b.Pair==target.Pair){
                        double dt=now-Time;
                        b.X=Wrap(b.Project(dt,out _)-b.Travel(dt));
                        b.AbsorbedBy=0;b.Fade=1;b.Merge=0;b.Pair=null;
                    }
                }
                list.Add(b);
            }
            return Copy(list,serial);
        }
        static int Family(Body b){
            if(b.Local==Meso.Tornado||b.Local==Meso.Supercell)return 100+(int)b.Local;
            if(!b.Big)return Scale.Convective(b.Local)&&b.Local!=Meso.Haboob?1:Scale.Cold(b.Local)?2:100+(int)b.Local;
            switch(b.Broad){
                case Large.Low:case Large.Cyclone:case Large.Cutoff:case Large.Trough:return 3;
                case Large.High:case Large.Block:case Large.Ridge:case Large.Subtropical:return 4;
                case Large.Cold:case Large.Warm:case Large.Stationary:case Large.Occluded:return 5;
                default:return 200+(int)b.Broad;
            }
        }
        [ThreadStatic] static List<Body> scratch;
        [ThreadStatic] static Body[] previousItems;
        Population Advance(){
            double time=Time+Step;
            long tick=(long)Math.Floor(time/Step);
            int id=serial,big=BigMerges,small=SmallMerges,dead=Deaths;
            var live=scratch??(scratch=new List<Body>(128));
            live.Clear();
            foreach(var old in Items){
                Body b=old;
                b.X=Wrap(b.X+b.Travel(Step));b.Velocity=b.Speed(Step);b.Age+=Step;
                b.Energy=Math.Max(.06f,Math.Min(1.16f,b.Energy+b.Gain*Step));
                if(b.AbsorbedBy!=0)b.Fade-=Step/(b.Big?100f:40f);
                if(b.Age>=b.Duration||b.Fade<.001f){dead++;continue;}
                b.Merge*=.88f;
                live.Add(b);
            }
            double rate=Math.Min(2.4,Math.Max(.32,Length/1980000));
            // Independent stochastic arrivals, no global reset or fixed number of slots.
            for(int trial=0;trial<3;trial++){
                if(Cell(Seed+404,trial,tick)>.036*rate)continue;
                double x=Cell(Seed+406,trial,tick)*Length;
                Large l=(Large)(1+(int)(21*Cell(Seed+407,trial,tick)));
                if(zone==Climate.Arid)l=(int)l<=5?Large.High:(int)l<=12?Large.Trough:(int)l<=16?Large.Low:Large.Wave;
                if(zone==Climate.Hot)l=(int)l<=9?Large.Wave:(int)l<=16?Large.Jet:Large.Low;
                if(zone==Climate.Titan)l=(int)l<=6?Large.Low:(int)l<=16?Large.High:Large.Convergence;
                if(zone.Giant())l=Scale.GiantHosts[(int)(Scale.GiantHosts.Length*Cell(Seed+413,trial,tick))];
                if(l==Large.Typhoon&&(zone!=Climate.Temperate||!Sea(x)))l=Large.Cyclone;
                if(zone==Climate.Frozen&&(l==Large.River||l==Large.Monsoon||l==Large.Convergence))l=Large.Trough;
                var b=Create(++id,x,l,0,1+(int)((l==Large.Typhoon?7:6)*Cell(Seed+408,trial,tick)));
                live.Add(b);
            }
            int total=live.Count;
            for(int i=0;i<total;i++){
                var host=live[i];
                if(!host.Big||host.AbsorbedBy!=0||host.Broad==Large.Typhoon||host.Weight(0)<.18f)continue;
                if(Cell(Seed+309,host.Id,tick)>.044f)continue;
                double x=Wrap(host.X+(Cell(Seed+310,host.Id,tick)-.5)*1.32*host.Radius);
                Meso m=(Meso)(1+(int)(24*Cell(Seed+311,host.Id,tick)));
                if(zone==Climate.Arid)m=Sea(x)?Meso.LowJet:Meso.Haboob;
                if(zone==Climate.Frozen)m=Meso.Snowband;
                if(zone==Climate.Hot)m=(int)m<=9?Meso.MountainWave:(int)m<=15?Meso.Stratus:Meso.LowJet;
                if(zone==Climate.Titan)m=(int)m<=6?Meso.Cell:(int)m<=12?Meso.SeaBreeze:(int)m<=19?Meso.Stratus:Meso.Confluence;
                if(zone.Giant()){
                    float chance=zone==Climate.Uranus?.08f:zone==Climate.Neptune?.45f:zone==Climate.Saturn?.18f:.36f;
                    m=Cell(Seed+513,host.Id,tick)<chance?Meso.Cluster:m<=Meso.Bow?Meso.Confluence:Meso.LowJet;
                }
                if((zone==Climate.Temperate||zone==Climate.Arid)&&Scale.Supports(host.Broad,Meso.DustDevil)&&!Sea(x)
                    &&Cell(Seed+724,host.Id,tick)<.38f)m=Meso.DustDevil;
                if(!Scale.Supports(host.Broad,m))m=(zone==Climate.Temperate||zone.Giant())&&Scale.Supports(host.Broad,Meso.Cell)?Meso.Cluster:Meso.LowJet;
                if(m==Meso.Tornado){
                    float moisture=Field(Seed+17,x/Length,38,time/period*.55);
                    float steering=Field(Seed+48,x/Length,21,time/period*.29)*22-11;
                    if(host.Grade<3||moisture<.34f||Math.Abs(host.Velocity-steering)<3)m=Meso.Cell;
                }
                var child=Create(++id,x,0,m,1+(int)(6*Cell(Seed+312,host.Id,tick)));
                child.Parent=host.Id;child.Velocity=m==Meso.Burst?BurstMotion(host.Velocity,child.Steering):.57f*host.Velocity+.43f*child.Steering;
                if(m==Meso.Burst)child.X=Wrap(child.X+BurstOffset(child));
                if(m==Meso.DustDevil&&Dynamics.DevilHeat(child,zone,Seed,time,period,Radius)<.35f)continue;
                live.Add(child);
            }
            int count=live.Count;
            if(previousItems==null||previousItems.Length<count)previousItems=new Body[Math.Max(count*2,128)];
            var a=previousItems;live.CopyTo(a);
            // Each body reads the previous state. Contact locks in an irreversible
            // transfer to a stronger compatible neighbour, including across the seam.
            for(int i=0;i<count;i++){
                Body b=a[i];
                float local=(float)(b.X/Length);
                float wet=Field(Seed+17,local,38,time/period*.55);
                float drive=Field(Seed+48,local,21,time/period*.29)*2-1;
                float vel=b.Steering*.6f+drive*11,feed=0,suppress=0,strongest=0;
                int winner=-1,host=-1;
                float pull=0,hostWeight=0;
                for(int j=0;j<count;j++){
                    if(i==j)continue;
                    ref readonly var q=ref a[j];
                    double d=Wrap(q.X-b.X);
                    float span=b.Radius+q.Radius;
                    if(Math.Abs(d)>span)continue;
                    float closeness=1-(float)Math.Abs(d)/span;
                    float force=closeness*q.Weight(0)*Scale.Power(q.Grade);
                    if(!b.Big&&q.Big&&Scale.Supports(q.Broad,b.Local)){
                        float support=q.Weight(0)*(1-Ramp(.53f,1,(float)Math.Abs(d)/q.Radius));
                        if(q.Id==b.Parent)support*=1.18f;
                        if(support>hostWeight){hostWeight=support;host=j;}
                        feed+=force*.18f;continue;
                    }
                    if(b.Big!=q.Big){
                        if(Scale.Supports(b.Broad,q.Local))feed+=force*.055f;
                        continue;
                    }
                    if(q.AbsorbedBy==b.Id){
                        feed+=force*1.5f;b.Merge=Math.Max(b.Merge,q.Fade);
                        vel+=(q.Velocity-b.Velocity)*.25f*force;
                        continue;
                    }
                    if(Family(b)!=Family(q)||b.Swirl!=q.Swirl){
                        suppress+=force*.22f;
                        vel-=Math.Sign(d)*force*2;continue;
                    }
                    feed+=force*.33f;
                    pull+=Math.Sign(d)*force*6;
                    float rank=q.Energy*Scale.Power(q.Grade),own=b.Energy*Scale.Power(b.Grade);
                    if(Math.Abs(d)<Math.Min(b.Radius,q.Radius)*(b.Local==Meso.Tornado||q.Local==Meso.Tornado?.14f:.36f) && q.AbsorbedBy==0 &&
                       q.Weight(0)>.22f && b.Weight(0)>.12f && (rank>own||rank==own&&q.Id<b.Id)&&rank>strongest){
                        winner=j;strongest=rank;
                    }
                }
                if(zone!=Climate.Temperate&&zone!=Climate.Frozen)
                    vel=.24f*vel-.78f*Atmospheres.Jet(zone,b.X/Radius,time,Atmospheres.Deck(zone));
                if(host>=0){
                    b.Parent=a[host].Id;
                    vel=.68f*a[host].Velocity+.32f*vel;
                    if(b.Local==Meso.Burst){
                        vel=BurstMotion(a[host].Velocity,b.Steering)+drive*2;
                        pull*=.22f;
                    }
                }
                // Do not steal a partner part way through the animation.
                if(winner>=0&&b.Swirl){
                    if(b.Pair!=null||a[winner].Pair!=null||live[winner].AbsorbedBy!=0||
                       b.Duration-b.Age<=(b.Big?100:40)||a[winner].Duration-a[winner].Age<=(b.Big?100:40))winner=-1;
                    if(winner>=0)for(int k=0;k<i;k++)
                        if(live[k].AbsorbedBy==b.Id||live[k].AbsorbedBy==a[winner].Id){winner=-1;break;}
                }
                if(winner>=0&&b.AbsorbedBy==0){
                    b.AbsorbedBy=a[winner].Id;
                    if(b.Big)big++;else small++;
                }
                float random=(Cell(Seed+901,b.Id,tick)-.5f)*(b.Big?1.6f:b.Local==Meso.Tornado?6.5f:3.8f);
                b.Acceleration=((vel+Math.Max(-9,Math.Min(9,pull))-b.Velocity)*(b.Big?.075f:.19f)+random)/Step;
                float target=.36f+.39f*wet+.22f*Scale.Power(b.Grade)+feed-suppress;
                if(!b.Big)target*=Clamp(hostWeight*2.4f);
                if(b.Broad==Large.Typhoon&&!Sea(b.X))target*=.44f;
                if(b.Group!=0)target=Math.Max(.77f,target);
                target+=.35f*b.Merge;
                b.Gain=(Math.Min(1.16f,Math.Max(.08f,target))-b.Energy)/(b.Big?195:68);
                live[i]=b;
            }
            return new Population(time,Radius,Seed,zone,oceans,period,live,id,big,small,dead,Births+id-serial);
        }
    }
}
