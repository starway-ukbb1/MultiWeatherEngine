using System;
using System.Threading;
using SFS.WorldBase;
using UnityEngine;
using static MultiWeatherEngine.Forecast;

namespace MultiWeatherEngine
{
    // The original SFS front-cloud renderer owns the projection, depth and limb fade.
    // Only its _CloudsTex input is replaced. No second orbital draw pass.
    internal sealed class OrbitalClouds : IDisposable
    {
        Material front,sky;
        Texture saved;
        float sharpen,opacity,originalAlpha,appliedAlpha;
        Texture2D map;
        Planet planet;
        readonly Painter painter=new Painter();
        Snapshot job,shown;
        float surfaceRadius;
        volatile bool ready;
        bool running,failed;
        string failure;
        float next;
        internal int uploads;
        internal void Draw(WeatherController app,float zoom,double angle,float altitude)
        {
            Planet p=app.planet;
            if(!p.frontCloudsMaterial||failed){Hide();return;}
            if(planet!=p||front!=p.frontCloudsMaterial){
                Hide();planet=p;
                front=p.frontCloudsMaterial;sky=p.atmosphereMaterial;
                saved=front.GetTexture("_CloudsTex");
                sharpen=front.GetFloat("_SharpenAlpha");originalAlpha=appliedAlpha=front.GetFloat("_Alpha");
                opacity=sky?sky.GetFloat("_Alpha"):0;
                if(!map){
                    map=new Texture2D(Painter.Size,Painter.Size,TextureFormat.RGBA32,true);
                    map.wrapMode=TextureWrapMode.Clamp;map.filterMode=FilterMode.Trilinear;
                    map.name="MultiWeatherEngine / Earth weather";
                }
                front.SetFloat("_SharpenAlpha",0);
                front.SetTexture("_CloudsTex",Texture2D.blackTexture);
                // The static atmosphere cloud strip would otherwise survive clear skies.
                if(sky)sky.SetFloat("_Alpha",0);
                shown=default;next=0;
            }
            Snapshot f=app.field;
            if(running && ready){
                running=false;
                if(failure!=null){Debug.LogError("[MultiWeatherEngine] cloud map: "+failure);failed=true;Hide();return;}
                if(Match(job,f)){
                    map.SetPixels32(painter.pixels);map.Apply(true,false);
                    front.SetTexture("_CloudsTex",map);uploads++;
                    shown=job;
                }
            }
            float distance=zoom/Math.Max(1,Math.Abs(p.data.frontClouds.positionZ));
            // SFS fades its disk in at the front plane. Defer full opacity until the
            // near decks have receded so storm clouds do not bleach the entire foreground.
            float z=Math.Abs(p.data.frontClouds.positionZ)+1;
            originalAlpha=Mathf.InverseLerp(z,z*1.5f,zoom);
            appliedAlpha=originalAlpha*(.26f+.74f*Ramp(1.43f,6.1f,distance));
            // Reduce glare only while a strong cyclone fills the local sky.
            // Return to native opacity before the scaled camera takes over.
            float overlap=Ramp(3.2f,6.1f,distance)*Sky.WallFade(distance);
            if(overlap>.001f&&f.Mode==Mode.Auto&&altitude<f.Air*.66f){
                float weight=Sky.Organized(f.Column(angle).Pattern)*(1-Ramp(.28f,.66f,altitude/f.Air));
                appliedAlpha*=1-.31f*overlap*weight;
            }
            front.SetFloat("_Alpha",appliedAlpha);
            bool changed=!Match(shown,f);
            double elapsed=f.Time-shown.Time;
            if(!running && (changed || (elapsed<0 || elapsed>.65 && Time.unscaledTime>=next) && (distance>.65f||elapsed>13))){
                job=f;ready=false;running=true;
                surfaceRadius=(float)(p.Radius/(p.Radius+p.data.frontClouds.height));
                next=Time.unscaledTime+(app.compressed?.15f:.74f);
                ThreadPool.QueueUserWorkItem(Paint);
            }
            if(sky && p.HasAtmosphereVisuals && sky.GetFloat("_Alpha")!=0)sky.SetFloat("_Alpha",0);
        }
        static bool Match(Snapshot a,Snapshot b)=>a.Grid==b.Grid&&a.Key==b.Key&&a.Choice.Start==b.Choice.Start;
        void Paint(object _){
            try{painter.Render(job,surfaceRadius);}
            catch(Exception ex){failure=ex.Message;}
            finally{ready=true;}
        }
        public void Hide()
        {
            if(front){
                Texture current=front.GetTexture("_CloudsTex");
                if(current==map||current==Texture2D.blackTexture){
                    front.SetTexture("_CloudsTex",saved);front.SetFloat("_SharpenAlpha",sharpen);
                    if(Math.Abs(front.GetFloat("_Alpha")-appliedAlpha)<.0001f)front.SetFloat("_Alpha",originalAlpha);
                }
            }
            if(sky&&sky.GetFloat("_Alpha")==0)sky.SetFloat("_Alpha",opacity);
            planet=null;front=null;sky=null;saved=null;
        }
        public void Dispose(){Hide();if(map)UnityEngine.Object.Destroy(map);}

        // Background CPU rasterizer. No Unity objects or terrain queries on this thread.
        sealed class Painter
        {
            internal const int Size=1024;
            const int Area=Size*Size,N=SurfaceGrid.N,Mask=N-1;
            internal readonly Color32[] pixels=new Color32[Area];
            readonly float[] angles=new float[Area],radius=new float[Area],noise=new float[Area],density=new float[Area];
            readonly float[] cloud=new float[N],storms=new float[N],band=new float[N],eye=new float[N];
            readonly float[] energy=new float[N],sheets=new float[N],lines=new float[N];
            readonly float[] depthWeight=new float[Area],crossNoise=new float[Area],curl=new float[Area];
            readonly int[] firstPixel=new int[Size];
            readonly float[] eyeProfile=new float[513],wallProfile=new float[513];
            bool init;
            static int Index(int x,int y)=>(y&(Size-1))*Size+(x&(Size-1));
            static float Mix(float a,float b,float f)=>a+(b-a)*f;
            static float Lerp(float[] data,float a){
                int i=(int)a;
                return Mix(data[i&Mask],data[(i+1)&Mask],a-i);
            }
            void Init(){
                for(int y=0;y<Size;y++)for(int x=0;x<Size;x++){
                    int i=y*Size+x;
                    float u=(x+.5f)*(2f/Size)-1,v=(y+.5f)*(2f/Size)-1;
                    radius[i]=(float)Math.Sqrt(u*u+v*v);
                    angles[i]=(float)(Math.Atan2(v,u)*(N/(2*Math.PI)))+N;
                }
                // Periodic fractal detail at seven scales. Precompute once, then advect it.
                float weight=.33f;
                for(int step=64;step>=1;step/=2){
                    int n=Size/step;
                    for(int y=0;y<n;y++)for(int x=0;x<n;x++){
                        float a=Cell(901+n,x,y)-.5f,b=Cell(901+n,(x+1)%n,y)-.5f;
                        float c=Cell(901+n,x,(y+1)%n)-.5f,d=Cell(901+n,(x+1)%n,(y+1)%n)-.5f;
                        for(int dy=0;dy<step;dy++){
                            float f=Ramp(0,step,dy);
                            float p=Mix(a,c,f),q=Mix(b,d,f);
                            int i=(y*step+dy)*Size+x*step;
                            for(int dx=0;dx<step;dx++)noise[i+dx]+=weight*Mix(p,q,Ramp(0,step,dx));
                        }
                    }
                    weight*=.77f;
                }
                // Cache the parts of the spherical warp that are independent of time.
                for(int y=0;y<Size;y++)for(int x=0;x<Size;x++){
                    int i=y*Size+x;
                    float d=1-radius[i];
                    float k=Ramp(.04f,.27f,d);
                    depthWeight[i]=k;
                    crossNoise[i]=noise[Index(y/2,x/2)];
                    curl[i]=k*(58+205*crossNoise[i]+89*noise[Index(x/4,y/3)]);
                }
                for(int row=0;row<Size;row++){
                    int x=1;
                    while(x<Size/2 && radius[row*Size+x]>1.004f)x++;
                    firstPixel[row]=x;
                }
                for(int i=0;i<=512;i++){
                    eyeProfile[i]=Dynamics.Eye(i/512f,4);
                    wallProfile[i]=Dynamics.Wall(i/512f);
                }
                init=true;
            }
            internal void Render(Snapshot f,float surfaceRadius)
            {
                if(!init)Init();
                for(int i=0;i<N;i++){
                    var w=f.Column(i*(2*Math.PI/N));
                    var shape=CloudProfile.From(w);
                    cloud[i]=shape.Amount;
                    sheets[i]=Math.Max(shape.Layer,shape.Lens);
                    lines[i]=shape.Line;
                    storms[i]=shape.Tower;
                    energy[i]=w.Pattern.TCWeight;
                    eye[i]=w.Pattern.Eye;band[i]=w.Pattern.Wall;
                }
                double phase=f.Time/f.Period;
                float tick=(float)((phase*32)%Size);
                int shift=(int)Math.Floor(tick);
                float scroll=tick-shift;
                for(int y=1;y<Size-1;y++)
                for(int x=firstPixel[y],i=y*Size+x;x<Size-firstPixel[y];x++,i++){
                    float r=radius[i];

                    float angle=angles[i];
                    float a=noise[Index(x+37,y+shift)];
                    float b=Mix(noise[Index(x+shift,y)],noise[Index(x+shift+1,y)],scroll);
                    float noiseValue=b+.51f*noise[Index(x*2+(int)(a*57),y*2+(int)(b*51))]+.21f*noise[Index(x*5,y*5)];
                    // SFS is a 2D slice. Its physical longitudes run around the rim.
                    // Inside the disk bend the same fields into bands, keeping the rim unwarped.
                    float deep=depthWeight[i];
                    float c=Lerp(energy,angle);
                    float j=angle+curl[i]+deep*(55*a+26*b);
                    float amount=Lerp(cloud,j),storm=Lerp(storms,j);
                    // The cross-track extension has no independent weather systems.
                    // Diffuse narrow bands towards the pole instead of producing radial stripes.
                    float interior=deep*(.52f+.35f*(1-r));
                    float fill=f.Mode==Mode.Clear?0:.235f+.62f*crossNoise[i]+.34f*b;
                    amount=Mix(amount,fill,interior);
                    storm*=1-interior;
                    float stripe=1;
                    if(c>.01f){
                        float wall=Lerp(band,angle),calm=Lerp(eye,angle);
                        float lateral=Ramp(.003f,.042f,Math.Abs(surfaceRadius-r));
                        stripe=1-c*(1-lateral)*calm;
                        amount=Mix(amount,Clamp(.28f+.86f*wall),c*(1-lateral)*.48f);
                        amount=Mix(amount,fill,c*lateral);
                        storm*=1-c*lateral;
                    }
                    // A continuous deck has lower texture contrast than isolated
                    // convection. Line storms retain a narrow bright leading edge.
                    float sheet=Lerp(sheets,j)*(1-interior),line=Lerp(lines,j)*(1-interior);
                    float value=amount*(.61f+.17f*sheet)+storm*.12f+line*.13f+
                        noiseValue*(1.15f+.35f*deep)*(1-.64f*sheet-.25f*line);
                    float water=Ramp(.245f,.86f,value)*Ramp(.045f,.32f,amount);
                    float floor=(storm*.24f+sheet*amount*.38f)*(1-deep);
                    density[i]=Mix(water,1,floor)*stripe*(.75f+.17f*storm);
                }
                Swirls(f,surfaceRadius);
                for(int y=2;y<Size-2;y++)for(int x=Math.Max(2,firstPixel[y]),i=y*Size+x;x<Size-Math.Max(2,firstPixel[y]);x++,i++){
                    // Pin opacity on the flyable circumference to the same physical column.
                    // Keep fractal details in the lighting; blend to off-track detail gradually.
                    float d=density[i];
                    float separation=Math.Abs(radius[i]-surfaceRadius);
                    if(separation<.036f){
                        float amount=Lerp(cloud,angles[i]);
                        float follow=1-Ramp(.0045f,.036f,separation);
                        d=Mix(d,amount*.91f,follow);
                    }
                    if(d<.003f){pixels[i]=default;continue;}
                    float diff=density[i]-density[i+Size*2-2];
                    float shade=Clamp(.41f+.29f*d+.69f*diff+.47f*noise[i]);
                    pixels[i]=new Color32((byte)(127+128*shade),(byte)(153+102*shade),(byte)(182+73*shade),(byte)(Clamp(d)*255));
                }
            }
            void Swirls(Snapshot f,float surfaceRadius){
                // Use the actual storm trajectory even at longitude zero or in overlap.
                var world=f.Choice.World?.Until(f.Time);
                if(world==null)return;
                foreach(var body in world.Items){
                    bool tropical=body.Broad==Large.Typhoon;
                    if(!tropical&&(!body.Big||body.Pair==null))continue;
                    double centre=body.Project(f.Time-world.Time,out float depth)/world.Radius;
                    float strength=Clamp(Math.Min(body.Weight((float)(f.Time-world.Time)),tropical?f.Column(centre).Pattern.TCWeight:f.Column(centre).Cover));
                    if(strength<.01f)continue;
                    float scale=(float)(body.Radius/world.Radius)*surfaceRadius;
                    float u=(float)Math.Cos(centre),v=(float)Math.Sin(centre);
                    float cx=(u*surfaceRadius+1)*(Size*.5f),cy=(v*surfaceRadius+1)*(Size*.5f);
                    float rad=Size*.5f*scale;
                    float origin=N+(float)(Math.Atan2(v,u)*N/(2*Math.PI));
                    float arc=(float)(2*Math.PI/N)*surfaceRadius/scale;
                    float spin=(float)((f.Time*.014)%(4*Math.PI));
                    float organized=tropical?Ramp(2,4,body.Grade):0;
                    int xmin=Math.Max(2,(int)(cx-rad)),xmax=Math.Min(Size-2,(int)(cx+rad+1));
                    int ymin=Math.Max(2,(int)(cy-rad)),ymax=Math.Min(Size-2,(int)(cy+rad+1));
                    for(int y=ymin;y<ymax;y++)for(int x=xmin;x<xmax;x++){
                        int px=y*Size+x;
                        if(radius[px]>1)continue;
                        // Cached longitude is already an arc coordinate. Wrap once
                        // at the seam and convert to units of the system radius.
                        float delta=origin-angles[px];
                        if(delta>N/2)delta-=N;
                        else if(delta< -N/2)delta+=N;
                        float tangent=delta*arc,cross=(radius[px]-surfaceRadius)/scale-depth/body.Radius;
                        float r=(float)Math.Sqrt(tangent*tangent+cross*cross*1.46f);
                        if(r>=1)continue;
                        float direction=(float)Math.Atan2(cross*1.21f,tangent);
                        float theta=direction*2-17.6f*r+spin;
                        float grain=noise[px]+.48f*noise[Index(x*3,y*3)];
                        float value=.5f+.5f*(float)Math.Sin(theta+grain*3.1f);
                        float secondary=.5f+.5f*(float)Math.Sin(1.5f*theta-grain*2);
                        float eyeFade=1-organized*Lerp(eyeProfile,r*512);
                        float wall=Lerp(wallProfile,r*512);
                        float core=(1-Ramp(.17f,.34f,r))*(.62f+.14f*value)+.34f*wall;
                        float arms=Clamp(.056f+.74f*value*value+.23f*secondary)*(1-Ramp(.39f,.98f,r))*Ramp(.12f,.31f,r);
                        float op=Clamp((core+arms+grain*(.52f+.91f*r))*(.60f+.068f*body.Grade))*eyeFade;
                        float mix=strength*(1-Ramp(.6f,1,r));
                        if(!tropical)mix*=.68f*(float)Math.Sin(Math.PI*body.Pair.Progress(f.Time-world.Time));
                        density[px]=Mix(density[px],op*.87f,mix);
                    }
                }
            }
        }
    }
}




