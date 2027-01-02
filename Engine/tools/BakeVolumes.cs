// Offline cloud volume baker. From project root, compile with the .NET Framework csc
// /optimize+ /r:System.Drawing.dll tools/BakeVolumes.cs and run BakeVolumes.exe.
using System;
using System.IO;
using System.Threading.Tasks;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

class BakeVolumes {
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

    static void Pixel(int x,int y,float r,float g,float b,float a) {
        rgba[y*W+x]=((int)(Sat(a)*255+.5f)<<24)|((int)(Sat(r)*255)<<16)|((int)(Sat(g)*255)<<8)|(int)(Sat(b)*255);
    }
    // 8 scalar fields, each 128 x 128 x 16. Each tile stores ONE depth plane.
    // No view integration here. Lighting transports through the density grid.
    const int M=128,D=16;
    static float[] v=new float[M*M*D];
    static int At(int i,int j,int k){return (k*M+j)*M+i;}
    static float Sphere(float x,float y,float z){return (float)Math.Sqrt(x*x+y*y+z*z);}
    static float Density(int style,float x,float y,float z){
        float t=(y+1)*.5f;
        float n=F(3*x+23,3*y+style*7,2*z,5);
        float r=Sphere(x,0,z);
        float w=1-S((r-.69f)*3.3f);
        float border=S((1-Math.Abs(x))*10)*S((1-Math.Abs(z))*7);
        float b=border*S((.94f-Math.Abs(y))*3.6f)*S((.94f-r)*3.8f);
        if(style==3){
            double angle=Math.Atan2(z,x);
            float spiral=(float)Math.Sin(angle*4+t*13+2*n);
            float turbulent=F(5*x+23,1.7f*y+10,4*z+1,5);
            return border*S((.68f-r+.26f*turbulent+.058f*spiral)*4)*Sat(.76f+.29f*turbulent+.13f*spiral);
        }
        if(style==4){
            float streak=F(11*x+8,t*2,5*z,5);
            float edge=.52f+.25f*t*t+.065f*n;
            return border*S((edge-r+.26f*streak)*3.4f)*Sat(.58f+.53f*streak+.2f*n);
        }
        if(style==5){
            float ring=Sphere((r-.63f)*3.25f,y*1.1f,0);
            return b*S((1-ring+.51f*n)*1.65f);
        }
        if(style==6)return b*S((1-Sphere(x,y,z)+.3f*n)*1.45f);
        if(style==7)return b*w*S((.89f-r+.31f*n)*2)*S((.96f-t+.35f*n)*2.3f);
        if(style==1)return b*S((.88f-Math.Abs(y)+.28f*n)*2.3f)*S((1-r)*2.6f);
        float highest=-2;
        for(int u=-3;u<=3;u++){
            float cx=.216f*u;
            float h=(float)Math.Cos(u*.83f+style*1.44f);
            float size=.31f+.083f*h+.08f*(1-Math.Abs(cx));
            float cy=-.17f+.13f*h;
            float cz=.15f*(float)Math.Sin(u*5.61f);
            float d=Sphere(x-cx,(y-cy)*.72f,(z-cz)*.56f);
            highest=Math.Max(highest,size-d);
        }
        if(style==2)highest=Math.Max(highest,.58f-Sphere(x*1.45f,y-.19f,z*.76f));
        return b*S((highest+.2f*n+.103f)*5.4f)*S((y+.79f+.13f*n)*3.4f);
    }
    static void Main(){
        var rand=new Random(714);
        for(int i=0;i<lattice.Length;i++)lattice[i]=(float)rand.NextDouble()*2-1;
        var opts=new ParallelOptions{MaxDegreeOfParallelism=4};
        for(int s=0;s<8;s++){
            Parallel.For(0,D,opts,k=>{
                for(int j=0;j<M;j++)for(int i=0;i<M;i++)
                    v[At(i,j,k)]=Density(s,(i-63.5f)/61,(j-63.5f)/61,(k-7.5f)/8);
            });
            Parallel.For(0,D,opts,k=>{
                for(int j=0;j<M;j++)for(int i=0;i<M;i++){
                    float density=v[At(i,j,k)],tau=0;
                    for(int p=1;p<=15;p++){
                        int x=i-3*p,y=j+4*p,z=k+p/3;
                        if(x<0||y>=M||z>=D)break;
                        tau+=v[At(x,y,z)]*.227f;
                    }
                    float light=.39f+.58f*(float)Math.Exp(-tau)+.035f*k/D;
                    if(s==3)light=.24f+.54f*(float)Math.Exp(-tau)+.22f*(1-i/(float)M);
                    if(s==4)light=.54f+.44f*(float)Math.Exp(-tau);
                    float optical=density*(s==3?.54f:s==4?.58f:.32f);
                    Pixel(k*M+i,s*M+M-1-j,light,light*.97f+.025f,.88f*light+.115f,1-(float)Math.Exp(-optical));
                }
            });
        }
        using(var img=new Bitmap(W,H,PixelFormat.Format32bppArgb)){
            var data=img.LockBits(new Rectangle(0,0,W,H),ImageLockMode.WriteOnly,PixelFormat.Format32bppArgb);
            Marshal.Copy(rgba,0,data.Scan0,rgba.Length);img.UnlockBits(data);
            img.Save("assets/volumes.png",ImageFormat.Png);
        }
    }
}

