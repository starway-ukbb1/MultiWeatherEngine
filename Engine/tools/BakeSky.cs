// Offline cloud volume baker. From project root, compile with the .NET Framework csc
// /optimize+ /r:System.Drawing.dll tools/BakeSky.cs and run BakeSky.exe.
using System;
using System.IO;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

class BakeSky {
    const int W=2048,H=1024;
    static readonly int[] rgba=new int[W*H];
    static readonly float[] lattice=new float[128*128*128];
    static float Sat(float x) {return x>1?1:x<0?0:x;}
    static float S(float x) {x=Sat(x);return x*x*(3-2*x);}
    static float L(float a,float b,float f) {return a+(b-a)*f;}
    static float N(float x,float y,float z) {
        x+=1024; y+=1024; z+=1024;
        int i=(int)x,j=(int)y,k=(int)z;
        float a=S(x-i),b=S(y-j),c=S(z-k);
        int x0=i&127,x1=(i+1)&127,y0=(j&127)<<7,y1=((j+1)&127)<<7,z0=(k&127)<<14,z1=((k+1)&127)<<14;
        var r=lattice;
        return L(L(L(r[z0+y0+x0],r[z0+y0+x1],a),L(r[z0+y1+x0],r[z0+y1+x1],a),b),
                 L(L(r[z1+y0+x0],r[z1+y0+x1],a),L(r[z1+y1+x0],r[z1+y1+x1],a),b),c);
    }
    static float F(float x,float y,float z,int oct) {
        float a=.55f,v=0;
        for(int k=0;k<oct;k++) {
            v+=a*N(x,y,z);
            float t=x*1.68f+y*1.14f;
            y=y*1.68f-x*1.14f; x=t; z=z*2.03f+1.52f;
            a*=.53f;
        }
        return v;
    }
    struct Puff {public float x,y,z,r;}
    static void Pixel(int x,int y,float r,float g,float b,float a) {
        rgba[y*W+x]=((int)(Sat(a)*255+.5f)<<24)|((int)(Sat(r)*255)<<16)|((int)(Sat(g)*255)<<8)|(int)(Sat(b)*255);
    }
    static void Cloud(int id, Random rand) {
        int ox=(id&1)*1024, oy=(id/2)*256;
        var p=new Puff[27];
        for(int i=0;i<p.Length;i++) {
            float x=(float)(i/26.0*3.26-1.63);
            float mound=(float)Math.Exp(-Math.Pow((x+id*.28-.64)*1.6,2));
            float r=(.10f+.06f*(float)rand.NextDouble()+mound*(id%2==0?.24f:.123f))*(.75f+.3f*(float)rand.NextDouble());
            if(i==0||i==26)r=.07f;
            p[i]=new Puff{x=x,y=.78f-r*(.52f+.55f*(float)rand.NextDouble()),z=(float)rand.NextDouble()*.24f-.12f,r=r};
        }
        const int D=58;
        float[] density=new float[D*256*1024];
        Parallel.For(0,D,new ParallelOptions{MaxDegreeOfParallelism=6},delegate(int d) {
            float z=(d-D/2)*.019f;
            for(int j=0;j<256;j++) for(int i=0;i<1024;i++) {
                float x=(i-512)/256f,y=j/256f;
                float edge=2;
                for(int k=Math.Max(0,(int)((x+1.63f)*8)-6);k<=Math.Min(26,(int)((x+1.63f)*8)+6);k++) {
                    Puff b=p[k];
                    float u=x-b.x,v=y-b.y,w=z-b.z;
                    float delta=u*u+v*v+w*w;
                    if(delta<(b.r+.19f)*(b.r+.19f)) {
                        float q=(float)Math.Sqrt(delta)-b.r;
                        float h=Math.Max(.06f-Math.Abs(edge-q),0);
                        edge=Math.Min(edge,q)-h*h/.24f;
                    }
                }
                if(edge>.15f)continue;
                float cloud=F(x*6.2f+id*9,y*6.6f,z*6.6f,6);
                float value=.02f-edge+.26f*cloud;
                value=Math.Min(value,.847f-y+cloud*.11f);
                density[(d*256+j)*1024+i]=S(value*14);
            }
        });
        Parallel.For(0,256,delegate(int y){
            for(int x=0;x<1024;x++) {
                float shade=0,T=1;
                for(int d=0;d<D && T>.008f;d++) {
                    float a=density[(d*256+y)*1024+x]*.27f;
                    if(a<.001f)continue;
                    float tau=0;
                    for(int k=1;k<=13;k++) {
                        int sy=y-6*k,sx=x-4*k,sz=d-k;
                        if(sx<0||sy<0||sz<0)break;
                        tau+=density[(sz*256+sy)*1024+sx];
                    }
                    float sunlight=(float)Math.Exp(-tau*.32f);
                    float light=.51f+.24f*(1-S((y-60)/164f))+.44f*sunlight;
                    shade+=T*a*light; T*=1-a;
                }
                float f=T>=.9999f?1:Sat(shade/(1-T));
                float fade=S(y/18f)*S((255-y)/18f)*S(x/60f)*S((1023-x)/60f);
                Pixel(ox+x,oy+y,f,f*.93f+.07f,f*.74f+.26f,(1-T)*fade);
            }
        });
    }
    static void Main() {
        Random rand=new Random(379);
        for(int i=0;i<lattice.Length;i++) lattice[i]=(float)rand.NextDouble()*2-1;
        for(int i=0;i<6;i++) Cloud(i,rand);
        for(int i=0;i<1024;i++)for(int j=0;j<256;j++) {
            float x=i/512f-1,y=j/128f-1;
            float u=y+x*.31f+.25f*F(x*3,y*2,1,4);
            float v=.4f+F(x*3,u*12,11,6);
            Pixel(i,768+j,1,1,1,S(v)*S(1-x*x-u*u)*S((1-y*y)*5));
            if(i<512) {
                float q=x*2+1;
                float b=F(q*3,y*2,5,6);
                Pixel(1024+i,768+j,1,1,1,S(1-q*q-y*y)*Sat(.62f+b*.77f));
            }
            if(i<256) {
                float r=(i-127.5f)/126f,rr=r*r+y*y;
                Pixel(1536+i,768+j,1,1,1,(float)Math.Exp(-rr*5)*S(2-2*rr));
            }
            if(i<64 && j<64) {
                float sx=(i-31.5f)/30,sy=(j-31.5f)/30;
                Pixel(1792+i,768+j,1,1,1,S(1.6f-2*sx*sx-2*sy*sy));
                Pixel(1920+i,768+j,1,1,1,1);
            }
            if(i<32) {
                float m=(i-15.5f)/14;
                Pixel(1860+i,768+j,1,1,1,S(1-m*m)*S((1-y)*10)*S((y+1)*.55f));
            }
        }
        Directory.CreateDirectory("assets");
        using(var b=new Bitmap(W,H,PixelFormat.Format32bppArgb)){
            var bd=b.LockBits(new Rectangle(0,0,W,H),ImageLockMode.WriteOnly,b.PixelFormat);
            Marshal.Copy(rgba,0,bd.Scan0,rgba.Length);
            b.UnlockBits(bd);
            b.Save("assets/sky.png",ImageFormat.Png);
        }
    }
}

