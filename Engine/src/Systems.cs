using System;
using static MultiWeatherEngine.Forecast;

namespace MultiWeatherEngine
{
    // A vertical slice through a moving circulation on a circular planet.
    // The two bands have different wavelengths, speeds, lifetimes and vertical profiles.
    internal enum Large { Auto,High,Low,Ridge,Trough,Block,Cutoff,Cold,Warm,Stationary,Occluded,
        Cyclone,Typhoon,Subtropical,Monsoon,Convergence,Jet,Polar,Surge,River,Heat,Wave }
    internal enum Meso { Auto,Cell,Cluster,Supercell,Line,Bow,Complex,Spiral,Outflow,Burst,Tornado,
        SeaBreeze,Valley,Foehn,MountainWave,LowJet,Dryline,Lake,Snowband,Haboob,Stratus,Freezing,Hail,Blizzard,Confluence,DustDevil }
    internal struct Site
    {
        public float Coast,Slope,Relief,Water;
        public double Radius;
        public ulong Oceans;
        public bool Sea, Surveyed;
    }
    internal struct Pattern
    {
        public Large Large;
        public Meso Meso,Parent;
        public int Grade,Level;
        public FunnelType Form;
        public int BroadCount,LocalCount;
        public float Foot,Merge,TrackSpeed;
        internal float CloudPeak=>Large==Large.Typhoon?CycloneMax:CycloneMax*Forecast.Clamp(TCWeight);
        public float CycloneMax,StormRadius,CoreDistance,SpinRadius,PeakGust,Spin,Wall,Bands,TCWind,TCWeight;
        public double Center;
        public float Pressure,Temperature,Moisture,Cloud,Flow,Lift,Shear,Storm,Fog,Snow,Dust,
            Vortex,Hail,Ice,Eye,largeWeight,mesoWeight,cellOffset;
        public bool Severe => Storm>.58f || Vortex>.2f || Hail>.35f || Ice>.25f || Dust>.75f;
        public static readonly string[] LargeNames={"自动","高压","低压","高压脊","低压槽","阻塞高压","切断低压","冷锋","暖锋","准静止锋","锢囚锋",
            "温带气旋","台风","副热带高压","季风","热带辐合带","高空急流","极涡","寒潮","大气河","热穹顶","行星波"};
        public static readonly string[] MesoNames={"自动","单体雷暴","多单体雷暴","超级单体","飑线","弓形回波","中尺度对流复合体",
            "螺旋雨带","阵风锋","下击暴流","龙卷风","海陆风","山谷风","焚风","山岳波","低空急流","干线","湖效应降雪","窄带强降雪","沙尘墙",
            "逆温雾层","冻雨","冰雹","暴风雪","辐合线","尘卷风"};
        public string LargeText => Large==Large.Auto?"平直气流":Large==Large.Typhoon?Grade==8?"Hypercane":(Grade>2?"台风 ":"")+Scale.Tropical[Grade]:LargeNames[(int)Large]+"·"+Scale.Six[Grade];
        public string MesoText => Meso==Meso.Auto?"局地平稳":Meso==Meso.Tornado?Scale.Shapes[(int)Form]+" "+Scale.EF[Level]:MesoNames[(int)Meso]+"·"+Scale.Six[Level];
        public string Chain => (Parent!=Meso.Auto ? MesoNames[(int)Parent]+" → ":"")+MesoText;
    }

    internal static class Dynamics
    {
        static float S(double x)=>(float)Math.Sin(x);
        static float G(float x)=>(float)Math.Exp(-x*x);
        static float Band(float x,float width)=>G(x/width);
        internal static float Eye(float r,int grade)=>Ramp(2,4,grade)*Band(r,.099f);
        internal static float Wall(float r)=>Band(r-.18f,.078f);
        static float Step(float x,float width)=>(float)Math.Tanh(x/width);
        static float Sq(float x)=>x*x;
        internal static Pattern Read(Climate zone,int seed,double lon,double t,float z,float agl,
            Site site,Large synoptic,Meso local,float cold,float humidity,Scenario choice,double seconds,float aboveGround=-1)
        {
            Pattern p=default;
            float day=S(t*.79-lon*2*Math.PI+.65),jet=Band(z-.29f,.124f),low=1-Ramp(.016f,.14f,agl);
            double R=site.Radius>0?site.Radius:315000, tau=Math.PI*2;
            var world=choice.World;
            if(world==null){
                if(synoptic==0&&local==0)return p;
                world=Population.Start(choice.Start,R,seed,zone,site.Oceans,210,false).Add(choice.Start,choice,synoptic,local,1);
            }
            world=world.Until(seconds);
            float dt=(float)(seconds-world.Time);
            double a=lon*tau;
            var nearby=world.Nearby(a);
            float broadSum=0;
            int spiral=0;
            foreach(var b in nearby){
                if(!b.Big)continue;
                float d=world.Offset(b,seconds,a),x=d/b.Radius;
                if(Math.Abs(x)>=1)continue;
                float w=b.Weight(dt)*(1-Ramp(.64f,1,Math.Abs(x)));
                if(w<.0001f)continue;
                broadSum+=w;p.BroadCount++;p.Merge=Math.Max(p.Merge,b.Merge);
                if(w>p.largeWeight)spiral=b.Shape;
                Broad(ref p,b.Broad,x,w,b.Grade,jet,low,b.Group!=0&&b.Broad==Large.Monsoon?Math.PI/.98+.81*S(b.Age*.003):t,a+d/R,b.Radius);
            }
            if(broadSum>1){
                float mix=1/(1+.55f*(broadSum-1));
                p.Pressure*=mix;p.Moisture*=mix;p.Cloud*=mix;p.Temperature*=mix;
                p.Flow*=mix;p.Lift*=mix;p.Shear*=mix;p.Storm*=mix;
            }
            if(p.TCWeight>1){
                p.Wall/=p.TCWeight;p.Eye/=p.TCWeight;p.Bands/=p.TCWeight;p.TCWind/=p.TCWeight;p.TCWeight=1;
            }
            if(p.Large==Large.Typhoon){
                p.CycloneMax*=Clamp(p.TCWeight);
                p.Grade=p.Grade==8&&p.CycloneMax>100?8:Scale.TC(p.CycloneMax/.51444444f);
                p.Meso=p.Eye>.58f||p.Bands+p.Wall<.13f?Meso.Auto:Meso.Spiral;
                p.Level=spiral>0?spiral:Math.Min(6,p.Grade);
                p.mesoWeight=p.Bands;
                float boost=Scale.Power(p.Level);
                p.Storm=Clamp(p.Storm*(.68f+.54f*boost));
                p.Moisture+=p.Bands*(boost-.5f)*.37f;p.Lift+=p.Bands*boost;
                p.TCWind*=1+(boost-.5f)*.21f*p.Bands*(1-Clamp(p.Wall));
            }
            float supply=Clamp(humidity+.35f*p.Moisture+.29f*p.Storm);
            float best=0,near=0,midSum=0;
            Pattern chosen=default;
            foreach(var b in nearby){
                if(b.Big)continue;
                float d=world.Offset(b,seconds,a);
                if(Math.Abs(d)>=b.Radius)continue;
                float x=d/b.Radius;
                float w=Support(world,b,seconds,a)*b.Weight(dt)*(1-Ramp(.58f,1,Math.Abs(x)));
                if(w<.001f)continue;
                Meso m=b.Local;
                if(m==Meso.DustDevil){
                    if(site.Sea)continue;
                    w*=DevilHeat(b,zone,seed,world.Time+dt,world.period,world.Radius);
                    w*=1-Ramp(.35f,1,(aboveGround<0?agl*30000:aboveGround)/DevilHeight(b));
                }
                if(b.Group==0){
                    if(m==Meso.SeaBreeze&&Math.Abs(site.Coast)<.1f)m=Meso.Confluence;
                    if((m==Meso.Foehn||m==Meso.MountainWave||m==Meso.Valley)&&site.Relief<.12f)m=Meso.LowJet;
                    if(m==Meso.Lake&&site.Water<.2f)m=Meso.Snowband;
                    if(Scale.Cold(m)&&cold<.67f&&zone!=Climate.Frozen)m=Meso.LowJet;
                    if(m==Meso.Haboob&&zone!=Climate.Arid&&humidity>.22f)m=Meso.Outflow;
                    if(Scale.Convective(m)&&m!=Meso.Haboob){
                        if(m!=Meso.Tornado)w*=Ramp(.25f,.72f,supply)*(1-Ramp(.67f,.89f,cold));
                        
                    }
                }
                if(w<.001f)continue;
                if(m==Meso.DustDevil&&Math.Abs(d)>6*(7+4*b.Grade))continue;
                Pattern q=Local(b,m,seed,x,w,low,day,site,t);
                p.LocalCount++;midSum+=w;
                p.Flow+=q.Flow;p.Lift+=q.Lift;p.Pressure+=q.Pressure;p.Temperature+=q.Temperature;
                p.Moisture+=q.Moisture;p.Shear+=q.Shear;p.Storm+=q.Storm;p.Hail+=q.Hail;
                p.Ice+=q.Ice;p.Snow+=q.Snow;p.Dust+=q.Dust;p.Fog+=q.Fog;
                p.Merge=Math.Max(p.Merge,b.Merge);
                float rank=w*(1-.68f*Math.Abs(x));
                if(q.Vortex>.025f)rank=2+q.Vortex/(1+Math.Abs(d)*.002f);
                if(rank>best){best=rank;chosen=q;}
                float priority=q.Vortex/(1+Math.Abs(d)*.002f);
                if(priority>near){
                    near=priority;p.CoreDistance=d;p.SpinRadius=q.SpinRadius;p.TrackSpeed=b.Track(dt);
                    p.PeakGust=q.PeakGust;p.Form=q.Form;p.Vortex=q.Vortex;
                }
                p.Spin+=q.Spin;
            }
            if(best>.025f){
                p.Meso=chosen.Meso;p.Parent=chosen.Parent;p.Level=chosen.Level;
                p.mesoWeight=chosen.mesoWeight;p.cellOffset=chosen.cellOffset;
            }
            if(midSum>1.5f){
                float mix=1/(1+.27f*(midSum-1.5f));
                p.Flow*=mix;p.Lift*=mix;p.Shear*=mix;
            }
            return p;
        }
        internal static float Support(Population world,Body b,double seconds,double a){
            foreach(var host in world.Nearby(a)){
                if(host.Id!=b.Parent)continue;
                float r=Math.Abs(world.Offset(host,seconds,a))/host.Radius;
                return Clamp(host.Weight((float)(seconds-world.Time))*1.65f)*(1-Ramp(.64f,1,r));
            }
            return 0;
        }
        internal static Pattern Local(Body b,Meso m,int seed,float xLocal,float wLocal,float low,float day,Site site,double t){
            Pattern p=default;
            int grade=m==Meso.Tornado?Math.Max(2,b.Grade):b.Grade;
            bool forced=b.Group!=0;
            FunnelType form=m==Meso.Tornado?Scale.Form(b.Shape,grade,site.Surveyed?site.Sea:site.Water>.5f,Cell(seed+7,b.Id,1)):FunnelType.Auto;
            if(form==FunnelType.Water||form==FunnelType.Land)grade=Math.Min(grade,3);
            Meso parent=Scale.Parent(m,form);
            float power=Scale.Power(grade),half=b.Radius,speed=b.Velocity;
            p.Level=grade;
            if(parent!=Meso.Auto)
            {
                // Parent updraft and precipitation extend well beyond the child footprint.
                float parentX=m==Meso.Burst?xLocal-Population.BurstOffset(b)/half:xLocal;
                MidScale(ref p,parent,parentX*.75f,wLocal*(.53f+.47f*power),low,day,site,t,forced);
                if(parent==Meso.Supercell)p.Shear+=.72f*wLocal;
                if(parent==Meso.Confluence)MidScale(ref p,Meso.Cell,xLocal,wLocal*.67f,low,day,site,t,forced);
            }
            if(m==Meso.DustDevil){
                float q=xLocal*half/(7+4*grade),r=Math.Abs(q);
                float weight=Clamp(wLocal)*low*(1-Ramp(2,6,r));
                p.Flow+=(r<1?q:1/q)*weight*(4+22*power);
                p.Lift+=weight*(.24f+1.24f*power)*Band(r,1.45f);
                p.Dust+=weight*(.28f+.71f*power)*Band(r,2.2f);
                p.Meso=m;p.mesoWeight=weight;p.cellOffset=xLocal;
            }else if(m==Meso.Tornado){
                float d=xLocal*half;
                float size=form==FunnelType.Rope?23:form==FunnelType.Wedge?170:form==FunnelType.Multiple?121:
                    form==FunnelType.Column?66:form==FunnelType.Cone?52:29;
                size*=.68f+.58f*power;
                float q=d/size, r=Math.Abs(q), fall=1-Ramp(3,8,r);
                float core=1-Ramp(1,3.3f,r);
                float spin=(r<1?q:1/q)*fall;
                if(form==FunnelType.Multiple)spin=spin*(1-.23f*core*(1-Math.Abs(spin)))+.23f*core*(1-Math.Abs(spin))*S(q*6+t*55);
                p.TrackSpeed=speed;p.CoreDistance=d;p.SpinRadius=size;p.Form=form;
                p.PeakGust=Scale.Peak(grade);
                p.Spin=spin*p.PeakGust*Clamp(wLocal)*low;
                p.Vortex=Clamp(wLocal)*low*(1-Ramp(.52f,.93f,Math.Abs(xLocal)));
                p.Lift+=core*wLocal*low*(.75f+2.64f*power);
                p.Pressure-=core*wLocal*(6+43*power);
                if(p.Vortex>.04f){p.Meso=m;p.Parent=parent;p.cellOffset=xLocal;p.mesoWeight=core*wLocal;}
            }else{
                float w=wLocal*power;
                float childX=m==Meso.Burst?xLocal*half/(BurstRadius(half)*4):xLocal;
                MidScale(ref p,m,childX,w,low,day,site,t,forced);
                if(wLocal>.03f&&(parent==0||Math.Abs(childX)<.57f)){
                    p.Meso=m;p.Parent=parent;p.cellOffset=xLocal;
                }
            }
            return p;
        }
        static void Broad(ref Pattern p,Large k,float x,float w,int grade,float jet,float low,double t,double center,double radius)
        {
            if(w>p.largeWeight&&w>.07f){
                p.largeWeight=w;p.Large=k;p.Grade=grade;p.Center=center;p.StormRadius=(float)radius;
            }
            LargeScale(ref p,k,x,w*(k==Large.Typhoon?1:Scale.Power(grade)),jet,low,t,grade);
        }
        static void LargeScale(ref Pattern p,Large k,float x,float w,float jet,float low,double t,int grade)
        {
            float a=Math.Abs(x), inner=G(1.67f*x),front=Band(x,.21f),s=Step(x,.16f);
            float pressure=0,wet=0,flow=0,lift=0,temp=0,storm=0,shear=0,cloud=0;
            switch(k)
            {
                case Large.High: pressure=17*inner;wet=-.39f*inner;flow=-11*x;lift=-.55f*inner;break;
                case Large.Low: pressure=-16*inner;wet=.29f*inner;flow=13*x;lift=.68f*inner;break;
                case Large.Ridge: pressure=10*(1-a);wet=-.26f;temp=4;flow=5+jet*12;break;
                case Large.Trough: pressure=-11*(1-a);wet=.3f*Band(x-.22f,.32f);flow=13*s;lift=.76f*front;shear=.46f;break;
                case Large.Block: pressure=24*inner-6;wet=-.49f*inner+.09f;flow=-19*x*jet;temp=7*inner;break;
                case Large.Cutoff: pressure=-18*inner;temp=-9*inner;wet=.39f*inner;flow=10*s;storm=.58f*front;break;
                case Large.Cold: pressure=6*s-8*front;temp=-8*s;flow=12*s+7*front;wet=.52f*front-.16f*s;lift=front;storm=.64f*front;shear=.92f*front;break;
                case Large.Warm: pressure=-5*inner;temp=6*s;cloud=.48f*inner;wet=.39f*Band(x+.19f,.48f);lift=.45f*inner;flow=6+4*s;break;
                case Large.Stationary: temp=7*Step(x-.13f*S(t),.18f);wet=.38f*inner;flow=3*s;cloud=.28f*inner;break;
                case Large.Occluded: pressure=-15*inner;temp=-5*inner;wet=.48f*inner;flow=13*s;cloud=.25f;shear=.64f;break;
                case Large.Cyclone: pressure=-28*inner;temp=-7*s;wet=.23f*inner+.38f*Band(a-.36f,.16f);flow=21*s*inner;shear=.88f;storm=.54f*Band(x-.32f,.12f);break;
                case Large.Typhoon:
                    
                    float eye=Eye(a,grade),wall=Wall(a);
                    float bands=Sq(.5f+.5f*S(a*29-t*2.2))*(1-eye)*(1-Ramp(.56f,1,a));
                    float peak=Scale.MaxWind(grade);
                    float profile=a<.18f?a/.18f:(float)Math.Pow(.18f/a,.63);
                    float tc=-Math.Sign(x)*peak*profile*(1-.13f*(1-bands)*Ramp(.18f,.5f,a));
                    pressure=-(7+(grade==8?.0105f:.014f)*peak*peak)*G(3.3f*x);
                    wet=.14f+.4f*wall+.24f*bands-1.25f*eye;
                    storm=Clamp((.17f+wall+.64f*bands-eye)*(.34f+.1f*grade));
                    lift=wall*(grade==8?5.2f:1.8f)-eye;temp=(grade==8?14:5)*eye;shear=(grade==8?1.65f:.75f)*(1-eye);
                    p.Eye+=eye*w;p.Wall+=wall*w;p.Bands+=bands*w;p.TCWind+=tc*w;
                    p.TCWeight+=w;p.CycloneMax=Math.Max(peak,p.CycloneMax);break;
                case Large.Subtropical: pressure=12*inner;wet=.22f-.61f*inner;flow=-10+6*x;temp=6*inner;break;
                case Large.Monsoon: float m=S(t*.49);flow=15*m;wet=.47f*m;lift=.54f*m;temp=4*m;break;
                case Large.Convergence: flow=12*s;wet=.41f*inner;lift=1.14f*inner;storm=.66f*inner;break;
                case Large.Jet: flow=8+53*jet;shear=1.28f;lift=-x*jet;cloud=.19f*jet;break;
                case Large.Polar: pressure=-21*inner;temp=-28*inner;flow=29*s*(.55f+jet);wet=.22f*inner;break;
                case Large.Surge: temp=-15*(1+s)*.5f;pressure=13*s;flow=18+7*front;wet=.39f*front-.15f*s;break;
                case Large.River: flow=16+12*jet;wet=.62f*Band(x,.36f);cloud=.26f;lift=.43f*inner;break;
                case Large.Heat: temp=14*inner;pressure=14*inner;wet=-.51f*inner;lift=-.7f*low;break;
                case Large.Wave: pressure=12*S(x*3.14);flow=9+jet*29*S(x*3.14+1.57);wet=-pressure*.02f;temp=pressure*.6f;break;
            }
            p.Pressure+=pressure*w;p.Moisture+=wet*w;p.Temperature+=temp*w;p.Flow+=flow*w;
            p.Cloud+=cloud*w;p.Shear+=shear*w;p.Storm+=storm*w;p.Lift+=lift*w;
        }

        internal static float DevilHeight(Body b)=>80+64*b.Grade;
        internal static float DevilHeat(Body b,Climate zone,int seed,double time,float period,double radius){
            if(b.Group!=0)return 1;
            double a=b.X/radius;
            float sun=zone==Climate.Arid?S(a-time*.0007):S(time/period*.79-a+.65);
            float wet=Field(seed+17,a/(2*Math.PI),38,time/period*.55);
            return Ramp(-.1f,.45f,sun)*(1-Ramp(.48f,.73f,wet));
        }
        internal static float BurstRadius(float size)=>Math.Max(310,Math.Min(650,size*.045f));
        static void MidScale(ref Pattern p,Meso k,float x,float w,float low,float day,Site site,double t,bool forced)
        {
            float core=Band(x,.32f),line=Band(x,.14f),side=Step(x,.11f),pulse=S(t*5+x*22);
            float wet=0,up=0,wind=0,storm=0,temp=0,fog=0,ice=0,hail=0,dust=0,snow=0;
            float shape=forced?1:Clamp(site.Relief*2);
            switch(k)
            {
                case Meso.Cell: storm=core;up=1.2f*core;wet=.43f*core;break;
                case Meso.Cluster: storm=(.61f+.39f*pulse)*G(x);wet=.39f*storm;up=1.3f*storm;break;
                case Meso.Supercell: storm=G(x*2);up=1.8f*core-.9f*Band(x+.38f,.22f);wind=18*side*core;wet=.54f*storm;break;
                case Meso.Line: storm=Band(x,.27f);wind=21*line+6*side;up=1.5f*line;wet=.56f*storm;temp=-6*side;break;
                case Meso.Bow: storm=Band(x-.09f*pulse,.26f);wind=30*core;up=-1.22f*core;wet=.55f*storm;break;
                case Meso.Complex: storm=.82f*G(1.55f*x);wet=.49f*G(x);up=.74f*storm;wind=9*side;break;
                case Meso.Outflow: wind=21*core*side;temp=-6*core;up=.72f*line;wet=-.12f*core;break;
                case Meso.Burst: wind=36*Step(x,.22f)*Band(x,.73f);up=-3.45f*core;storm=.76f*core;wet=.36f*core;break;
                case Meso.SeaBreeze: wind=9*day*(forced?1:site.Coast);temp=-4*day;wet=.19f*day;up=.38f*core;break;
                case Meso.Valley: wind=8*day*(forced?1:site.Slope);up=day*.71f*shape;fog=Clamp(-day)*shape;break;
                case Meso.Foehn: wind=17*shape;temp=10*shape;wet=-.43f*shape;up=-.76f*shape;break;
                case Meso.MountainWave: wind=12*shape;up=1.48f*pulse*shape;wet=.22f*up;break;
                case Meso.LowJet: wind=30*(1-low*.65f);p.Shear+=.94f*w;break;
                case Meso.Dryline: wet=.41f*side;temp=-5*side;up=1.23f*line;storm=.85f*line;wind=11*side;break;
                case Meso.Lake: snow=.94f*Band(x-.12f,.33f);wind=10;temp=-7;break;
                case Meso.Snowband: snow=Band(x,.25f);temp=-12;wind=9*side;break;
                case Meso.Haboob: dust=Clamp(.68f+line*.36f+.32f*side);wind=22*dust;up=-.88f*core;break;
                case Meso.Stratus: fog=.96f*G(x);temp=-3;wet=.08f;up=-.18f*low;wind=-.34f*p.Flow;break;
                case Meso.Freezing: ice=.95f*G(1.65f*x);wet=ice*.52f;temp=-8;up=.25f*core;break;
                case Meso.Hail: hail=G(2.8f*x);storm=hail;up=1.64f*core;wet=core*.63f;break;
                case Meso.Blizzard: snow=.9f*G(x);wind=24;temp=-16;fog=.44f;break;
                case Meso.Confluence: wind=-14*side;wet=.34f*core;up=.94f*core;break;
            }
            w*=1-Clamp(p.Eye);
            float intensity=w*Math.Max(.32f,Math.Max(core,Math.Max(storm,Math.Max(snow,dust))));
            if(intensity>p.mesoWeight && intensity>.13f)
            {
                p.mesoWeight=intensity;p.Meso=k;p.cellOffset=x;
            }
            p.Flow+=wind*w*(k==Meso.LowJet?1:low);p.Lift+=up*w*(k==Meso.MountainWave?1:low);
            p.Pressure-=up*w*2;p.Temperature+=temp*w*low;p.Moisture+=wet*w;
            p.Storm+=storm*w;p.Hail+=hail*w;p.Ice+=ice*w;p.Dust+=dust*w;p.Snow+=snow*w;p.Fog+=fog*w;
        }
    }
}


