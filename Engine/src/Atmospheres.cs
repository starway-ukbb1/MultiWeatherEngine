using System;
using static MultiWeatherEngine.Forecast;

namespace MultiWeatherEngine
{
    // SFS has one closed flight path, not a latitude/longitude grid. Project
    // alternating wind regimes onto its angle and make every harmonic periodic.
    internal static class Atmospheres
    {
        internal static bool Giant(this Climate c)=>c>=Climate.Giant&&c<=Climate.Neptune;
        internal static bool Bands(this Climate c)=>c.Giant()||c==Climate.Hot;
        static float Sin(double x)=>(float)Math.Sin(x);
        internal static float Jet(Climate c,double a,double seconds,float z){
            double t=seconds*.00021;
            float profile=1-.36f*Ramp(.17f,.76f,z);
            switch(c){
                case Climate.Giant:
                    return profile*(87*Sin(a*12+.38*Sin(a*4+t))+32*Sin(a*21-t)+13*Sin(a*3+t));
                case Climate.Saturn:
                    float lane=Sin(3*a+.3*Sin(6*a-t));
                    return profile*(27+349*lane*lane*lane*lane+92*Sin(6*a+t)+22*Sin(a*19+t*2));
                case Climate.Uranus:
                    return profile*(-34-149*Sin(2*a-1.57)+29*Sin(a*5+t)+16*Sin(8*a-t));
                case Climate.Neptune:
                    return profile*(-120+264*Sin(4*a+.26*Sin(3*a+t))+88*Sin(a*9-t));
                case Climate.Hot:return -(1.2f+94*Ramp(.03f,.6f,z))*(1+.12f*Sin(a*2+t));
                case Climate.Titan:return (1.1f+50*Ramp(.05f,.57f,z))*(.67f+.33f*Sin(a*3-t));
                case Climate.Arid:return 7*Sin(2*a+t)+11*Sin(a*4-5*t)*Ramp(0,.16f,z);
                default:return 0;
            }
        }
        internal static float Deck(Climate c){
            switch(c){
                case Climate.Hot:return .54f;
                case Climate.Arid:return .24f;
                case Climate.Titan:return .16f;
                case Climate.Saturn:return .085f;
                case Climate.Neptune:return .112f;
                case Climate.Uranus:return .092f;
                default:return .06f;
            }
        }
        internal static float Density(Climate c){
            // Reference densities relative to Earth. SFS supplies the height curve.
            switch(c){
                case Climate.Arid:return .016f;
                case Climate.Hot:return 52;
                case Climate.Titan:return 4.3f;
                case Climate.Giant:return .13f;
                case Climate.Saturn:return .155f;
                case Climate.Uranus:return .30f;
                case Climate.Neptune:return .34f;
                default:return 1;
            }
        }
        internal static string Name(Climate c,Mode m){
            if(c==Climate.Arid)return m==Mode.Dust?"尘暴":m==Mode.Clear?"晴朗":"冰晶云";
            if(c==Climate.Hot)return m==Mode.Storm?"云顶波":"酸云霾";
            if(c==Climate.Titan)return m==Mode.Rain||m==Mode.Storm?"甲烷雨":"有机霾";
            if(c==Climate.Saturn)return m==Mode.Storm?"白斑风暴":"金色云带";
            if(c==Climate.Uranus)return m==Mode.Storm?"亮云爆发":"甲烷薄云";
            if(c==Climate.Neptune)return m==Mode.Storm?"暗涡风暴":"冰晶云带";
            return m==Mode.Storm?"涡旋风暴":"氨云带";
        }
        internal static bool Allow(Climate c,int i)=>c==Climate.Temperate||i==0||i==2||i==3||
            i==1&&c==Climate.Arid||i==4&&c==Climate.Titan||i==5&&c!=Climate.Arid||
            i==7&&(c==Climate.Hot||c==Climate.Titan)||i==8&&c==Climate.Arid;
        internal static bool Option(Climate c,bool big,int n){
            if(c==Climate.Temperate||n==0)return true;
            if(c.Giant())return Scale.GiantOption(big,n);
            if(big)return n==1||n==2||n==4||n==16||n==21||n==15&&c==Climate.Titan;
            if(c==Climate.Hot)return n==14||n==15||n==20;
            if(c==Climate.Arid)return n==25||n==19||n==12||n==14||n==15;
            return n==1||n==2||n==11||n==15||n==20||n==24;
        }
        // Use the same pressure systems for cloud signatures, local gusts and drag.
        internal static Weather Sample(Climate c,Pattern p,double a,double time,float z,float agl,float airHeight,
            float humidity,float pressure,float cold,Site site,Mode mode,int level,float overrideWeight){
            float waves=Sin(11*a+time*.0016+.46*Sin(a*5-time*.003));
            float shear=Sin(23*a-time*.002);
            float activity=Clamp(.48f*p.Storm+.17f*Math.Max(0,p.Lift)+.35f*Ramp(.5f,.96f,humidity)+.012f*Math.Abs(p.Pressure));
            float structure=Clamp(.54f*humidity+.16f*(1+waves)+.22f*activity+.21f*p.Cloud);
            float strength=Scale.Power(level==0?4:level);
            float preset=mode==0?0:overrideWeight;
            if(mode==Mode.Storm||mode==Mode.Rain||mode==Mode.Dust)activity+=preset*(strength-activity);
            if(mode==Mode.Clear||mode==Mode.Fair||mode==Mode.Overcast){
                structure+=preset*((mode==Mode.Clear?0:mode==Mode.Fair?.36f:.98f)-structure);
                activity*=1-preset;
            }
            float gust=Sin(time*.66+37*a)*.58f+Sin(time*1.42+a*68)*.42f;
            float zonal=Jet(c,a,time,z),local=p.Flow+11*(pressure*2-1);
            float cover,storm=0,dust=0,rain=0,haze=0,flow,lift,temp,reference,top;
            float baseZ=Deck(c);
            switch(c){
                case Climate.Arid:
                    float daylight=.5f+.5f*Sin(a-time*.0007);
                    dust=Clamp(.71f*p.Dust+Ramp(.52f,.94f,humidity)*(.48f+.49f*daylight)+.11f*activity);
                    if(mode==Mode.Dust)dust+=(strength-dust)*preset;
                    if(mode==Mode.Clear)dust*=1-preset;
                    cover=Clamp(.34f*structure*(.48f+cold))*(1-.62f*dust);
                    flow=zonal+local*.74f+(6+26*dust)*waves+site.Slope*daylight*7;
                    lift=daylight*dust*(3.4f+3*shear)+2*p.Lift;
                    temp=-81+43*daylight-24*z;reference=6.1f;top=.41f;break;
                case Climate.Hot:
                    cover=.74f+.26f*structure;haze=.33f+.29f*structure;
                    float wave=Sin(17*a+time*.004)*(.18f+.82f*site.Relief);
                    flow=zonal+(local*.42f+wave*12)*(.05f+.95f*Ramp(.01f,.5f,z));
                    lift=(wave*5+p.Lift)*Ramp(.05f,.39f,z);
                    storm=activity*.38f;temp=464-490*Ramp(0,.82f,z);reference=92000;top=.76f;break;
                case Climate.Titan:
                    haze=.55f+.19f*structure;
                    float methane=Clamp(.38f*humidity+.17f*site.Water+.45f*activity+.17f*Clamp(p.Lift));
                    rain=Ramp(.59f,.91f,methane);
                    if(mode==Mode.Rain||mode==Mode.Storm)rain+=preset*(strength-rain);
                    cover=Clamp(.17f+.47f*structure+.58f*rain);
                    storm=rain*.54f;flow=zonal+local*(.075f+.42f*Ramp(.02f,.25f,z))+6*rain*waves;
                    lift=.55f*p.Lift+rain*3;temp=-179-15*Ramp(0,.44f,z);reference=1460;top=.32f;break;
                case Climate.Saturn:
                    storm=Ramp(.45f,.95f,activity);
                    cover=.47f+.27f*structure+.24f*storm;haze=.15f;
                    flow=zonal+local*1.3f+37*storm*shear;lift=5*p.Lift+23*storm;
                    temp=-139-35*z;reference=1000;top=.155f+.095f*storm;break;
                case Climate.Uranus:
                    storm=Ramp(.62f,.94f,activity)*(.65f+.35f*Sin(2*a+time*.00004));
                    cover=.135f+.19f*structure+.55f*storm;haze=.24f+.08f*waves;
                    flow=zonal+.79f*local+17*storm*waves;lift=1.2f*p.Lift+8*storm;
                    temp=-197-21*z;reference=1000;top=.14f+.04f*storm;break;
                case Climate.Neptune:
                    float vortex=Clamp(activity+.013f*Math.Abs(p.Pressure));
                    storm=Ramp(.37f,.96f,vortex);
                    cover=.22f+.27f*structure+.34f*storm;
                    flow=zonal+1.6f*local+68*storm*shear;lift=3*p.Lift+17*storm*waves;
                    temp=-201-17*z;reference=1000;top=.195f+.068f*storm;break;
                default:
                    storm=Ramp(.28f,.92f,activity);
                    cover=.44f+.32f*structure+.22f*storm;haze=.08f;
                    flow=zonal+1.1f*local+29*storm*waves;lift=4*p.Lift+13*storm;
                    temp=-110-42*z;reference=1000;top=.16f+.065f*storm;break;
            }
            if(mode==Mode.Fog)haze+=(strength-haze)*preset;
            float air=1-Ramp(c==Climate.Hot?.72f:.45f,1,z);
            float inside=Ramp(baseZ*.76f,baseZ*1.12f,agl/airHeight)*(1-Ramp(top*.84f,top*1.08f,agl/airHeight))*cover;
            float scale=1-Ramp(top*.85f,top*1.17f,agl/airHeight);
            float jitter=gust*(.013f*Math.Abs(flow)+.28f+3*dust+storm*6);
            return new Weather{Zone=c,Preset=mode,Pattern=p,Cover=cover*air,Shade=Clamp(.43f*cover+.23f*haze+.44f*storm+.35f*dust)*air,
                Rain=rain*scale,Fog=haze*air,Dust=dust*(1-Ramp(.12f,.48f,z)),Storm=storm*scale,
                CloudBase=baseZ*airHeight,CloudTop=top*airHeight,Inside=inside,Temperature=temp,
                Sustained=flow*air,Wind=(flow+jitter)*air,Vertical=lift*air,Gust=gust*(.18f+activity)*air,
                Pressure=reference*(1+.0008f*p.Pressure)*(float)Math.Exp(-z*(c==Climate.Hot?7:4)),
                Intensity=Scale.Grade(Math.Max(activity,Math.Max(dust,Math.Max(rain,storm))))};
        }
    }
}
