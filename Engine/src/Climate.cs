using System;

namespace MultiWeatherEngine
{
    internal enum Mode { Auto, Clear, Fair, Overcast, Rain, Storm, Snow, Fog, Dust }
    internal enum Climate { Temperate, Arid, Hot, Frozen, Giant, Saturn, Uranus, Neptune, Titan }

    // One column describes both rendering paths. Amount is a sky fraction,
    // independent of cloud optical thickness and the observer's altitude.
    internal struct CloudProfile
    {
        internal float Amount,Layer,Tower,Line,Lens,Anvil;
        internal string Form=>Amount<.055f?"少云":Lens>.45f?"荚状云":Line>.42f?"带状对流":
            Tower>.38f?"积雨云":Layer>.45f?"层状云":"碎积云";
        internal static CloudProfile From(Weather w){
            var p=w.Pattern;
            var m=p.Meso;
            if(w.Zone!=Climate.Temperate)return new CloudProfile{Amount=w.Cover,Tower=Math.Max(w.Storm,w.Rain*.61f)};
            float layer=Forecast.Clamp(Math.Max(w.Snow,Math.Max(w.Fog,w.Ice)));
            bool front=p.Large==Large.Warm||p.Large==Large.Occluded||p.Large==Large.Stationary||p.Large==Large.River;
            if(front||m==Meso.Stratus||w.Preset==Mode.Overcast)layer=Math.Max(layer,w.Cover);
            layer=Math.Max(layer,w.Rain*(1-w.Storm));
            float tower=Forecast.Clamp(Math.Max(w.Storm,Math.Max(w.Hail,w.Funnel)))*(1-w.Snow);
            float active=Forecast.Ramp(.04f,.65f,w.Cover);
            tower*=active;
            float line=(m==Meso.Line||m==Meso.Bow||m==Meso.Outflow||p.Parent==Meso.Line||(m==Meso.Auto&&p.Large==Large.Cold))?
                tower:Forecast.Clamp(p.Wall+p.Bands)*tower;
            float lens=m==Meso.MountainWave?active*Forecast.Clamp(p.mesoWeight):0;
            return new CloudProfile{Amount=w.Cover,Tower=tower,Line=line,Lens=lens,
                Layer=Forecast.Clamp(layer)*(1-tower),Anvil=tower*Forecast.Clamp(.34f+.52f*p.Shear+.25f*Math.Max(0,p.Lift))};
        }
    }

    internal struct Weather
    {
        internal float Cover, Shade, Fog, Rain, Snow, Dust, Storm, Wind, Gust, Temperature;
        internal float Pressure, Vertical, Hail, Ice, Funnel, DebrisLoss;
        internal Climate Zone;
        internal Mode Preset;
        internal Pattern Pattern;
        internal float Sustained,CloudBase,CloudTop,Inside;
        internal int Intensity;
        // Sea aerosol is local optical extinction (1/m), separate from
        // precipitation, humidity, aerodynamic density and cloud cover.
        internal const float ContrastDepth=3.912023f; // -ln(0.02)
        internal float SprayBeta;
        internal static float Spray(float speed,float gust,float wall,float rain,float agl,Site site){
            float v=Math.Abs(speed);
            if(v<=24 || agl>=85 || (!site.Sea&&site.Water<=0))return 0;
            // Positive flow travels towards decreasing longitude. Coast is
            // positive if water lies on the increasing-longitude side.
            float onshore=Forecast.Ramp(-.55f,.55f,Math.Sign(speed)*site.Coast);
            float exposure=site.Sea?1:Forecast.Ramp(0,.4f,site.Water)*(.11f+.75f*onshore);
            float u=Forecast.Clamp(v/195);
            float foam=Forecast.Ramp(24,54,v)*u*u*u*u;
            float wet=Forecast.Clamp(wall)*Forecast.Clamp(rain);
            // Hypothetical loading in g/m3 at 1.5 m. Brief gusts can loft
            // additional fine droplets; never prescribe a visibility floor.
            float burst=Forecast.Ramp(.56f,.92f,Math.Sign(speed)*gust)*wet*foam;
            float mass=10*foam*exposure*(.16f+.84f*wet)*(1+3.2f*burst);
            float fine=.36f+.06f*wet+.18f*burst;
            float h=Math.Max(0,agl)-1.5f;
            float small=(float)Math.Exp(-h/13f),large=(float)Math.Exp(-h/4.5f);
            return .001f*mass*(75*fine*small+7.8f*(1-fine)*large)*(1-Forecast.Ramp(50,85,agl));
        }
        // Add inverse visual ranges in m^-1, not visibility distances.
        // Water rain: ~19 km at 0.25 mm/h, ~2 km at 25 mm/h in clear air.
        internal float Visibility {
            get {
                float rate=RainRate;
                float extinction=1f/32000;
                // Methane precipitation and persistent planetary haze are
                // separate game approximations, not terrestrial water fog.
                if(rate>0)extinction+=(Zone==Climate.Titan?.00005f:.000085f)*(float)Math.Pow(rate,.55);
                float blowing=Forecast.Ramp(6,24,Math.Abs(Wind));
                float haze=Zone==Climate.Temperate||Zone==Climate.Frozen?.032f:
                    Zone==Climate.Titan?.0016f:Zone==Climate.Hot?.0011f:.0025f;
                extinction+=haze*Fog*Fog*Fog+.026f*Dust*Dust*Dust;
                if(Funnel>0 && Pattern.SpinRadius>0){
                    float core=1-Forecast.Ramp(.65f,3.2f,Math.Abs(Pattern.CoreDistance)/Pattern.SpinRadius);
                    float spray=Pattern.Form==FunnelType.Water?.008f:.005f;
                    extinction+=spray*core*Funnel*(1-DebrisLoss)*Forecast.Clamp(Pattern.PeakGust/75);
                }
                extinction+=.0021f*SnowRate*(1+1.6f*blowing)+.006f*Inside*Inside;
                extinction+=.0011f*Hail*Hail+.00035f*Ice*Ice;
                return 1/(extinction+SprayBeta/ContrastDepth);
            }
        }
        internal float RainRate {
            get {
                float rate=Rain*(.37f+13.4f*Rain*Rain*Rain+28*Storm*Storm);
                // Model extrapolation for extreme convection, localized to wet
                // eyewalls and spiral bands. Never apply a storm-wide visibility cap.
                float strength=Forecast.Clamp((Pattern.CycloneMax-32)/168);
                return rate*(1+4.5f*strength*Forecast.Clamp(Pattern.Wall+.65f*Pattern.Bands));
            }
        }
        internal float SnowRate=>Snow*(.082f+1.68f*Snow*Snow*Snow);
        internal string Graded => Kind==Mode.Dust?Scale.Dust(Visibility,Wind):Label+"·"+Scale.Six[Intensity];
        internal string Label => Zone!=Climate.Temperate?Atmospheres.Name(Zone,Kind):Hail>.32f?"冰雹":Ice>.26f?"冻雨":KindNames[(int)Kind];
        static readonly string[] KindNames={"自动","晴朗","多云","阴天","降雨","雷暴","降雪","浓雾","沙尘"};
        internal string Hazard => Funnel>.15f && Math.Abs(Pattern.CoreDistance)<Pattern.SpinRadius*4?"龙卷警报":Hail>.32f?"冰雹预警":Ice>.26f?"结冰预警":
            Vertical < -7?"强下沉气流":Math.Abs(Wind)>19?"强风预警":Storm>.5f?"雷电预警":
            Visibility<1000?"低能见度":Math.Abs(Pattern.Shear)>.74f?"风切变":"";
        internal Mode Kind
        {
            get
            {
                if(Preset!=Mode.Auto&&((Preset==Mode.Fog&&Fog>.06f)||(Preset==Mode.Dust&&Dust>.05f)||(Preset==Mode.Storm&&Storm>.045f)))return Preset;
                if (Dust > .22f) return Mode.Dust;
                if (Snow > .15f) return Mode.Snow;
                if (Storm > .28f) return Mode.Storm;
                if (Rain > .12f) return Mode.Rain;
                if (Fog > .42f) return Mode.Fog;
                return Cover > .69f ? Mode.Overcast : Cover > .18f ? Mode.Fair : Mode.Clear;
            }
        }
        internal void Phase(){
            if(Zone!=Climate.Temperate)return;
            if(Snow>0&&Snow>=Rain&&Funnel<.01f){
                Rain=Hail=Ice=Storm=0;
                if(Scale.Convective(Pattern.Meso)){
                    Pattern.Meso=Meso.Snowband;Pattern.Parent=0;Pattern.Level=Scale.Grade(Snow);
                }
            }else Snow=0;
        }
        internal void Approach(Weather b, float t)
        {
            SprayBeta+=(b.SprayBeta-SprayBeta)*t;
            Cover+=(b.Cover-Cover)*t; Shade+=(b.Shade-Shade)*t; Fog+=(b.Fog-Fog)*t;
            Rain+=(b.Rain-Rain)*t; Snow+=(b.Snow-Snow)*t; Dust+=(b.Dust-Dust)*t;
            Storm+=(b.Storm-Storm)*t; Wind+=(b.Wind-Wind)*t; Gust+=(b.Gust-Gust)*t;
            Temperature+=(b.Temperature-Temperature)*t;
            Pressure+=(b.Pressure-Pressure)*t;Vertical+=(b.Vertical-Vertical)*t;
            Hail+=(b.Hail-Hail)*t;Ice+=(b.Ice-Ice)*t;Funnel+=(b.Funnel-Funnel)*t;
            Zone=b.Zone;Preset=b.Preset;Pattern=b.Pattern;Sustained=b.Sustained;Intensity=b.Intensity;
            DebrisLoss=b.DebrisLoss;CloudBase=b.CloudBase;CloudTop=b.CloudTop;Inside=b.Inside;Phase();
        }
    }

    // Stateless, periodic in longitude. A time jump costs the same as a single tick.
    internal static class Forecast
    {
        internal static float Clamp(float x) => x < 0 ? 0 : (x > 1 ? 1 : x);
        internal static float Ramp(float a,float b,float value)
        {
            float t=Clamp((value-a)/(b-a));
            return t*t*(3-2*t);
        }

        internal static int Seed(string name, int seed)
        {
            unchecked { foreach(char c in name) seed=(seed*16777619)^c; }
            return seed;
        }

        internal static Climate Classify(string name, double density, bool water)
        {
            switch (name.ToLowerInvariant())
            {
                case "earth": case "地球": return Climate.Temperate;
                case "mars": case "火星": return Climate.Arid;
                case "venus": case "金星": return Climate.Hot;
                case "titan": case "土卫六": return Climate.Titan;
                case "triton": case "pluto": return Climate.Frozen;
                case "jupiter": case "木星": return Climate.Giant;
                case "saturn": case "土星": return Climate.Saturn;
                case "uranus": case "天王星": return Climate.Uranus;
                case "neptune": case "海王星": return Climate.Neptune;
                default: return water ? Climate.Temperate : density < .001 ? Climate.Arid :
                    density > .05 ? Climate.Hot : Climate.Temperate;
            }
        }

        internal static float Cell(int seed,int x,long y)
        {
            unchecked
            {
                uint n=(uint)seed ^ ((uint)x*0x9e3779b9u) ^ ((uint)y*0x85ebca6bu) ^ (uint)(y>>32);
                n ^= n>>16; n*=0x7feb352du; n ^= n>>15; n*=0x846ca68bu; n ^= n>>16;
                return (n>>8)*(1f/16777216);
            }
        }

        internal static float Field(int seed,double turns,int cells,double time)
        {
            double x=(turns-Math.Floor(turns))*cells;
            int a=(int)x%cells, b=(a+1)%cells;
            long t=(long)Math.Floor(time);
            float f=Ramp(0,1,(float)(x-Math.Floor(x))), g=Ramp(0,1,(float)(time-t));
            return (Cell(seed,a,t)*(1-f)+Cell(seed,b,t)*f)*(1-g)
                 + (Cell(seed,a,t+1)*(1-f)+Cell(seed,b,t+1)*f)*g;
        }

        internal static Weather Sample(Climate zone, int seed, double angle, double seconds,
            float period, float height, float agl, float airHeight, Mode mode,
            Site site=default, Large large=Large.Auto, Meso meso=Meso.Auto, Scenario choice=default)
        {
            if (!(airHeight>0) || height>=airHeight) return default;
            double t=seconds/period, lon=angle/(Math.PI*2);
            float blend=0;
            if(mode!=Mode.Auto&&site.Radius>0){
                double dx=choice.Distance(angle,site.Radius);
                float x=(float)(dx/Math.Min(85000,site.Radius*.36)+.15*Math.Sin((seconds-choice.Start)/period));
                blend=Ramp(.46f,1,Math.Abs(x));
                if(blend>=1)mode=Mode.Auto;
            }
            float front=Field(seed,lon-t/96,32,t);
            float band=Field(seed+17,lon-t/200,67,t*1.91);
            float pressure=Field(seed+88,lon,19,t*.78);
            float cold=Field(seed+46,lon,23,t*.48);
            float wet=Clamp(1.38f*(front*.74f+band*.26f)-.16f);
            float z=Clamp(height/airHeight), h=Clamp(agl/airHeight);
            if(zone!=Climate.Temperate&&zone!=Climate.Frozen){
                Pattern system=Dynamics.Read(zone,seed,lon,t,z,h,site,large,meso,cold,wet,choice,seconds,agl);
                return Atmospheres.Sample(zone,system,angle,seconds,z,agl,airHeight,wet,pressure,cold,site,mode,choice.LocalLevel,1-blend);
            }
            Pattern p=mode==Mode.Auto?Dynamics.Read(zone,seed,lon,t,z,h,site,large,meso,cold,wet,choice,seconds,agl):default;
            wet=Clamp(wet+p.Moisture+.06f*p.Lift);
            float temp=zone==Climate.Frozen?-174:33-43*cold;
            temp+=p.Temperature;
            float cover=Clamp(Ramp(.08f,.73f,wet)+p.Cloud), rain=Ramp(.59f,.86f,wet);
            float storm=Clamp(p.Storm);
            if(p.TCWeight>0){
                float density=Clamp(.19f+.35f*p.largeWeight+.34f*p.Bands+.67f*p.Wall);
                cover=cover*(1-p.TCWeight)+density*p.TCWeight;
                rain=rain*(1-p.TCWeight)+Clamp(.08f+.71f*p.Bands+p.Wall)*p.TCWeight;
                temp=Math.Max(temp,19*p.TCWeight);
            }
            if(Scale.Cold(p.Meso))temp=Math.Min(temp,p.Meso==Meso.Freezing?-1:-3);
            if(Scale.Convective(p.Meso)&&p.Meso!=Meso.Haboob)temp=Math.Max(9,temp);
            float fog=Ramp(.34f,.75f,wet)*(1-Ramp(.05f,.32f,Math.Abs(pressure-.5f)))*(1-rain);
            fog=Clamp(Math.Max(fog,p.Fog))*(1-Clamp(p.TCWeight+storm));
            float wind=(pressure*2-1)*(9+storm*7)+p.Flow;
            float snow=0,dust=0;
            switch(zone)
            {
                default:
                    rain=Math.Max(rain,Math.Max(storm*.85f,p.Ice));
                    snow=rain*(1-Ramp(-2,3,temp-Math.Max(0,height-agl)*.005f));
                    bool warmCell=Scale.Convective(p.Meso)&&p.Meso!=Meso.Haboob;
                    snow=warmCell||p.TCWeight>.5f?0:Clamp(Math.Max(snow,p.Snow)*(1-Clamp(p.Ice+p.Hail)));
                    rain=Clamp(Math.Max(rain-Math.Min(snow,rain),p.Hail*.65f))*(1-snow);
                    storm*=1-snow; break;
            }
            dust=Clamp(Math.Max(dust,p.Dust));
            if(zone==Climate.Frozen){snow=Clamp(snow+rain);rain=0;}
            if(dust>0){rain*=1-dust;snow*=1-dust;storm*=1-dust;}
            cover=Clamp(Math.Max(cover,Math.Max(storm,Math.Max(rain,snow))*.96f));
            if (mode!=Mode.Auto)
            {
                fog=rain=snow=storm=dust=0;
                float sign=Cell(seed+181,0,0)>.5f?1:-1;
                switch(mode)
                {
                    case Mode.Clear: cover=.04f; wind=2*sign; break;
                    case Mode.Fair: cover=.49f; wind=5*sign; break;
                    case Mode.Overcast: cover=.95f; wind=7*sign; break;
                    case Mode.Rain: rain=.81f; cover=.95f; wind=6*sign; fog=.12f; break;
                    case Mode.Storm: rain=cover=storm=1; wind=17*sign; fog=.16f; break;
                    case Mode.Snow: snow=1; cover=.84f; wind=3*sign; fog=.23f; temp=Math.Min(-3,temp); break;
                    case Mode.Fog: cover=.40f; fog=1; wind=1.1f*sign; break;
                    case Mode.Dust: cover=.21f; dust=1; wind=21*sign; break;
                }
                int grade=choice.LocalLevel>0?choice.LocalLevel:4;
                float f=Scale.Power(grade);
                p.Grade=p.Level=grade;
                p.largeWeight=1;p.mesoWeight=f;
                switch(mode){
                    case Mode.Clear:p.Large=Large.High;cover=.06f*(1-f);break;
                    case Mode.Fair:p.Large=Large.Ridge;cover=.23f+.44f*f;break;
                    case Mode.Overcast:p.Large=Large.Stationary;cover=.71f+.29f*f;break;
                    case Mode.Storm:p.Large=Large.Cold;p.Meso=Meso.Cluster;p.Lift=1.5f*f;p.Shear=f;temp=Math.Max(10,temp);break;
                    case Mode.Rain:p.Large=Large.Warm;p.Lift=.42f*f;temp=Math.Max(5,temp);break;
                    case Mode.Snow:p.Large=Large.Surge;p.Meso=Meso.Snowband;break;
                    case Mode.Fog:p.Large=Large.High;p.Meso=Meso.Stratus;break;
                    case Mode.Dust:p.Large=Large.Trough;p.Meso=Meso.Haboob;p.Parent=Meso.Line;p.Lift=-f;break;
                }
                wind*=(.4f+.92f*f)*(.76f+.48f*pressure);
                cover=Clamp(cover*(.97f+.06f*band));
                rain*=f;snow*=f;storm*=f;dust*=f;fog*=f;
                p.Pressure=(p.Large==Large.High?12:-8)*f;
            }
            if(p.Eye>0){
                float visible=1-Clamp(p.Eye);
                rain*=visible;storm*=visible;cover*=visible;fog*=visible;snow*=visible;dust*=visible;
            }
            if(zone==Climate.Temperate && p.Meso==Meso.Stratus)
                cover=Math.Max(cover,.91f*fog);
            // The lower troposphere follows terrain, the upper limit follows the planet.
            float air=1-Ramp(.26f,.92f,z);
            float baseM=airHeight*(.046f-.022f*cover-.011f*storm);
            float topM=baseM+airHeight*(.013f+.055f*cover+.112f*storm);
            // Continuous extra convective depth in the active eyewall. Use the
            // same top for rendering, immersion, vertical mixing and forecasts.
            if(zone==Climate.Temperate && p.TCWeight>0){
                float deep=Ramp(Scale.MaxWind(5),Scale.MaxWind(6),p.CloudPeak);
                float core=Ramp(Scale.MaxWind(6),Scale.MaxWind(7),p.CloudPeak);
                float hyper=Ramp(Scale.MaxWind(7),Scale.MaxWind(8),p.CloudPeak);
                float active=Clamp(p.Wall+.18f*p.Bands)*Clamp(cover*1.25f)*(1-Clamp(p.Eye));
                float extra=(.012f*deep+.037f*core)*active;
                topM+=airHeight*(extra*(1-hyper)+hyper*.36f*Clamp(p.Wall+.5f*p.Bands));
            }
            if(zone==Climate.Temperate){
                // Condensation in a moist stable layer lowers the deck; a
                // mountain wave condenses higher and remains shallow.
                float stable=Clamp(Math.Max(fog,Math.Max(snow,Clamp(p.Ice))))*(1-storm);
                float lens=p.Meso==Meso.MountainWave?Clamp(p.mesoWeight)*(1-storm):0;
                float thickness=topM-baseM;
                baseM=baseM*(1-.67f*stable)+airHeight*.055f*lens;
                topM=baseM+Math.Max(airHeight*.005f,thickness*(1-.56f*stable)*(1-.73f*lens));
            }
            float inside=Ramp(baseM*.78f,baseM*1.11f,agl)*(1-Ramp(topM*.83f,topM*1.1f,agl))*cover;
            float lower=(1-Ramp(topM*.68f,topM*1.05f,agl))*air;
            float amount=storm+dust;
            float gust=(float)(Math.Sin(seconds*.83+angle*57)*.53+Math.Sin(seconds*1.69+seed)*.27+
                Math.Sin(seconds*.32+angle*32)*.20);
            float shear=1+.38f*Ramp(0,.08f,h)+p.Shear*.16f*Ramp(0,.09f,h);
            float dir=(float)Math.Tanh(wind*.65f);
            float mean=(wind+dir*amount*4)*shear;
            mean=mean*(1-Clamp(p.TCWeight))+p.TCWind*(1+.22f*Ramp(.001f,.05f,h));
            float turbulence=gust*(1.1f+amount*4+2.6f*p.Shear+inside*1.8f)*(1-Clamp(p.Eye));
            // In the core the EF gust is the total wind target, not an increment on top of the storm.
            float replace=p.SpinRadius>0?p.Vortex*(1-Ramp(1,5,Math.Abs(p.CoreDistance)/p.SpinRadius)):0;
            wind=((mean+turbulence)*(1-replace)+p.Spin)*air;
            // Turbulent mixing disperses incidental ground fog. Preserve a
            // resolved stratus deck, blowing snow and explicit fog presets.
            if(mode==Mode.Auto && zone==Climate.Temperate)
                fog=Math.Max(Math.Min(fog,p.Fog),fog*(1-.86f*Ramp(3,12,Math.Abs(mean))));
            float vertical=(7.6f*p.Lift+inside*gust*2.8f)*air;
            if(p.Meso==Meso.Burst)vertical-=13*Ramp(0,.45f,p.mesoWeight)*Clamp(-p.Lift)*air*(1-Ramp(.06f,.2f,h));
            if(p.Ice>.01f){
                // Shallow freezing surface layer beneath a positive melting layer.
                temp=Math.Min(temp,-1f)+Ramp(.002f,.028f,h)*(1-Ramp(.034f,.07f,h))*(Math.Abs(temp)+11);
            }
            int intensity=mode!=Mode.Auto?p.Level:Scale.Grade(Math.Max(Math.Max(fog,dust),
                Math.Max(Math.Max(storm,snow),Math.Max(rain,cover*.69f))));
            if(mode==Mode.Auto && p.Level>0 && (p.Hail>.04f||p.Ice>.04f||p.Snow>.08f||p.Fog>.15f||p.Dust>.09f))intensity=p.Level;
            bool water=zone==Climate.Temperate || zone==Climate.Frozen;
            float reference=zone==Climate.Arid?6:zone==Climate.Hot?92000:zone==Climate.Frozen?1460:1013;
            Weather result=new Weather {
                SprayBeta=zone==Climate.Temperate?Weather.Spray(mean,gust,p.Wall,rain,agl,site):0,
                Zone=zone,Preset=mode,Cover=cover*air, Shade=(cover*.45f+rain*.24f+storm*.31f+snow*.12f)*air,
                Rain=rain*lower,Snow=snow*lower,Dust=dust*lower,
                Fog=fog*(1-Ramp(.006f,.053f,h))*air,Storm=storm*lower,
                Wind=wind,Sustained=mean*air,Intensity=intensity,CloudBase=baseM,CloudTop=topM,Inside=inside,Gust=gust*(.18f+amount)*lower,
                Pattern=p,Vertical=vertical,Hail=water?Clamp(p.Hail)*lower:0,
                Ice=water?Clamp(p.Ice)*lower:0,Funnel=Clamp(p.Vortex)*lower,DebrisLoss=Ramp(5,Math.Max(65,p.SpinRadius*.8f),agl),
                Pressure=reference*(1+(p.Pressure+(pressure-.5f)*12)/1013)*(float)Math.Exp(-z*5.2),
                Temperature=temp-Math.Min(65,Math.Max(0,height)*.006f)
            };
            if(mode!=Mode.Auto&&blend>0){
                Weather environment=Sample(zone,seed,angle,seconds,period,height,agl,airHeight,Mode.Auto,site,0,0,choice);
                Weather centre=result;
                result.Approach(environment,blend);
                if(blend<.5f){
                    result.Pattern=centre.Pattern;result.Preset=centre.Preset;result.Intensity=centre.Intensity;
                }
                result.CloudBase=centre.CloudBase+(environment.CloudBase-centre.CloudBase)*blend;
                result.CloudTop=centre.CloudTop+(environment.CloudTop-centre.CloudTop)*blend;
                result.Inside=centre.Inside+(environment.Inside-centre.Inside)*blend;
            }
            result.Phase();
            return result;
        }
    }
}






