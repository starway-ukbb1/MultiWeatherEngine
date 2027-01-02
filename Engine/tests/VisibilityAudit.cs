using System;
using System.IO;
using System.Globalization;
using MultiWeatherEngine;

static class VisibilityAudit
{
    // Independent environment samples; no unrelated auto-spawned storms.
    internal static void Run(){
        var site=new Site{Radius=315000,Water=.6f,Coast=.4f,Relief=.45f,Surveyed=true,Oceans=ulong.MaxValue};
        // Independent constant-speed flight path. Never adjust to subsequent
        // centre motion. The track crosses the longitude seam in both directions.
        foreach(int sign in new[]{-1,1})
        foreach(int grade in new[]{3,5,7,8}){
            var sea=site;sea.Sea=true;sea.Oceans=ulong.MaxValue;
            var scenario=new Scenario{Origin=-78000*.34*Math.Sin(.58)/site.Radius,LargeLevel=grade,LocalLevel=5};
            scenario.World=Population.Start(0,site.Radius,14581,Climate.Temperate,sea.Oceans,210,false)
                .Add(0,scenario,Large.Typhoon,Meso.Spiral,1);
            int stage=0;
            float first=0,second=0,eye=0;
            for(int k=0;k<=600;k++){
                double sec=k*.4;
                double a=sign*(sec*250-30000)/site.Radius;
                scenario.World=scenario.World.Until(sec);
                var w=Forecast.Sample(Climate.Temperate,14581,a,sec,210,90,90,30000,Mode.Auto,sea,0,0,scenario);
                if(stage==0 && w.Pattern.Wall>.75){stage=1;first=w.Sustained;}
                if(stage==1 && w.Pattern.Eye>.35 && Math.Abs(w.Sustained)<2){stage=2;eye=w.Visibility;}
                if(stage==2 && w.Pattern.Wall>.75){stage=3;second=w.Sustained;}
            }
            if(stage!=3 || first*second>=0 || (grade>=5 && eye<8000))throw new Exception("free track "+sign+" "+grade+" stage "+stage+" visibility "+eye);
            Console.WriteLine("PASS independent 250 m/s traverse sign {0}, grade {1}, wall winds {2:F1}/{3:F1}, eye visibility {4:F0} m",sign,grade,first,second,eye);
        }
        // Paired samples isolate the effects from nearby background weather.
        var calm=new Weather{Snow=.8f};
        var gale=calm;gale.Wind=24;
        if(gale.Visibility>=calm.Visibility || gale.Visibility>400)throw new Exception("blowing snow");
        var clean=new Weather{Wind=50,Cover=1};
        Console.WriteLine("Dry {0:R}, blowing snow {1:R} m",clean.Visibility,gale.Visibility);
        if(Math.Abs(clean.Visibility-32000)>.01f)throw new Exception("dry wind or cloud overhead");
        var debris=new Weather{Funnel=1,Pattern=new Pattern{CoreDistance=0,SpinRadius=90,PeakGust=85}};
        var away=debris;away.Pattern.CoreDistance=400;
        if(debris.Visibility>=300||away.Visibility<30000)throw new Exception("vortex localization");
        var lifted=debris;lifted.DebrisLoss=1;
        if(lifted.Visibility<30000||lifted.Funnel!=1)throw new Exception("vortex debris height");
        var rain=new Weather{Rain=1,Storm=1};
        var deck=rain;deck.Inside=1;
        if(deck.Visibility>=rain.Visibility || deck.Visibility>=200)throw new Exception("cloud extinction");
        Console.WriteLine("PASS dry wind, blowing snow, localized tornado core and in-cloud visibility");
        // Observer profiles in the same eyewall at the same model time.
        using(var csv=new StreamWriter(".build/spray.csv")){
            csv.WriteLine("terrain,grade,agl_m,wind_ms,rain_mmh,spray_beta_per_m,visibility_m");
            foreach(string terrain in new[]{"sea","onshore","offshore","inland"}){
                var loc=site;loc.Sea=terrain=="sea";loc.Water=loc.Sea?1:terrain=="inland"?0:.4f;
                loc.Coast=terrain=="onshore"?.8f:terrain=="offshore"?-.8f:0;
                foreach(int grade in new[]{3,5,7,8}){
                    var scenario=new Scenario{LargeLevel=grade,LocalLevel=6};
                    double centre=78000*.34*Math.Sin(.58)/loc.Radius;
                    Weather At(float h,double x)=>Forecast.Sample(Climate.Temperate,14581,centre+x*78000/loc.Radius,0,210,h,h,30000,Mode.Auto,loc,Large.Typhoon,Meso.Spiral,scenario);
                    if(At(1.5f,0).SprayBeta>0)throw new Exception("spray in calm eye");
                    foreach(float h in new[]{0,1,1.5f,2,5,10,20,30,50,70,85,90,200}){
                        var w=At(h,.18);
                        if((terrain=="inland"||h>=85)&&w.SprayBeta>0)throw new Exception("spray leaked");
                        if(terrain=="sea" && grade==8 && h==1.5f && !(w.Visibility>=5&&w.Visibility<=15))throw new Exception("sea spray");
                        csv.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3:F2},{4:F1},{5:F7},{6:F2}",terrain,grade,h,w.Wind,w.RainRate,w.SprayBeta,w.Visibility));
                    }
                }
            }
        }
        var surf=site;surf.Sea=true;
        float extreme=Weather.ContrastDepth/Weather.Spray(200,1,1,1,1.5f,surf);
        Console.WriteLine("Strongest specified near-surface spray alone: {0:F2} m",extreme);
        if(extreme<1||extreme>3)throw new Exception("extreme spray");
        int rows=0;
        using(var clouds=new StreamWriter(".build/clouds.csv",false,new System.Text.UTF8Encoding(true)))
        using(var file=new StreamWriter(".build/visibility.csv",false,new System.Text.UTF8Encoding(true))){
            clouds.WriteLine("system,host,grade,seed,offset,form,cover,base_m,top_m,layer,tower,line,lens,anvil,rain,snow,storm,eye,wall");
            file.WriteLine("system,host,grade,seed,relativeRadius,level,agl_m,wind_ms,rain_mmh,snow_mmwe_h,fog,dust,inside,hail,ice,vortex,visibility_m");
            for(int id=1;id<=46;id++){
                var m=id<=21?Meso.Auto:(Meso)(id-21);
                var l=Scale.Host(id<=21?(Large)id:Large.Auto,m);
                string name=m==0?Pattern.LargeNames[(int)l]:Pattern.MesoNames[(int)m];
                for(int grade=m==Meso.Tornado?2:1;grade<=(l==Large.Typhoon&&m==0?8:6);grade++)
                foreach(int seed in new[]{14581,1212,9283}){
                    var c=new Scenario{LargeLevel=m==Meso.Spiral?6:m==0?grade:4,LocalLevel=Math.Min(6,grade),Shape=m==Meso.Tornado?2:0};
                    c.World=Population.Start(0,site.Radius,seed,Climate.Temperate,site.Oceans,210,false).Add(0,c,l,m,1);
                    var body=c.World.Items[c.World.Items.Length-1];
                    foreach(double x in new[]{-.45,-.18,0,.18,.45}){
                        double phi=(body.X+body.Radius*x)/site.Radius;
                        Weather At(float h)=>Forecast.Sample(Climate.Temperate,seed,phi,0,210,h,h,30000,Mode.Auto,site,l,m,c);
                        var g=At(10);
                        var shape=CloudProfile.From(g);
                        if(!(shape.Amount>=0&&shape.Amount<=1&&g.CloudBase>0&&g.CloudTop>g.CloudBase&&shape.Layer>=0&&shape.Layer<=1&&shape.Tower>=0&&shape.Tower<=1))
                            throw new Exception("cloud bounds "+name);
                        if((g.Snow>.25f||g.Cover<.04f)&&shape.Tower>.01f)throw new Exception("false tower "+name);
                        if(g.Pattern.Eye>.95f&&g.Cover>.06f)throw new Exception("covered eye");
                        if(g.Pattern.Wall>.95f&&grade>=4&&g.Cover<.89f)throw new Exception("missing wall");
                        clouds.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4},{5},{6:F4},{7:F1},{8:F1},{9:F4},{10:F4},{11:F4},{12:F4},{13:F4},{14:F4},{15:F4},{16:F4},{17:F4},{18:F4}",
                            name,l,grade,seed,x,shape.Form,shape.Amount,g.CloudBase,g.CloudTop,shape.Layer,shape.Tower,shape.Line,shape.Lens,shape.Anvil,g.Rain,g.Snow,g.Storm,g.Pattern.Eye,g.Pattern.Wall));
                        int level=0;
                        foreach(float height in new[]{10,g.CloudBase*.7f,(g.CloudBase+g.CloudTop)*.5f,g.CloudTop*1.3f+50}){
                            var w=At(height);
                            if(!(w.Visibility>0 && w.Visibility<=32000.1f)||w.Rain*w.Snow!=0)throw new Exception("invalid "+name);
                            file.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4},{5},{6:F1},{7:F2},{8:F3},{9:F3},{10:F3},{11:F3},{12:F3},{13:F3},{14:F3},{15:F3},{16:F1}",
                                name,l,grade,seed,x,level++,height,w.Wind,w.RainRate,w.SnowRate,w.Fog,w.Dust,w.Inside,w.Hail,w.Ice,w.Funnel,w.Visibility));
                            rows++;
                        }
                    }
                }
            }
        }
        Console.WriteLine("PASS visibility audit: "+rows+" samples, 46 systems, 3 seeds, 5 radial offsets, 4 heights");
    }
}





