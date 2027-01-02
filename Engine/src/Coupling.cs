using System;
using static MultiWeatherEngine.Forecast;
namespace MultiWeatherEngine
{
    // Advance once per frame. Compress high warp without accumulating a backlog.
    internal struct WeatherClock
    {
        internal double Time,World;
        internal void Sync(double world){Time=World=world;}
        internal double At(double world)=>Time+Math.Min(.4,Math.Max(0,world-World));
        internal float Advance(double world,double real){
            double step=Math.Min(Math.Max(0,world-World),Math.Min(.4,8*Math.Max(0,real)));
            World=world;Time+=step;
            return (float)step;
        }
    }
    // Track positions are arc lengths in the planet frame, independent of camera and pilot.
    internal struct Scenario
    {
        internal double Origin, Start;
        internal int LargeLevel, LocalLevel, Shape;
        internal Population World;
        internal double Distance(double longitude,double radius)
        {
            double a=Origin-longitude;
            return (a-Math.Floor(a/(2*Math.PI)+.5)*2*Math.PI)*radius;
        }
    }

    internal enum FunnelType { Auto, Rope, Cone, Column, Wedge, Multiple, Land, Water }
    internal static class Scale
    {
        internal static readonly string[] Six={"自动","微弱","中等","较强","强","很强","极端"};
        internal static readonly string[] Tropical={"自动","热带低压","热带风暴","C1","C2","C3","C4","C5","Hypercane"};
        internal static readonly string[] EF={"自动","EF0","EF1","EF2","EF3","EF4","EF5"};
        internal static readonly string[] Shapes={"自动","绳状","锥状","柱状","楔形","多涡旋","陆龙卷","水龙卷"};
        // Representative one-minute maximum winds (knots) and three-second gusts (mph).
        static readonly float[] kt={0,26,48,73,89,104,124,150,390};
        static readonly float[] mph={0,75,98,123,150,183,221};
        internal static float MaxWind(int grade)=>kt[Math.Max(1,Math.Min(8,grade))]*.51444444f;
        internal static float Peak(int grade)=>mph[Math.Max(1,Math.Min(6,grade))]*.44704f;
        internal static int TC(float knots)=>knots>=137?7:knots>=113?6:knots>=96?5:knots>=83?4:knots>=64?3:knots>=34?2:1;
        internal static int Tornado(float mphValue)=>mphValue>200?6:mphValue>=166?5:mphValue>=136?4:mphValue>=111?3:mphValue>=86?2:1;
        internal static int Grade(float x)=>Math.Min(6,1+(int)(Clamp(x)*6));
        static readonly float[] WindMin={0,.3f,1.6f,3.4f,5.5f,8,10.8f,13.9f,17.2f,20.8f,24.5f,28.5f,32.7f,37,41.5f,46.2f,51,56.1f};
        internal static int WindGrade(float speed){
            int i=0;
            while(i<17 && Math.Abs(speed)>=WindMin[i+1])i++;
            return i;
        }
        static readonly float[] rainMin={0,.1f,10,25,50,100,250},snowMin={0,.1f,2.5f,5,10,20,30};
        static readonly string[] rainNames={"微量降雨","小雨","中雨","大雨","暴雨","大暴雨","特大暴雨"};
        static readonly string[] snowNames={"微量降雪","小雪","中雪","大雪","暴雪","大暴雪","特大暴雪"};
        internal static string Daily(float mm,bool snow){
            if(mm<=0)return snow?"无雪":"无雨";
            int i=0;
            var limits=snow?snowMin:rainMin;
            while(i<6 && mm>=limits[i+1])i++;
            return (snow?snowNames:rainNames)[i];
        }
        internal static string Dust(float meters,float wind)=>meters<50?"特强沙尘暴":meters<500?"强沙尘暴":
            meters<1000?"沙尘暴":Math.Abs(wind)>=5.5f?"扬沙":"浮尘";
        internal static float Power(int grade)=>.17f+.158f*(grade-1);
        internal static bool Convective(Meso m)=>m>=Meso.Cell && m<=Meso.Tornado || m==Meso.Hail || m==Meso.Haboob;
        internal static bool Cold(Meso m)=>m==Meso.Lake||m==Meso.Snowband||m==Meso.Blizzard||m==Meso.Freezing;
        internal static Meso Parent(Meso m,FunnelType form)
        {
            switch(m){
                case Meso.Tornado:return form==FunnelType.Land||form==FunnelType.Water?Meso.Confluence:Meso.Supercell;
                case Meso.Hail:return Meso.Supercell;
                case Meso.Bow:case Meso.Haboob:return Meso.Line;
                case Meso.Burst:case Meso.Outflow:return Meso.Cluster;
                case Meso.Blizzard:return Meso.Snowband;
                default:return Meso.Auto;
            }
        }
        internal static readonly Large[] GiantHosts={Large.Low,Large.High,Large.Trough,Large.Jet,Large.Cyclone,Large.Wave,Large.Convergence};
        internal static bool GiantOption(bool broad,int n)=>n==0 || (broad?Array.IndexOf(GiantHosts,(Large)n)>=0:
            n==(int)Meso.LowJet||n==(int)Meso.Cluster||n==(int)Meso.Cell||n==(int)Meso.Confluence||n==(int)Meso.Complex);
        internal static bool Supports(Large l,Meso m)
        {
            if(m==Meso.DustDevil)return l==Large.Heat||l==Large.High||l==Large.Ridge;
            if(m==Meso.Auto)return true;
            if(m==Meso.Spiral||l==Large.Typhoon)return l==Large.Typhoon&&m==Meso.Spiral;
            if(m==Meso.Freezing)return l==Large.Warm||l==Large.Occluded||l==Large.Stationary;
            if(Cold(m))return l==Large.Polar||l==Large.Cold||l==Large.Surge||l==Large.Cyclone||l==Large.Occluded;
            if(Convective(m)||m==Meso.Dryline)
                return l==Large.Low||l==Large.Cold||l==Large.Trough||l==Large.Cutoff||l==Large.Cyclone||
                    l==Large.Convergence||l==Large.Monsoon||l==Large.Stationary||l==Large.Jet;
            if(m==Meso.Stratus)return l!=Large.Heat && l!=Large.Jet && l!=Large.Surge;
            return true;
        }
        internal static Large Host(Large l,Meso m)
        {
            if(Supports(l,m) && l!=Large.Auto)return l;
            if(m==Meso.Auto)return l;
            if(m==Meso.DustDevil)return Large.High;
            if(m==Meso.Spiral)return Large.Typhoon;
            if(m==Meso.Freezing)return Large.Warm;
            if(Cold(m))return m==Meso.Blizzard?Large.Cyclone:Large.Surge;
            if(m==Meso.Stratus||m==Meso.SeaBreeze||m==Meso.Valley)return Large.High;
            if(m==Meso.Foehn||m==Meso.MountainWave||m==Meso.LowJet)return Large.Jet;
            return m==Meso.Haboob||m==Meso.Dryline?Large.Trough:Large.Cold;
        }
        internal static FunnelType Form(int selection,int grade,bool sea,float roll)
        {
            if(selection==6||selection==7)return sea?FunnelType.Water:FunnelType.Land;
            if(selection!=0)return (FunnelType)selection;
            if(grade<=2 && roll<.34f)return sea?FunnelType.Water:FunnelType.Land;
            if(roll>.8f && grade>=3)return FunnelType.Multiple;
            if(roll<.56f && grade>=4)return FunnelType.Wedge;
            return roll<.46f?FunnelType.Rope:roll<.78f?FunnelType.Cone:FunnelType.Column;
        }
    }
}
