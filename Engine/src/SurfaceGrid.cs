using System;
using SFS.WorldBase;
using static MultiWeatherEngine.Forecast;

namespace MultiWeatherEngine
{
    // Only this constructor touches SFS terrain. Profiles are immutable after publication.
    internal sealed class SurfaceGrid
    {
        internal const int N=2048,Mask=N-1;
        readonly Site[] sites=new Site[N];
        readonly double[] ground;
        internal double Radius;
        internal SurfaceGrid(Planet planet)
        {
            Radius=planet.Radius;
            var angles=new double[N];
            for(int i=0;i<N;i++)angles[i]=i*(2*Math.PI/N);
            ground=planet.data.hasTerrain?planet.GetTerrainHeightAtAngles(angles,false):new double[N];
            ulong oceans=0;
            if(planet.data.hasWater)for(int k=0;k<64;k++){
                int wet=0;
                for(int i=0;i<N/64;i++)if(ground[k*(N/64)+i]<0)wet++;
                if(wet>N/128)oceans|=1UL<<k;
            }
            int stride=Math.Max(1,(int)Math.Round(3000*N/(2*Math.PI*Radius)));
            for(int i=0;i<N;i++){
                Site s=new Site{Radius=Radius,Surveyed=true,Sea=planet.data.hasWater&&ground[i]<0,Oceans=oceans};
                double min=ground[i],max=min;
                for(int k=-2;k<=2;k++){
                    int d=k==0?0:Math.Sign(k)*(Math.Abs(k)==1?1:stride);
                    double h=ground[(i+d)&Mask];
                    min=Math.Min(min,h);max=Math.Max(max,h);
                    if(planet.data.hasWater && h<0){s.Water+=.2f;s.Coast+=Math.Sign(k)*.5f;}
                }
                s.Relief=Clamp((float)(max-min)/310);
                s.Slope=Math.Max(-1,Math.Min(1,(float)(ground[(i-1)&Mask]-ground[(i+1)&Mask])/95));
                sites[i]=s;
            }
            if(planet.data.hasWater)for(int i=0;i<N;i++)ground[i]=Math.Max(0,ground[i]);
        }
        internal Site At(double a,out float elevation)
        {
            double x=a*(N/(2*Math.PI)),k=Math.Floor(x);
            int i=(int)k&Mask,j=(i+1)&Mask;
            float f=(float)(x-k);
            elevation=(float)(ground[i]+(ground[j]-ground[i])*f);
            Site s=sites[i],b=sites[j];
            if(f>.5f)s.Sea=b.Sea;
            s.Coast+=(b.Coast-s.Coast)*f;s.Slope+=(b.Slope-s.Slope)*f;
            s.Water+=(b.Water-s.Water)*f;s.Relief+=(b.Relief-s.Relief)*f;
            return s;
        }
    }
    internal struct Snapshot
    {
        internal Climate Zone;
        internal int Seed,Key;
        internal double Time;
        internal float Period,Air;
        internal Mode Mode;
        internal Large Large;
        internal Meso Meso;
        internal Scenario Choice;
        internal SurfaceGrid Grid;
        internal Weather Read(double a,float height,float above,Site s,float later=0)=>
            Sample(Zone,Seed,a,Time+later,Period,height,above,Air,Mode,s,Large,Meso,Choice);
        internal Weather AtPosition(double a,float height,float agl)=>Read(a,height,agl,Grid.At(a,out _));
        internal Weather Column(double a)=>AtLayer(a,10);
        internal Weather AtLayer(double a,float agl){
            float ground;
            Site site=Grid.At(a,out ground);
            return Read(a,ground+agl,agl,site);
        }
    }
}
