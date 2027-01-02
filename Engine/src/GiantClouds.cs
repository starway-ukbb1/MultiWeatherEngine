using System;
using UnityEngine;
using SFS.World;
using SFS.WorldBase;

namespace MultiWeatherEngine
{
    // Giant planets use their front layer as the visible planet itself. Keep
    // its original material, texture, cutout, fade and colours at every zoom.
    sealed class GiantClouds : IDisposable
    {
        const int Sides=256,Rings=56;
        readonly Vector2[] uv=new Vector2[1+Sides*Rings];
        readonly Vector2[] basis=new Vector2[Sides];
        readonly float[] speed=new float[Sides];
        Planet planet;
        MeshFilter filter;
        Mesh original,mesh;
        double last=double.NegativeInfinity;
        float retry;

        internal void Draw(Planet body,Snapshot f){
            if(body!=planet){Hide();planet=body;}
            if(!filter){
                if(Time.unscaledTime<retry)return;
                retry=Time.unscaledTime+.5f;
                foreach(var layer in UnityEngine.Object.FindObjectsByType<FrontClouds>(FindObjectsSortMode.None)){
                    if(layer.name!=body.codeName+" Front Clouds")continue;
                    filter=layer.GetComponent<MeshFilter>();break;
                }
                if(!filter)return;
                original=filter.sharedMesh;
                Build((float)(body.Radius+body.data.frontClouds.height));
                last=double.NegativeInfinity;
            }
            if(Math.Abs(f.Time-last)<.25)return;
            last=f.Time;
            float phase=(float)(f.Time*.0012%(2*Math.PI));
            float frequency=f.Zone==Climate.Saturn?37:f.Zone==Climate.Uranus?10:f.Zone==Climate.Neptune?19:f.Zone==Climate.Hot?7:26;
            float mean=0;
            for(int j=0;j<Sides;j++){
                speed[j]=f.AtLayer(j*(Math.PI*2/Sides),f.Air*Atmospheres.Deck(f.Zone)).Wind;
                mean+=speed[j]/Sides;
            }
            // Differential zonal drift; the same longitude samples drive eddies
            // and the rocket. All displacements are bounded to avoid UV folding.
            for(int k=1;k<=Rings;k++){
                float r=k/(float)Rings;
                float band=Mathf.Sin(frequency*r+phase)*.013f+Mathf.Sin(1.65f*frequency*r-2*phase)*.0045f;
                float turn=(float)((f.Time*Atmospheres.Jet(f.Zone,0,0,Atmospheres.Deck(f.Zone))/body.Radius)%(2*Math.PI))+band;
                float c=Mathf.Cos(turn),s=Mathf.Sin(turn);
                for(int j=0;j<Sides;j++){
                    var v=basis[j];
                    float wind=(2*speed[j]+speed[(j+1)%Sides]+speed[(j+Sides-1)%Sides])*.25f;
                    float curl=Mathf.Clamp((wind-mean)*35/(float)body.Radius,-.008f,.008f)*Mathf.Sin(frequency*r+phase*2);
                    float x=v.x*c-v.y*s,y=v.y*c+v.x*s;
                    float scale=.5f*r*(1-.5f*curl*curl);
                    uv[1+(k-1)*Sides+j]=new Vector2(.5f+(x-y*curl)*scale,.5f+(y+x*curl)*scale);
                }
            }
            mesh.uv=uv;
            if(filter.sharedMesh!=mesh)filter.sharedMesh=mesh;
        }
        void Build(float radius){
            if(!mesh){mesh=new Mesh{name="MultiWeatherEngine / native band motion"};mesh.MarkDynamic();}
            var points=new Vector3[uv.Length];
            var triangles=new int[Sides*(Rings*2-1)*3];
            int n=0;
            uv[0]=new Vector2(.5f,.5f);
            for(int j=0;j<Sides;j++){
                float a=j*(2*Mathf.PI/Sides);
                basis[j]=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                for(int k=1;k<=Rings;k++){
                    int i=1+(k-1)*Sides+j,h=1+(k-1)*Sides+(j+1)%Sides;
                    points[i]=basis[j]*(radius*k/Rings);
                    triangles[n++]=k==1?0:i-Sides;triangles[n++]=h;triangles[n++]=i;
                    if(k==1)continue;
                    triangles[n++]=i-Sides;triangles[n++]=h-Sides;triangles[n++]=h;
                }
            }
            mesh.vertices=points;mesh.triangles=triangles;mesh.RecalculateBounds();
        }
        internal void Hide(){
            if(filter&&filter.sharedMesh==mesh)filter.sharedMesh=original;
            filter=null;planet=null;original=null;retry=0;
        }
        public void Dispose(){Hide();if(mesh)UnityEngine.Object.Destroy(mesh);}
    }
}
