using System;
using UnityEngine;
using static MultiWeatherEngine.Forecast;

namespace MultiWeatherEngine
{
    // Each shell is fixed in metres. Two interleaved generations advect for
    // at most half a cell before fading, so loading needs no particle history.
    sealed class CloudBelts : IDisposable
    {
        readonly SkyBatch batch;
        internal CloudBelts(Texture2D atlas){batch=new SkyBatch(atlas,Shader.Find("Sprites/Default"),2000,3990);}
        public void Dispose()=>batch.Dispose();
        internal void Hide()=>batch.Hide();
        static Color RGB(int v)=>new Color((v>>16)/255f,((v>>8)&255)/255f,(v&255)/255f);
        internal static Color Light(Climate c)=>RGB(c==Climate.Saturn?0xfff3c8:c==Climate.Uranus?0xcaffff:
            c==Climate.Neptune?0xccedff:c==Climate.Titan?0xffdda2:c==Climate.Arid?0xffe6d3:0xffebd3);
        internal static Color Dark(Climate c)=>RGB(c==Climate.Saturn?0x996239:c==Climate.Uranus?0x3698ae:
            c==Climate.Neptune?0x13296c:c==Climate.Giant?0x963f27:c==Climate.Titan?0x99431b:0xb96c36);

        internal void Draw(Snapshot f,Camera cam,double a,float h,float zoom){
            if(!cam){Hide();return;}
            batch.Begin();
            Climate c=f.Zone;
            bool gas=c.Giant();
            double radius=f.Grid.Radius,ring=Math.PI*2*radius;
            float span=Mathf.Max(1,2*zoom*Mathf.Tan(cam.fieldOfView*Mathf.Deg2Rad*.5f));
            float strength=c==Climate.Uranus?.59f:c==Climate.Neptune?1.18f:1;
            float deck=f.Air*Atmospheres.Deck(c);
            double east=.25-a/(2*Math.PI);
            Color light=Light(c),dark=Dark(c);
            float orbital=Ramp(.16f,.76f,(float)(span/radius))*(1-Ramp(12,28,(float)(span/radius)));
            if(orbital>0){
                const int sectors=112;
                for(int i=0;i<sectors;i++){
                    double angle=i*(2*Math.PI/sectors);
                    Weather w=f.AtLayer(angle,deck);
                    float speed=Ramp(0,gas?350:90,Mathf.Abs(w.Wind));
                    float power=orbital*strength*Mathf.Clamp01(w.Cover+.82f*w.Dust);
                    if(power<.012f)continue;
                    float r=(float)radius/span;
                    float half=r*(.073f+.045f*speed);
                    float t=(float)(a-angle);
                    Vector2 up=new Vector2(Mathf.Sin(t),Mathf.Cos(t)),axis=new Vector2(up.y,-up.x);
                    Vector2 originPoint=Vector2.down*((float)radius+h)/span;
                    Color highlight=Color.Lerp(light,dark,w.Dust);
                    for(int b=0;b<(gas?6:1);b++){
                        float noise=Cell(f.Seed+b,i,42);
                        float curl=.032f*Mathf.Sin((float)(angle*(4+b)+f.Time*.00021)+b*7)+.021f*Mathf.Sin(9*t-9*(float)a+b);
                        float patch=gas?Ramp(.31f,.87f,.37f*noise+.24f*(1+Mathf.Sin((float)(angle*7)+b*2))+.25f*speed+.15f*w.Storm):1;
                        float offset=gas?(-.083f-.135f*b+.057f*noise+curl)*r:deck/span;
                        Vector2 center=originPoint+up*(r+offset)+axis*(gas?half*.18f*b*Mathf.Sin(3*t-3*(float)a+1.3f*b):0);
                        Color shade=dark;
                        shade.a=power*patch*(.14f+.16f*w.Storm+.07f*noise);
                        batch.Brush(SkyBatch.Mist,center,axis*half,.46f,shade);
                        highlight.a=power*patch*(.14f+.42f*noise+.09f*w.Storm);
                        batch.Brush(SkyBatch.Veil,center+up*half*.21f,axis*half,.31f,highlight);
                        if(gas&&b==0&&w.Storm>.1f){
                            shade.a=power*w.Storm*1.5f;
                            batch.Brush(SkyBatch.Mist,center,axis*half*1.16f,.59f,shade);
                            highlight.a=power*w.Storm*1.25f;
                            batch.Brush(3,center+axis*half*.44f+up*half*.27f,axis*half*.62f,.4f,highlight);
                        }
                    }
                }
            }
            int level=0;
            for(float size=160;size<radius*.39;size*=3.4f,level++){
                float lod=(1-orbital)*Ramp(.045f,.16f,size/span)*(1-Ramp(.44f,1.45f,size/span));
                if(lod<.001f)continue;
                int n=(int)Math.Round(ring/size);
                float dx=(float)(ring/n);
                int reach=Math.Min(n/2,2+(int)Math.Ceiling(.63*cam.aspect*span/dx));
                int origin=(int)Math.Floor(east*n);
                double life=dx/(gas?640:160);
                double clock=f.Time/life;
                int steps=gas?6:3;
                for(int row=0;row<steps;row++){
                    float altitude=gas?(row-1.5f)*Mathf.Min(dx,deck*2)*.35f:deck*(.52f+row*.54f);
                    if(gas&&altitude>deck*1.7f)altitude=deck*(1+(row-4)*.22f);
                    if(gas&&row==5)altitude=deck;
                    for(int j=-reach;j<=reach;j++){
                        int index=origin+j;
                        int key=((index%n)+n)%n;
                        double angle=Math.PI*.5-index*(2*Math.PI/n);
                        var weather=f.AtLayer(angle,Mathf.Max(0,altitude));
                        f.Grid.At(angle,out float ground);
                        float cloud=Mathf.Clamp01(weather.Cover+weather.Dust*.84f);
                        float storm=weather.Storm;
                        float wind=weather.Wind;
                        float detail=gas?.41f+.6f*cloud:cloud;
                        float jet=Ramp(5,gas?290:85,Mathf.Abs(wind));
                        int seed=unchecked(f.Seed+7919*row+level*311);
                        for(int pass=0;pass<2;pass++){
                            double birth=Math.Floor(clock)-pass;
                            float age=(float)(clock-birth-1);
                            float fade=1-Ramp(0,1,Math.Abs(age));
                            float k=Cell(seed,key,unchecked((int)(long)birth)),q=Cell(seed+5,key,unchecked((int)(long)birth));
                            float alpha=lod*fade*strength*detail*(.18f+.46f*k+.21f*storm);
                            if(alpha<.009f)continue;
                            double delta=a-angle+(wind*age*life+(q-.5)*dx*.45)/radius;
                            float sin=(float)Math.Sin(delta),cos=(float)Math.Cos(delta);
                            float depth=gas?Mathf.Min(dx,deck*2.2f):Mathf.Min(dx,deck);
                            float y=ground+altitude+depth*(k-.5f)*.26f;
                            float x=(float)(sin*(radius+y)/span);
                            float v=(float)((cos*y-2*radius*Math.Pow(Math.Sin(delta*.5),2)-h)/span);
                            if(Mathf.Abs(v)>.55f+.42f*dx/span)continue;
                            Vector2 center=new Vector2(x,v),axis=new Vector2(cos,-sin),up=new Vector2(sin,cos);
                            float width=dx/span*(.64f+.47f*q+.5f*jet);
                            float thick=Math.Min(depth/span*(.14f+.13f*k+.13f*storm),width*.38f);
                            Color shadow=dark;
                            shadow.a=alpha*(gas?.78f:.32f);
                            batch.Brush(SkyBatch.Mist,center-up*thick*.23f,axis*width,thick/width,shadow);
                            Color tint=Color.Lerp(light,dark,weather.Dust*.81f);
                            tint.a=alpha;
                            batch.Brush(gas&&storm<.35f||c==Climate.Hot?SkyBatch.Veil:(int)(5.99f*q),
                                center,axis*width,thick/width,tint);
                            if(gas&&storm>.05f){
                                shadow.a=alpha*storm*(c==Climate.Neptune?1.5f:.59f);
                                batch.Brush(SkyBatch.Mist,center,axis*thick*1.6f,.47f,shadow);
                                tint.a=alpha*storm*1.4f;
                                batch.Brush(3,center+up*thick*.57f+axis*thick*.4f,axis*thick*1.5f,.35f,tint);
                            }
                        }
                    }
                }
            }
            batch.Draw(cam,-.6f,Quaternion.Euler(0,0,(float)(a*Mathf.Rad2Deg)-90));
        }
    }
}
