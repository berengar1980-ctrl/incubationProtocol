using System;
using UnityEngine;

namespace SurvivalWorld
{
    // Independent zombie-only animation player. Local samples are the tested Ch10 retarget,
    // with average locomotion travel removed but all idle weight shifts preserved.
    public sealed class ZombieMotion : MonoBehaviour
    {
        [Serializable] public sealed class Clip
        {
            public string name;
            public int frames,offset;
            public float duration,referenceSpeed;
        }
        [Serializable] public sealed class Library
        {
            public string[] bones;
            public int[] parents;
            public float[] restHeads;
            public Clip[] clips;
        }
        public TextAsset manifest,samples;
        public Transform[] bones;
        static TextAsset cachedManifest,cachedSamples;
        static Library cachedLibrary;
        static float[] cachedValues;
        Library library;
        float[] values;
        Quaternion[] previous, blendFrom;
        Vector3 previousHip, blendHip;
        int previousClip=-1;
        double previousStart=double.NaN;
        float blendElapsed;
        bool posed,heldFinal;
        double lastSampleClock=double.NaN;
        public bool Ready=>library!=null;
        public bool HeldFinal=>heldFinal;
        void Awake(){Initialize();}
        public void Initialize()
        {
            if(library!=null||!manifest||!samples||bones==null)return;
            if(cachedManifest!=manifest||cachedSamples!=samples||cachedLibrary==null)
            {
                var data=JsonUtility.FromJson<Library>(manifest.text);
                if(data==null||data.bones==null||data.clips==null||samples.bytes.Length%4!=0)
                    {Debug.LogError("Zombie: ungültige lokale Animationsdaten.",this);return;}
                var raw=samples.bytes;var decoded=new float[raw.Length/4];Buffer.BlockCopy(raw,0,decoded,0,raw.Length);
                int stride=data.bones.Length*4+3;
                foreach(var c in data.clips)
                    if(c.frames<2||c.duration<=0||c.offset<0||(long)c.offset+(long)c.frames*stride>decoded.Length)
                        {Debug.LogError("Zombie: beschädigter Animationsclip "+c.name,this);return;}
                cachedManifest=manifest;cachedSamples=samples;cachedLibrary=data;cachedValues=decoded;
            }
            if(bones.Length!=cachedLibrary.bones.Length||bones.Length==0||Array.Exists(bones,b=>!b))
                {Debug.LogError("Zombie: unvollständiges Skelett.",this);return;}
            library=cachedLibrary;values=cachedValues;
            previous=new Quaternion[bones.Length];blendFrom=new Quaternion[bones.Length];
        }
        public int Find(string name)
        {
            Initialize();if(!Ready)return -1;
            return Array.FindIndex(library.clips,c=>string.Equals(c.name,name,StringComparison.OrdinalIgnoreCase));
        }
        public float Duration(int clip)=>Ready&&clip>=0&&clip<library.clips.Length?library.clips[clip].duration:1f;
        public float ReferenceSpeed(int clip)=>Ready&&clip>=0&&clip<library.clips.Length?library.clips[clip].referenceSpeed:0f;
        float ReverseStart(int index)
        {
            var c=library.clips[index];
            return c.name.Equals("zombie stand up (2)",StringComparison.OrdinalIgnoreCase)?c.duration*.56f:c.duration;
        }
        Quaternion Q(int o)=>new Quaternion(values[o],values[o+1],values[o+2],values[o+3]).normalized;
        Vector3 V(int o)=>new Vector3(values[o],values[o+1],values[o+2]);
        // Used only by the temporary crowd mesh baker, never by the live player.
        public void SampleImmediate(int index,float fraction)
        {
            if(!Ready||index<0||index>=library.clips.Length)return;
            var clip=library.clips[index];int n=bones.Length,stride=n*4+3;
            float f=Mathf.Clamp01(fraction)*(clip.frames-1);
            int a=Mathf.FloorToInt(f),b=Mathf.Min(a+1,clip.frames-1);
            int oa=clip.offset+a*stride,ob=clip.offset+b*stride;
            for(int i=0;i<n;i++)bones[i].localRotation=Quaternion.Slerp(Q(oa+i*4),Q(ob+i*4),f-a);
            bones[0].localPosition=Vector3.Lerp(V(oa+n*4),V(ob+n*4),f-a);
        }
        public void Sample(int index,double started,float rate,bool loop,double now)
        {
            if(!Ready||index<0||index>=library.clips.Length)return;
            var clip=library.clips[index];int n=bones.Length,stride=n*4+3;
            float elapsed=Mathf.Max(0,(float)(now-started))*Mathf.Max(.01f,Mathf.Abs(rate));
            // The local pack has genuine ground-to-standing clips; reverse their
            // moving portion to get an actual collapse and hold the first ground frame.
            float t=rate<0?Mathf.Max(0,ReverseStart(index)-elapsed):elapsed;
            if(rate<0&&t<=0&&heldFinal&&index==previousClip&&started==previousStart)return;
            t=loop?Mathf.Repeat(t,clip.duration):Mathf.Min(t,clip.duration);
            float f=t/clip.duration*(clip.frames-1);
            int a=Mathf.Clamp(Mathf.FloorToInt(f),0,clip.frames-1),b=Mathf.Min(a+1,clip.frames-1);
            int oa=clip.offset+a*stride,ob=clip.offset+b*stride;
            if(index!=previousClip||started!=previousStart)
            {
                if(posed){Array.Copy(previous,blendFrom,n);blendHip=previousHip;blendElapsed=0;}
                else blendElapsed=.15f;
                previousClip=index;previousStart=started;heldFinal=false;
            }
            float sampleDt=double.IsNaN(lastSampleClock)?Time.deltaTime:Mathf.Clamp((float)(now-lastSampleClock),0,.15f);
            lastSampleClock=now;blendElapsed+=sampleDt;float w=Mathf.Clamp01(blendElapsed/.15f);
            for(int i=0;i<n;i++)
            {
                var q=Quaternion.Slerp(Q(oa+i*4),Q(ob+i*4),f-a);
                if(posed&&w<1)q=Quaternion.Slerp(blendFrom[i],q,w);
                bones[i].localRotation=q;previous[i]=q;
            }
            var h=Vector3.Lerp(V(oa+n*4),V(ob+n*4),f-a);
            // Measured skinned minimum Y of the two supplied ground frames:
            // -0.125 m and -0.073 m. Lift the last portion to avoid sinking into flat ground.
            if(rate<0)h.y+=Mathf.SmoothStep(0,clip.name.Equals("zombie stand up (2)",StringComparison.OrdinalIgnoreCase)?.06f:.11f,1-Mathf.Clamp01(t/.6f));
            if(posed&&w<1)h=Vector3.Lerp(blendHip,h,w);
            bones[0].localPosition=h;previousHip=h;posed=true;heldFinal=rate<0&&t<=0&&w>=1;
        }
    }
}
