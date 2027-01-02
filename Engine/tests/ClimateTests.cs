using System;
using MultiWeatherEngine;

static class ClimateTests
{
    static void Check(bool ok,string message)
    {
        if(!ok) {Console.WriteLine("FAIL "+message);Environment.Exit(1);}
    }
    static Weather Read(double sec, double a, Climate c=Climate.Temperate, Mode m=Mode.Auto,
        float height=49, float above=1, float air=30000) =>
        Forecast.Sample(c,Forecast.Seed("Earth",2001),a,sec,210,height,above,air,m);
    static void Main()
    {
        VisibilityAudit.Run();
        Check(Forecast.Classify("Earth",.005,true)==Climate.Temperate,"Earth");
        Check(Forecast.Classify("Mars",.0002,false)==Climate.Arid,"Mars");
        Check(Forecast.Classify("Venus",.5,false)==Climate.Hot,"Venus");
        Check(Forecast.Classify("Titan",.5,false)==Climate.Titan,"Titan");
        Check(Forecast.Classify("Jupiter",.01,false)==Climate.Giant,"Jupiter");
        foreach(string name in new[]{"Earth","Mars","Venus","Titan","Jupiter","Saturn","Uranus","Neptune"}){
            Climate c=Forecast.Classify(name,.01,false);
            if(name=="Saturn"||name=="Uranus"||name=="Neptune")Check(c.ToString()==name,"separate "+name);
            float lo=999,hi=-999;
            for(int i=0;i<256;i++){
                double x=2*Math.PI*i/256;
                float jet=Atmospheres.Jet(c,x,123,.1f);
                lo=Math.Min(lo,jet);hi=Math.Max(hi,jet);
                foreach(float z in new[]{.01f,.10f,.35f,.65f,.99f}){
                    var v=Read(123,x,c,Mode.Auto,z*30000,z*30000);
                    var wrap=Read(123,x+Math.PI*2,c,Mode.Auto,z*30000,z*30000);
                    Check(Math.Abs(v.Wind-wrap.Wind)<.002f&&v.CloudTop>v.CloudBase&&v.Cover>=0&&v.Cover<=1.001f,"cloud seam "+name);
                    if(c!=Climate.Temperate)Check(v.Snow==0&&v.Funnel==0&&(c==Climate.Titan||v.Rain==0),"Earth precipitation "+name);
                }
            }
            if(c.Giant())Check(lo<0&&hi>0,"jets "+name);
            if(c==Climate.Saturn)Check(hi>350,"Saturn");
            if(c==Climate.Neptune)Check(lo< -390,"Neptune");
            if(c==Climate.Hot||c==Climate.Titan)Check(Math.Abs(Atmospheres.Jet(c,1,123,.58f))>12*Math.Abs(Atmospheres.Jet(c,1,123,.01f)),"vertical shear "+name);
            Console.WriteLine("PASS "+name+" sampled 256 angles x 5 heights, reference jet "+lo+" to "+hi);
        }
        Check(Scale.WindGrade(.29f)==0&&Scale.WindGrade(56.1f)==17&&Scale.WindGrade(-24.5f)==10,"wind thresholds");
        Check(Scale.Daily(49.9f,false)=="大雨"&&Scale.Daily(50,false)=="暴雨"&&Scale.Daily(30,true)=="特大暴雪","daily thresholds");
        Check(Scale.Dust(49,15)=="特强沙尘暴" && Scale.Dust(840,17)=="沙尘暴","visibility");
        for(int i=1;i<=8;i++)for(int j=1;j<=6;j++){
            Weather w=Forecast.Sample(Climate.Temperate,617,0,320,210,10,10,30000,(Mode)i,default,0,0,new Scenario{LocalLevel=j});
            Check(w.Kind==(Mode)i&&w.Intensity==j,"preset levels "+i+" "+j);
        }
        for(int i=1;i<=8;i++) Check(Read(0,0,m:(Mode)i).Kind==(Mode)i,"preset "+i);
        Check(Read(12,0,m:Mode.Storm,air:0).Equals(default(Weather)),"vacuum");
        Check(Read(12,0,m:Mode.Storm,height:30001).Equals(default(Weather)),"orbit");
        Check(Read(12,0,m:Mode.Rain,height:7500,above:7200).Rain==0,"above rain");
        Check(Read(12,0,m:Mode.Rain,height:7500,above:300).Rain>0,"high terrain");
        Check(Read(12,0,m:Mode.Fog,height:3000,above:2100).Fog==0,"above fog");
        var coast=new Site{Radius=315000,Water=.6f,Relief=.74f,Slope=.51f,Coast=-.5f};
        Weather Sample(int large,int mid,double a,double sec,float alt=0) =>
            Forecast.Sample(Climate.Temperate,14581,a,sec,210,alt+40,alt,30000,Mode.Auto,coast,(Large)large,(Meso)mid,new Scenario{Origin=1.56,Start=12294000});
        Check(Pattern.LargeNames.Length==Enum.GetValues(typeof(Large)).Length,"large menu");
        Check(Pattern.MesoNames.Length==Enum.GetValues(typeof(Meso)).Length,"meso menu");
        for(int l=0;l<Pattern.LargeNames.Length;l++)
        for(int m=0;m<Pattern.MesoNames.Length;m++)
        for(int i=0;i<24;i++)
        {
            double angle=1.56+(i%6==0?0:i%6==1?.0002:i%6==2?-.002:i%6==3?.012:i%6==4?-.08:.24),seconds=12294000+i*7;
            float alt=i%3==0?8400:i%3==1?1000:0;
            if(i==2&&(m==9||m==25)){
                var spawn=Population.Start(12294000,315000,14581,Climate.Temperate,0,210,false)
                    .Add(12294000,new Scenario{Origin=1.56},(Large)l,(Meso)m,1).Until(seconds);
                angle=spawn.Items[1].Project(seconds-spawn.Time,out _)/315000;
            }
            Weather a=Sample(l,m,angle,seconds,alt),b=Sample(l,m,angle-2*Math.PI,seconds,alt);
            Check(a.Pressure>0 && a.Pressure<1160 && Math.Abs(a.Vertical)<65 && Math.Abs(a.Wind)<180,"pressure and wind");
            Check(Math.Abs(a.Wind-b.Wind)<.001 && Math.Abs(a.Pressure-b.Pressure)<.002,"system seam");
            Check(a.Rain>=0 && a.Snow>=0 && a.Rain+a.Snow<=1.0001,"precipitation");
            if(i==0&&(m!=0||l!=0))Check(a.Pattern.Large==Scale.Host((Large)l,(Meso)m),"inactive host "+l+"/"+m);
            if(i==2&&m!=0&&m!=(int)Meso.Spiral)Check(a.Pattern.Meso==(Meso)m,"inactive child "+l+"/"+m+" got "+a.Pattern.Meso);
            if(a.Pattern.Meso!=Meso.Auto)Check(Scale.Supports(a.Pattern.Large,a.Pattern.Meso),"parent "+a.Pattern.Large+"/"+a.Pattern.Meso);
            if(a.Pattern.Meso==Meso.Spiral)Check(a.Pattern.Large==Large.Typhoon,"orphan rainband");
            if(a.Funnel>.1f)Check(a.Pattern.Parent==Meso.Supercell||a.Pattern.Parent==Meso.Confluence,"orphan funnel");
            if(a.Hail>.02f)Check(a.Pattern.Parent==Meso.Supercell||a.Pattern.Meso==Meso.Supercell,"orphan hail");
        }
        Weather Trial(Large l,Meso m,int level,double meters,int form=0,float height=10) =>
            Forecast.Sample(Climate.Temperate,14581,-meters/315000,0,210,40+height,height,30000,Mode.Auto,
                new Site{Radius=315000,Sea=form==7,Surveyed=true,Oceans=ulong.MaxValue},l,m,new Scenario{LargeLevel=level,LocalLevel=Math.Min(6,level),Shape=form});
        for(int index=1;index<=46;index++){
            bool big=index<=21;
            Large l=big?(Large)index:Large.Auto;Meso m=big?Meso.Auto:(Meso)(index-21);
            float contrast=0;
            for(int step=-10;step<=10;step++){
                double x=step*(big?4200:230);
                var weak=Trial(l,m,1,x);
                var strong=Trial(l,m,6,x);
                Check(weak.Visibility>0&&strong.Visibility>0&&weak.Visibility<=32000&&strong.Visibility<=32000,"visibility "+l+"/"+m);
                contrast+=Math.Abs(weak.Wind-strong.Wind)+Math.Abs(weak.Vertical-strong.Vertical)+
                    Math.Abs(weak.Rain-strong.Rain)+Math.Abs(weak.Snow-strong.Snow);
            }
            Check(contrast>.01f,"no physical contrast "+l+" "+m);
        }
        Console.WriteLine("PASS nonzero wind, lift or precipitation response across all 46 systems.");
        var sea=new Site{Radius=315000,Surveyed=true,Oceans=ulong.MaxValue,Sea=true};
        var dry=new Site{Radius=315000,Surveyed=true};
        Weather Spout(Site location)=>Forecast.Sample(Climate.Temperate,1212,1.2,410,210,10,10,30000,Mode.Auto,
            location,Large.Cold,Meso.Tornado,new Scenario{Shape=7,Origin=1.2,Start=410});
        Check(Spout(sea).Pattern.Form==FunnelType.Water&&Spout(dry).Pattern.Form==FunnelType.Land,"water boundary");
        double hcenter=-78000*.34*Math.Sin(.58);
        foreach(int side in new[]{-1,1}){
            double wallAt=hcenter+side*78000*.18;
            var four=Trial(Large.Typhoon,Meso.Spiral,6,wallAt);
            var five=Trial(Large.Typhoon,Meso.Spiral,7,wallAt);
            var eight=Trial(Large.Typhoon,Meso.Spiral,8,wallAt);
            Check(five.CloudTop>four.CloudTop+700&&eight.CloudTop>five.CloudTop+5000,"wall depth");
            Check(Math.Abs(five.Cover-four.Cover)<.05,"preserve wall coverage");
            float probe=four.CloudTop*1.1f;
            Check(Trial(Large.Typhoon,Meso.Spiral,7,wallAt,0,probe).Inside>
                Trial(Large.Typhoon,Meso.Spiral,6,wallAt,0,probe).Inside,"C5 cloud immersion");
            Console.WriteLine("PASS side {0} tops C4 {1:F0}, C5 {2:F0}, Hyper {3:F0}",side,four.CloudTop,five.CloudTop,eight.CloudTop);
        }
        var hyperEye=Trial(Large.Typhoon,Meso.Spiral,8,hcenter);
        var hyperWall=Trial(Large.Typhoon,Meso.Spiral,8,hcenter+78000*.18);
        Check(hyperWall.Pattern.Grade==8&&Math.Abs(hyperWall.Sustained)>190&&hyperWall.CloudTop>12000&&hyperWall.Vertical>30&&Math.Abs(hyperEye.Wind)<3,"hypercane");
        Check(hyperEye.Visibility>10000&&hyperWall.Visibility<2000&&hyperWall.RainRate>100,"hypercane visibility");
        Console.WriteLine("Eye {0:F0} m, wall {1:F0} m at {2:F1} mm/h",hyperEye.Visibility,hyperWall.Visibility,hyperWall.RainRate);
        foreach(var mode in new[]{Mode.Clear,Mode.Fair,Mode.Overcast,Mode.Rain,Mode.Storm,Mode.Snow,Mode.Fog,Mode.Dust}){
            float last=32001;
            for(int j=1;j<=6;j++){
                var w=Forecast.Sample(Climate.Temperate,1212,0,0,210,10,10,30000,mode,sea,0,0,new Scenario{LocalLevel=j});
                Check(w.Visibility<=last&&w.Visibility>0,"visibility scale "+mode);
                if(j==1||j==6)Console.WriteLine("{0} grade {1}: {2:F0} m",mode,j,w.Visibility);
                last=w.Visibility;
            }
        }
        var track=Population.Start(0,315000,124,Climate.Temperate,ulong.MaxValue,210,false)
            .Add(0,new Scenario{LargeLevel=8,Origin=hcenter/315000},Large.Typhoon,Meso.Spiral,1);
        foreach(double sec in new[]{0,4.75,11.5,39.75}){
            var world=track.Until(sec);
            var body=world.Items[0];
            double centre=(body.X+body.Travel(sec-world.Time))/world.Radius;
            Weather SampleTrack(double x)=>Forecast.Sample(Climate.Temperate,124,centre+x*body.Radius/world.Radius,sec,210,10,10,30000,Mode.Auto,sea,0,0,new Scenario{World=world});
            var l=SampleTrack(-.18);var r=SampleTrack(.18);var e=SampleTrack(0);
            Check(l.Sustained*r.Sustained<0&&e.Pattern.Eye>.8&&l.Pattern.Wall>.8&&r.Pattern.Wall>.8&&l.Visibility<2000&&r.Visibility<2000,"moving wall "+sec);
        }
        int eastBursts=0,westBursts=0;
        for(int seed=1;seed<=100;seed++){
            var burst=Population.Start(0,315000,seed,Climate.Temperate,ulong.MaxValue,210,false)
                .Add(0,new Scenario{LargeLevel=6,LocalLevel=6},Large.Cold,Meso.Burst,1);
            var initial=burst.Items[1];
            var later=burst.Until(30);
            var moving=later.Items[1];
            Check(initial.Id==moving.Id&&Math.Abs(moving.X-initial.X)>50,"burst drift "+seed);
            if(moving.X>initial.X)eastBursts++;else westBursts++;
            Weather AtBurst(double metres)=>Forecast.Sample(Climate.Temperate,seed,(moving.X+metres)/315000,30,210,10,10,30000,Mode.Auto,sea,0,0,new Scenario{World=later});
            float r=Dynamics.BurstRadius(moving.Radius);
            var leftFlow=AtBurst(2*r);var rightFlow=AtBurst(-2*r);
            var impact=AtBurst(0);
            if(leftFlow.Wind*rightFlow.Wind>=0)Console.WriteLine("Background {0}: {1} {2} {3}",seed,leftFlow.Wind,impact.Wind,rightFlow.Wind);
            Check(impact.Vertical<leftFlow.Vertical-5&&impact.Vertical<rightFlow.Vertical-5&&
                leftFlow.Wind<impact.Wind-5&&rightFlow.Wind>impact.Wind+5,"burst profile "+seed+" "+leftFlow.Wind+" "+impact.Wind+" "+rightFlow.Wind);
        }
        Check(eastBursts>0&&westBursts>0,"burst directions");
        Console.WriteLine("PASS bursts 30 s: +{0} -{1}",eastBursts,westBursts);
        var mixed=Trial(Large.Cold,Meso.Snowband,6,0);
        var cellRain=Trial(Large.Cold,Meso.Cell,6,0);
        Check(mixed.Snow>.4f&&cellRain.Snow==0,"cell phase");
        for(int j=0;j<20;j++){mixed.Approach(cellRain,.15f);Check(mixed.Rain*mixed.Snow==0,"phase transition");}
        Console.WriteLine("PASS Hypercane eye, wall wind, cloud top, updraft and snow/rain transition");
        for(int grade=1;grade<=7;grade++){
            double offset=78000*.34*Math.Sin(.58);
            var eye=Trial(Large.Typhoon,Meso.Spiral,grade,-offset);
            var left=Trial(Large.Auto,Meso.Spiral,grade,-offset-78000*.18);
            var right=Trial(Large.Typhoon,Meso.Auto,grade,-offset+78000*.18);
            Check(left.Sustained*right.Sustained<0,"eyewall reversal");
            Check(Scale.TC(Math.Abs(left.Sustained)/.51444444f)==grade,"TC grade "+grade+" "+left.Sustained);
            if(grade>=4)Check(eye.Pattern.Eye>.98f && Math.Abs(eye.Wind)<3 && eye.Cover<.08f && right.Cover>.85f,"eye calm");
        }
        for(int level=1;level<=6;level++)for(int shape=1;shape<=7;shape++){
            double dx=-Trial(Large.High,Meso.Tornado,level,0,shape).Pattern.CoreDistance;
            var core=Trial(Large.High,Meso.Tornado,level,dx,shape);
            float size=core.Pattern.SpinRadius;
            var left=Trial(Large.High,Meso.Tornado,level,dx-size,shape);
            var right=Trial(Large.High,Meso.Tornado,level,dx+size,shape);
            Check((int)core.Pattern.Form==shape,"shape mismatch");
            Check(core.Funnel>.9f&&core.Pattern.Parent!=0&&core.Pattern.Large==Large.Cold,"attached vortex");
            Check(left.Pattern.Spin<0 && right.Pattern.Spin>0 && core.Vertical>3 && left.Wind*right.Wind<0,"vortex winds");
            Check(Math.Abs(Math.Abs(right.Wind)-right.Pattern.PeakGust)<.02,"peak wind target");
            Check(Scale.Tornado(core.Pattern.PeakGust/.44704f)==core.Pattern.Level,"funnel grade");
            Check(Trial(Large.High,Meso.Tornado,level,16000,shape).Funnel==0,"outside funnel");
        }
        int naturalDust=0,naturalBursts=0,naturalTwisters=0,activeDust=0,activeBursts=0,activeTornado=0;
        for(int seed=0;seed<12;seed++){
            var pop=Population.Start(0,315000,seed,Climate.Temperate,0,210,false);
            for(int k=1;k<=520;k++){
                pop=pop.Until(k*10,false);
                foreach(var body in pop.Items){
                    if(body.Big)continue;
                    if(body.Age==70&&(body.Local==Meso.DustDevil||body.Local==Meso.Burst||body.Local==Meso.Tornado)){
                        double phi=body.Project(0,out _)/315000;
                        var test=Forecast.Sample(Climate.Temperate,seed,phi,pop.Time,210,10,10,30000,Mode.Auto,dry,0,0,new Scenario{World=pop});
                        if(test.Pattern.Meso==body.Local){
                            if(body.Local==Meso.DustDevil&&test.Dust>.05f)activeDust++;
                            if(body.Local==Meso.Burst&&test.Vertical< -1&&test.Pattern.Parent==Meso.Cluster)activeBursts++;
                            if(body.Local==Meso.Tornado&&test.Funnel>.05f&&test.Pattern.Parent!=0)activeTornado++;
                        }
                    }
                    if(body.Age!=0)continue;
                    bool supported=false;
                    foreach(var parent in pop.Items)if(parent.Id==body.Parent&&parent.Big&&Scale.Supports(parent.Broad,body.Local))supported=true;
                    Check(supported,"missing natural host "+body.Local);
                    Check(body.Parent!=0&&body.Group==0,"automatic host");
                    if(body.Local==Meso.DustDevil)naturalDust++;
                    if(body.Local==Meso.Burst)naturalBursts++;
                    if(body.Local==Meso.Tornado)naturalTwisters++;
                }
            }
        }
        Console.WriteLine("automatic births: dust {0} bursts {1} tornadoes {2}",naturalDust,naturalBursts,naturalTwisters);
        Console.WriteLine("active at 70s: dust {0} bursts {1} tornadoes {2}",activeDust,activeBursts,activeTornado);
        Check(activeDust*activeBursts*activeTornado>0,"active children");
        Check(naturalDust*naturalBursts*naturalTwisters>0,"natural children");
        foreach(var kind in new[]{Large.Typhoon,Large.Cyclone,Large.Low,Large.High,Large.Cutoff,Large.Block,Large.Subtropical}){
            var pair=Population.Start(0,315000,91,Climate.Temperate,ulong.MaxValue,210,false)
              .Add(0,new Scenario{LargeLevel=6},kind,0,1).Add(0,new Scenario{Origin=.035,LargeLevel=4},kind,0,2).Until(10);
            Check(pair.Items[0].Pair!=null&&pair.Items[1].Pair!=null,"link "+kind);
            double first=0;bool cross=false;
            for(int step=0;step<100;step++){
                pair=pair.Until(10+step);
                double dt=10+step-pair.Time;
                var gap=pair.Wrap(pair.Items[1].Project(dt,out _)-pair.Items[0].Project(dt,out _));
                if(step==0)first=gap;
                if(gap*first<0)cross=true;
                if(step==99)Check(cross&&Math.Abs(gap)<Math.Abs(first)*.1,"orbit "+kind);
            }
            Console.WriteLine("PASS mutual orbit "+kind);
        }
        foreach(var kind in new[]{Meso.DustDevil,Meso.Tornado,Meso.Supercell}){
            bool found=false;
            for(int seed=1;seed<=120&&!found;seed++){
                var pair=Population.Start(0,315000,seed,Climate.Temperate,0,210,false)
                    .Add(0,new Scenario{LocalLevel=6},Large.Auto,kind,1)
                    .Add(0,new Scenario{LocalLevel=4,Origin=.00008},Large.Auto,kind,2).Until(10);
                if(pair.Items[1].Pair==null||pair.Items[3].Pair==null)continue;
                float min=1,max=-1;
                for(int j=0;j<40;j++){
                    pair=pair.Until(j+10);
                    double x=pair.Items[3].Project(j+10-pair.Time,out float depth);
                    Check(!double.IsNaN(x)&&Math.Abs(pair.Offset(pair.Items[3],j+10,x/315000))<.01,"projected wind centre");
                    min=Math.Min(min,depth);max=Math.Max(max,depth);
                }
                found=min<0&&max>0;
            }
            Check(found,"paired "+kind);
            Console.WriteLine("PASS mutual orbit "+kind);
        }
        foreach(var climate in new[]{Climate.Temperate,Climate.Arid}){
            Weather Devil(double x,float h,Site site)=>Forecast.Sample(climate,123,x/315000,0,210,h,h,30000,Mode.Auto,site,Large.High,Meso.DustDevil,new Scenario{LocalLevel=6,LargeLevel=4});
            Check(Devil(0,10,dry).Pattern.Dust>.5f&&Devil(0,10,sea).Pattern.Dust==0&&Devil(0,950,dry).Pattern.Dust==0,"dust height and land");
            Check(Math.Abs(Devil(30,10,dry).Wind-Devil(-30,10,dry).Wind)>20,"dust rotation");
            Console.WriteLine("PASS dust land/water/height "+climate);
        }
        var offWorld=Population.Start(0,315000,14581,Climate.Temperate,0,210,false).Add(0,new Scenario{LocalLevel=5},Large.Cold,Meso.Burst,1);
        var edited=offWorld.Edit(offWorld.Items[1].Id,3,0);
        Check(edited.Items[1].Grade==3&&offWorld.Items[1].Grade==5&&edited.Items[0].Grade==offWorld.Items[0].Grade,"individual grade");
        var removed=edited.Edit(edited.Items[0].Id,0,0);
        Check(removed.Items.Length==1&&removed.Items[0].Parent==0&&removed.Items[0].Id==edited.Items[1].Id&&removed.Edit(999,0,0)==removed,"individual removal");
        Check(Math.Abs(offWorld.Items[1].X)>300&&Trial(Large.Heat,Meso.Burst,5,-offWorld.Items[1].X).Vertical< -7,"offset downburst");
        Check(Trial(Large.High,Meso.Hail,6,0).Hail>.9f,"hail");
        Check(Trial(Large.Heat,Meso.Freezing,6,0).Ice>.8f,"freezing rain");
        Console.WriteLine("PASS 48 preset intensities, water boundary, 10 m wind, visibility and 24 h precipitation scales.");
        Console.WriteLine("PASS 7 tropical categories, calm eyes and opposite winds, 42 vortex cases, nested hazards.");
        Console.WriteLine("PASS 572 circulation combinations across 24 times, altitudes and longitudes.");
        var timer=new WeatherClock();timer.Sync(300);
        for(int i=0;i<600;i++)timer.Advance(300+(i+1)*1e4,1.0/60);
        Check(Math.Abs(timer.Time-380)<.001,"warp rate");
        timer.Advance(timer.World,.1);timer.Advance(timer.World+.02,.02);
        Check(Math.Abs(timer.Time-380.02)<.001,"pause and resume");
        int approaching=0,retreating=0,curved=0;
        for(int trial=1;trial<=100;trial++){
            var frame=Population.Start(0,315000,trial,Climate.Temperate,ulong.MaxValue,210,false)
                .Add(0,new Scenario{Origin=1.2,LocalLevel=6,Shape=4},Large.Cold,Meso.Tornado,1);
            var b=frame.Items[1];
            double d=frame.Offset(b,0,1.2);
            if(d*b.Velocity<0)approaching++;else retreating++;
            Check(Math.Abs(frame.Offset(b,0,1.2+400.0/315000)-d+400)<.01,"independent of observer");
            var later=frame.Until(40);
            if(Math.Abs(later.Items[1].Velocity-b.Velocity)>.01)curved++;
            var expired=frame.Until(900,false);
            foreach(var x in expired.Items)Check(x.Id!=b.Id,"tornado respawn");
        }
        Check(approaching>20&&retreating>20&&curved>80,"unbiased motion");
        Console.WriteLine("PASS 100 random starts, approaching {0}, retreating {1}, changed speed {2}",approaching,retreating,curved);
        var population=Population.Start(0,315000,14581,Climate.Temperate,ulong.MaxValue,210);
        int oldBig=population.BigMerges,oldSmall=population.SmallMerges,oldDeaths=population.Deaths;
        int maxBig=0,maxSmall=0,overlap=0,twisters=0;
        var kinds=new int[9];
        for(int i=0;i<80000;i++)
        {
            double t=i*.56, a=i*.017;
            population=population.Until(t);
            if(i%100==0){
                maxBig=Math.Max(maxBig,population.BigCount);maxSmall=Math.Max(maxSmall,population.SmallCount);
                foreach(var b in population.Items)if(b.Local==Meso.Tornado)twisters++;
            }
            Weather Global(double az)=>Forecast.Sample(Climate.Temperate,14581,az,t,210,40,10,30000,Mode.Auto,dry,0,0,new Scenario{World=population});
            var w=Global(a);
            overlap=Math.Max(overlap,w.Pattern.LocalCount);
            kinds[(int)w.Kind]++;
            foreach(var b in population.Items)if(!b.Big&&Dynamics.Support(population,b,t,a)>0){
                bool valid=false;
                foreach(var host in population.Items)if(host.Id==b.Parent&&Scale.Supports(host.Broad,b.Local))valid=true;
                Check(valid,"missing host");
            }
            Check(w.Funnel<.1f || w.Pattern.Parent!=0,"orphan auto");
            Check(w.Pattern.Grade<=7&&w.Pattern.Level<=6&&w.Intensity>=1&&w.Intensity<=6,"intensity bounds");
            var seam=Global(a+2*Math.PI);
            Check(Math.Abs(w.Cover-seam.Cover)<.0001 && Math.Abs(w.Wind-seam.Wind)<.001,"longitude seam");
            Check(w.Equals(Global(a)),"replay");
            Check(w.Rain*w.Snow==0&&(w.Snow==0||!Scale.Convective(w.Pattern.Meso)),"rain over snow");
            Check(w.Cover>=0 && w.Cover<=1 && w.Rain+w.Snow<=1.0001 && Math.Abs(w.Wind)<180,"bounds");
            Check(Read(t,a,Climate.Arid).Rain==0 && Read(t,a,Climate.Hot).Snow==0 &&
                Read(t,a,Climate.Frozen).Rain==0 && Read(t,a,Climate.Giant).Rain==0,"planet");
        }
        Console.WriteLine("GLOBAL peak broad {0}, meso {1}, local overlap {2}, broad mergers {3}, meso mergers {4}, retired {5}, funnel sightings {6}",maxBig,maxSmall,overlap,population.BigMerges-oldBig,population.SmallMerges-oldSmall,population.Deaths-oldDeaths,twisters);
        Check(maxBig>5&&maxSmall>10&&overlap>=3&&population.BigMerges>oldBig&&population.SmallMerges>oldSmall&&population.Deaths>oldDeaths&&twisters>0,"global evolution");
        for(int i=1;i<=7;i++) Check(kinds[i]>0,"unreachable Earth weather "+i);
        var sample=Read(12293825,Math.PI/2+.00029);
        Console.WriteLine("Local sample: "+sample.Kind+" cover "+sample.Cover+" rain "+sample.Rain+" wind "+sample.Wind);
        Console.WriteLine("PASS 80000 samples, 5 climates, 8 presets, replay, atmosphere and terrain, wrap.");
        Console.WriteLine(string.Join(" ",kinds));
    }
}




