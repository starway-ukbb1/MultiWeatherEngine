using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace MultiWeatherEngine
{
    // One shared atlas and one mesh per depth plane. Positions are expressed in view heights.
    internal sealed class SkyBatch : IDisposable
    {
        readonly Vector3[] vertices;
        readonly Vector2[] uv;
        readonly Color32[] colors;
        readonly int[] indices;
        readonly Mesh mesh;
        readonly Material material;
        Camera attached;
        CommandBuffer overlay;
        readonly Rect[] tiles;
        int count;
        public int Count => count/4;
        internal static Texture2D LoadAtlas(string resource="MultiWeatherEngine.sky")
        {
            using(var stream=typeof(SkyBatch).Assembly.GetManifestResourceStream(resource))
            {
                if (stream==null) throw new InvalidDataException("Missing sky atlas");
                var data=new byte[stream.Length];
                int n=0;
                while(n<data.Length)
                {
                    int read=stream.Read(data,n,data.Length-n);
                    if(read<=0) throw new EndOfStreamException();
                    n+=read;
                }
                var texture=new Texture2D(2,2,TextureFormat.RGBA32,true);
                if (!texture.LoadImage(data,true))
                {
                    Object.Destroy(texture);
                    throw new InvalidDataException("Invalid sky atlas");
                }
                texture.name=resource; texture.wrapMode=TextureWrapMode.Clamp;
                texture.filterMode=FilterMode.Bilinear;
                return texture;
            }
        }
        static Rect UV(int x,int y,int w,int h) =>
            new Rect((x+2)/2048f,1-(y+h-2)/1024f,(w-4)/2048f,(h-4)/1024f);
        public const int Veil=6, Mist=7, Halo=8, Flake=9, Drop=10, Solid=11;
        public SkyBatch(Texture2D atlas,Shader shader,int capacity,int queue)
        {
            material=new Material(shader){ mainTexture=atlas,renderQueue=queue, name="MultiWeatherEngine "+queue };
            mesh=new Mesh { name=material.name }; mesh.MarkDynamic();
            vertices=new Vector3[capacity*4]; colors=new Color32[capacity*4]; uv=new Vector2[capacity*4];
            indices=new int[capacity*6];
            for (int i=0;i<capacity;i++)
            {
                int k=i*6, j=i*4;
                indices[k]=j; indices[k+1]=j+1; indices[k+2]=j+2;
                indices[k+3]=j+2; indices[k+4]=j+3; indices[k+5]=j;
            }
            tiles=new Rect[12];
            for(int i=0;i<6;i++) tiles[i]=UV(i%2*1024,i/2*256,1024,256);
            tiles[Veil]=UV(0,768,1024,256); tiles[Mist]=UV(1024,768,512,256);
            tiles[Halo]=UV(1536,768,256,256); tiles[Flake]=UV(1792,768,64,64);
            tiles[Drop]=UV(1860,768,32,256); tiles[Solid]=UV(1948,796,8,8);
        }
        public void Begin() { count=0; overlay?.Clear(); }
        public void Hide()
        {
            if(attached && overlay!=null)attached.RemoveCommandBuffer(CameraEvent.BeforeImageEffects,overlay);
            attached=null;
        }
        public void Composite(Camera camera, Matrix4x4 matrix)
        {
            if(overlay==null)overlay=new CommandBuffer{name="MultiWeatherEngine cloud composite"};
            else overlay.Clear();
            if(attached!=camera)
            {
                Hide();attached=camera;
                camera.AddCommandBuffer(CameraEvent.BeforeImageEffects,overlay);
            }
            if(count==0)return;
            // Terrain, buildings and water write artificial depths. Preserve that buffer.
            overlay.SetRenderTarget(BuiltinRenderTextureType.CameraTarget,BuiltinRenderTextureType.None);
            overlay.DrawMesh(mesh,matrix,material,0,0);
            overlay.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
        }
        void Paint(int tile,Color32 bottom,Color32 top)
        {
            int n=count; Rect r=tiles[tile];
            uv[n]=new Vector2(r.xMin,r.yMin); uv[n+1]=new Vector2(r.xMin,r.yMax);
            uv[n+2]=new Vector2(r.xMax,r.yMax); uv[n+3]=new Vector2(r.xMax,r.yMin);
            colors[n]=colors[n+3]=bottom; colors[n+1]=colors[n+2]=top;
            count+=4;
        }
        public void Quad(int tile,float x,float y,float width,float height,Color bottom,Color top)
        {
            if(count>=vertices.Length || (top.a<.003f && bottom.a<.003f))return;
            float l=x-width*.5f,r=x+width*.5f,b=y-height*.5f,t=y+height*.5f;
            vertices[count]=new Vector3(l,b); vertices[count+1]=new Vector3(l,t);
            vertices[count+2]=new Vector3(r,t); vertices[count+3]=new Vector3(r,b);
            Paint(tile,bottom,top);
        }
        // One back-to-front plane of a density volume. Mesh is batched; no
        // per-slice Unity objects, texture uploads or material switches.
        public void Slice(int type,int k,float x0,float x1,float y0,float y1,float r0,float r1,
            float v0,float v1,float z,Color bottom,Color top){
            if(count>=vertices.Length || y1<-.61f || y0>.61f)return;
            float l=(k*128+4)/2048f,r=l+120/2048f;
            float start=1-(type*128+124)/1024f;
            float lo=start+v0*(120/1024f),hi=start+v1*(120/1024f);
            int i=count;
            vertices[i]=new Vector3(x0-r0,y0,z);vertices[i+1]=new Vector3(x1-r1,y1,z);
            vertices[i+2]=new Vector3(x1+r1,y1,z);vertices[i+3]=new Vector3(x0+r0,y0,z);
            uv[i]=new Vector2(l,lo);uv[i+1]=new Vector2(l,hi);uv[i+2]=new Vector2(r,hi);uv[i+3]=new Vector2(r,lo);
            colors[i]=colors[i+3]=bottom;colors[i+1]=colors[i+2]=top;
            count+=4;
        }
        public void Stamp(int tile,float x,float y,float w,float h,Color color)=>Quad(tile,x,y,w,h,color,color);
        static readonly Vector2[] rays=Rays();
        static Vector2[] Rays(){
            var a=new Vector2[33];
            for(int i=0;i<32;i++){
                float t=i*Mathf.PI/16;
                a[i]=new Vector2(Mathf.Cos(t),Mathf.Sin(t));
            }
            a[32]=a[0];
            return a;
        }
        // A 2D path in the flight plane. The vertical scale accounts for a
        // shallower spray layer without leaving a clear stripe above the pilot.
        public void OpticalRing(float inner,float outer,float stretch,Color32 a,Color32 b){
            if(count+128>vertices.Length || (a.a==0&&b.a==0))return;
            Vector2 from=new Vector2(1,0);
            for(int k=1;k<=32;k++){
                Vector2 to=rays[k];to.y*=stretch;
                int i=count;
                vertices[i]=from*inner;vertices[i+1]=to*inner;
                vertices[i+2]=to*outer;vertices[i+3]=from*outer;
                Paint(Solid,a,b);
                colors[i+1]=a;colors[i+3]=b;
                from=to;
            }
        }
        public void Section(float x0,float x1,float y,float a,float b,Color bottom,Color top)
        {
            if(count>=vertices.Length)return;
            vertices[count]=new Vector3(x0,y-a);vertices[count+1]=new Vector3(x0,y+a);
            vertices[count+2]=new Vector3(x1,y+b);vertices[count+3]=new Vector3(x1,y-b);
            Paint(Solid,bottom,top);
        }
        public void Brush(int tile,Vector2 center,Vector2 halfAxis,float ratio,Color color)
        {
            if(count>=vertices.Length || color.a<.003f)return;
            Vector2 up=new Vector2(-halfAxis.y,halfAxis.x)*ratio;
            vertices[count]=center-halfAxis-up;vertices[count+1]=center-halfAxis+up;
            vertices[count+2]=center+halfAxis+up;vertices[count+3]=center+halfAxis-up;
            Paint(tile,color,color);
        }
        public void Line(int tile,float x,float y,float dx,float dy,float width,Color color)
        {
            if(count>=vertices.Length || color.a<.003f)return;
            float f=.5f*width/Mathf.Sqrt(dx*dx+dy*dy+1e-12f);
            float a=-dy*f,b=dx*f;
            vertices[count]=new Vector3(x-a,y-b); vertices[count+1]=new Vector3(x+dx-a,y+dy-b);
            vertices[count+2]=new Vector3(x+dx+a,y+dy+b); vertices[count+3]=new Vector3(x+a,y+b);
            Paint(tile,color,color);
        }
        public void Upload(float bounds)
        {
            if(count==0)return;
            mesh.Clear(true);
            mesh.SetVertices(vertices,0,count); mesh.SetUVs(0,uv,0,count); mesh.SetColors(colors,0,count);
            mesh.SetTriangles(indices,0,Count*6,0,false);
            mesh.bounds=new Bounds(Vector3.zero,new Vector3(bounds,bounds,.12f));
        }
        public void World(Camera camera,Vector3 pos,Quaternion rotation,float scale=1,int layer=0)
        {
            Graphics.DrawMesh(mesh,Matrix4x4.TRS(pos,rotation,Vector3.one*scale),material,layer,camera,0,null,
                ShadowCastingMode.Off,false,null,LightProbeUsage.Off);
        }
        public void Draw(Camera camera, float z, Quaternion rotation)
        {
            if(count==0)return;
            Upload(10);
            Vector3 center=camera.transform.position;
            float distance=Mathf.Max(camera.nearClipPlane+.1f,z-center.z);
            center.z+=distance;
            float scale=camera.orthographic ? camera.orthographicSize*2 :
                2*distance*Mathf.Tan(camera.fieldOfView*Mathf.Deg2Rad*.5f);
            Matrix4x4 matrix=Matrix4x4.TRS(center,rotation,Vector3.one*scale);
            if(z>=0)
                Graphics.DrawMesh(mesh,matrix,material,0,camera,0,null,ShadowCastingMode.Off,false,null,LightProbeUsage.Off);
            else Composite(camera,matrix);
        }
        public void Dispose() { Hide();overlay?.Release();Object.Destroy(mesh); Object.Destroy(material); }
    }
}




