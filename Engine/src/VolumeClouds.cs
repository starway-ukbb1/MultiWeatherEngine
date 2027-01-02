using System;
using UnityEngine;
using static MultiWeatherEngine.Forecast;

namespace MultiWeatherEngine
{
    // Back-to-front slicing of prelit 3-D density fields. Depth is projected
    // into a thin slab behind SFS terrain. Local dimensions are in view heights.
    sealed class VolumeClouds : IDisposable
    {
        internal const int Cumulus=0,Sheet=1,Turret=2,Funnel=3,Shaft=4,Roll=5,Lens=6,Drift=7;
        readonly Texture2D grid;
        readonly SkyBatch mesh;
        int budget;
        float aspect,clock;
        internal int Slices=>mesh.Count;
        internal VolumeClouds(Shader shader){
            grid=SkyBatch.LoadAtlas("MultiWeatherEngine.volumes");
            mesh=new SkyBatch(grid,shader,6200,3001);
        }
        public void Dispose(){mesh.Dispose();UnityEngine.Object.Destroy(grid);}
        internal void Begin(float ratio,int quality,double time){
            mesh.Begin();aspect=ratio;budget=quality;
            clock=(float)(time%(Math.PI*200));
        }
        internal void Draw(Camera camera,Quaternion rotation)=>mesh.Draw(camera,12,rotation);
        static int SliceIndex(int i,int count)=>(2*i+1)*8/count;
        static Color C(Color color,float alpha){color.a=Clamp(alpha);return color;}
        internal void Puff(int type,float x,float y,float width,float height,float tilt,float opacity,
            Color bottom,Color top,float key){
            if(opacity<.017f||height<.00055f||width<.00055f||Math.Abs(x)>aspect*.58f+width*.6f||
               Math.Abs(y)>.6f+height*.61f)return;
            int count=budget==0?4:budget==1?8:16;
            if(width<.055f||opacity<.13f)count=4;
            if(width>1.8f&&height>1.1f)count=4;
            float weight=Math.Min(1,opacity*10/count);
            var a=C(bottom,weight);var b=C(top,weight);
            float skew=Mathf.Sin(clock*.21f+key*6.28f)*.072f;
            float zExtent=Math.Min(.036f,width*.07f);
            for(int i=0;i<count;i++){
                int k=SliceIndex(i,count);
                float t=(7.5f-k)/8;
                float cx=x+t*width*skew,cy=y+t*height*.044f;
                mesh.Slice(type,k,cx-tilt*.5f,cx+tilt*.5f,cy-height*.5f,cy+height*.5f,
                    width*.5f,width*.5f,0,1,(1+t)*zExtent,a,b);
            }
        }

        // Integrate each curved column as contiguous frusta. Top and bottom
        // vertices are shared analytically, including the wall-cloud contact.
        internal void Column(bool down,float axis,float y0,float y1,float wide,float tip,
            FunnelType form,float power,float phase,float pixel){
            if(y1<-.6f||y0>.6f||y1<=y0||power<.01f)return;
            bool multi=!down&&form==FunnelType.Multiple;
            bool rope=form==FunnelType.Rope||form==FunnelType.Land||form==FunnelType.Water;
            int count=budget==0?6:budget==1?10:16;
            int segments=budget==0?12:budget==1?20:28;
            float height=y1-y0;
            float start=Clamp((-.62f-y0)/height),end=Clamp((.62f-y0)/height);
            if(end<=start)return;
            Color low=down?new Color(.91f,.96f,1f):form==FunnelType.Water?
                new Color(.84f,.91f,.96f):new Color(.71f,.76f,.80f);
            Color high=down?new Color(.73f,.79f,.87f):new Color(.58f,.65f,.74f);
            float wave=Mathf.Sin(phase*1.3f);
            for(int i=0;i<count;i++){
                int k=SliceIndex(i,count);
                float z=(7.5f-k)/8,depth=(1+z)*Math.Min(.023f,wide*.09f);
                for(int m=0;m<(multi?4:1);m++){
                    float prevX=0,prevR=0,prevF=0;
                    Color prevColor=default;
                    for(int j=0;j<=segments;j++){
                        float f=start+(end-start)*j/segments;
                        float pulse=Mathf.Sin(f*(down?12:19)+phase*(down?4:-3)+z*2.5f);
                        float taper=down?.83f+.32f*f*f+.95f*(1-Ramp(0,.31f,f)):
                            form==FunnelType.Wedge?1.08f+.55f*f:
                            form==FunnelType.Column?.76f+.18f*f*f:
                            rope?.49f+.37f*f*f:.53f+1.45f*f*f;
                        float radius=wide*taper*(1+.072f*pulse);
                        float cx=axis+tip*f+wide*(.055f*pulse+.13f*z*wave)*(1-f)*f*4;
                        if(!down){
                            cx+=wide*(rope?.42f:.075f)*Mathf.Sin(phase+5*f)*f*(1-f)*3;
                            radius+=wide*.51f*Ramp(.76f,1,f);
                        }
                        if(m>0){
                            cx+=wide*(.84f-.61f*f)*Mathf.Sin(phase*2.5f+m*2.0944f+f*2);
                            radius*=.34f;
                        }
                        float density=power*(down?1.25f*(1-Ramp(.64f,1,f)):multi&&m==0?.13f:.92f)*(1+.16f*pulse)*14/count;
                        // Blend the flared lip into the interior of its wall cloud.
                        if(!down)density=Math.Min(1,density)*(1-Ramp(.84f,1,f));
                        Color tint=C(Color.Lerp(low,high,f),density);
                        radius=Math.Max(radius,pixel*1.6f);
                        if(j>0)mesh.Slice(down?Shaft:Funnel,k,prevX,cx,y0+prevF*height,y0+f*height,
                            prevR,radius,prevF,f,depth,prevColor,tint);
                        prevX=cx;prevR=radius;prevF=f;prevColor=tint;
                    }
                }
            }
        }
    }
}
