using System;
using UnityEngine;

namespace MultiWeatherEngine
{
    // Synthesised once, never touches the Unity random state or the SFS mixer.
    internal sealed class Ambience : IDisposable
    {
        readonly AudioSource wind,rain,thunder;
        float delayed;
        readonly System.Random random=new System.Random(5123);
        public Ambience(GameObject root)
        {
            wind=Build(root,0); rain=Build(root,1); thunder=Build(root,2);
        }
        AudioSource Build(GameObject root,int kind)
        {
            const int rate=22050;
            float[] data=new float[rate*(kind==2?5:6)];
            float low=0,mid=0,last=0,spike=0;
            for(int i=0;i<data.Length;i++)
            {
                float t=i/(float)rate;
                float white=(float)random.NextDouble()*2-1;
                low+=(white-low)*.021f; mid+=(white-mid)*.116f;
                float value;
                if(kind==0)value=(low*2.4f+mid*.27f)*(.77f+.13f*Mathf.Sin(t*2.1f)+.1f*Mathf.Sin(t*5.2f));
                else if(kind==1) {
                    if(white>.996f) spike=.48f;
                    spike*=.91f;
                    value=(white*.14f+mid*.48f+spike*Mathf.Sin(t*6311));
                }
                else {
                    last+=(low-last)*.032f;
                    float rumble=last*5+mid*.34f;
                    float env=Mathf.Exp(-t*.97f)+Mathf.Exp(-Mathf.Abs(t-.41f)*13)+.39f*Mathf.Exp(-Mathf.Abs(t-1.4f)*3);
                    value=rumble*env;
                }
                float edge=Mathf.Min(i,data.Length-i)/(kind==2?180f:1130f);
                data[i]=Mathf.Clamp(value,-.94f,.94f)*Mathf.Clamp01(edge);
            }
            var clip=AudioClip.Create("MultiWeatherEngine "+kind,data.Length,1,rate,false);
            clip.SetData(data,0);
            var source=root.AddComponent<AudioSource>();
            source.clip=clip;source.loop=kind!=2;source.playOnAwake=false;
            source.spatialBlend=0;source.volume=0;
            return source;
        }
        public void Tick(Weather w,bool strike,float volume,float dt)
        {
            if(!wind.isPlaying)wind.Play();
            wind.volume=volume*Mathf.Clamp01(Mathf.Abs(w.Wind)*.021f+w.Dust*.3f);
            if(w.Rain>.005f && !rain.isPlaying)rain.Play();
            rain.volume=volume*w.Rain*.67f;
            if(strike)delayed=.65f+(float)random.NextDouble()*1.4f;
            if(delayed>0 && (delayed-=dt)<=0)thunder.Play();
            thunder.volume=volume*.81f;
        }
        public void Silence()
        {
            delayed=0;
            if(wind.isPlaying)wind.Stop();
            if(rain.isPlaying)rain.Stop();
            if(thunder.isPlaying)thunder.Stop();
        }
        public void Dispose()
        {
            foreach(var s in new[]{wind,rain,thunder})
                if(s){UnityEngine.Object.Destroy(s.clip);UnityEngine.Object.Destroy(s);}
        }
    }
}

