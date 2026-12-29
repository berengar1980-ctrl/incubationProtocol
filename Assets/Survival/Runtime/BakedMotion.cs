using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
namespace SurvivalWorld
{
    // Animation Lab v9: global rest-space retarget deltas, no second Humanoid retarget.
    [DefaultExecutionOrder(90)]
    public sealed class BakedMotion : MonoBehaviour
    {
        [Serializable] public class Clip { public string name,pack; public int frames,offset,ground; public float duration,referenceSpeed; public bool additiveRecoil; public int[] groundFrames; }
        [Serializable] public class Slot { public string id; public int index; }
        [Serializable] public class Library { public string[] bones; public Clip[] clips; public Slot[] slots; }
        public Transform visual,poseRoot,model,cap;
        public TextAsset manifest,samples; public PlayerCombat combat;
        static TextAsset cachedManifest,cachedSamples; static Library data; static short[] values; static Dictionary<string,int> roles;
        Transform[] bones; Quaternion[] restWorld,restLocal,lastPose,blendPose;
        int[] order; Transform hip,head; Vector3 restHip,capOffset,lastHip,blendHip,foregrip; Quaternion headRest;
        Quaternion[] calibrations=new Quaternion[4];
        float clipTime,blendTime,blendFor=.14f,lastGround,blendGround; bool hasPose,blending,oldCrouch,initialized;
        int active=-1,preview=-1,oldWeapon=-1,oldGesture=-1,oldHit=-1,gestureClip=-1; float gestureTime;
        PlayerSurvival survival;
        SkinnedMeshRenderer shoes; Mesh soleMesh;
        public static string Family(int slot)=>slot==1?"knife":slot==2?"pistol":slot==3?"rifle":"free";
        public static int Role(string id)=>roles!=null&&roles.TryGetValue(id,out var i)?i:-1;
        public static float Duration(string id,float fallback)=>Role(id)>=0?data.clips[Role(id)].duration:fallback;
        public static int JumpRole(int weapon,bool moving,bool running)=>Role(weapon==2?(moving?"pistol.jumpRun":"pistol.jump"):weapon==3?(!moving?"rifle.jumpUp":running?"rifle.jumpRun":"rifle.jumpWalk"):"free.jump");
        public static Vector2 JumpWindow(int i)
        {
            if(data==null||i<0||i>=data.clips.Length)return new Vector2(0,.6f);
            var c=data.clips[i];int a=0,b=c.frames-1;
            if(c.pack=="Jump Additions"&&c.name=="Pistol Jump idle"){a=10;b=41;}
            else if(c.pack=="Jump Additions"&&c.name=="rifle jump while walking"){a=31;b=47;}
            else if(c.pack=="Male Locomotion Pack"&&c.name=="jump"){a=10;b=42;}
            if(b>=c.frames){a=0;b=c.frames-1;}
            return new Vector2(c.duration*a/(c.frames-1),c.duration*b/(c.frames-1));
        }
        public static float JumpDuration(int i)
        {
            var w=JumpWindow(i);return Mathf.Max(.12f,w.y-w.x)+(i>=0&&i==Role("rifle.jumpUp")?Duration("rifle.jumpDown",0):0);
        }
        public static float JumpLift(int i,float elapsed)
        {
            if(data==null||i<0)return 0;
            var w=JumpWindow(i);float length=w.y-w.x;
            if(elapsed>=length)return 0;
            var c=data.clips[i];float f=Frame(c,w.x+Mathf.Max(0,elapsed)),start=Frame(c,w.x),end=Frame(c,w.y);
            float HipY(float frame){int a=Mathf.FloorToInt(frame),b=Mathf.Min(a+1,c.frames-1),off=c.offset+c.frames*data.bones.Length*4;return Mathf.Lerp(values[off+a*3+2],values[off+b*3+2],frame-a)/10000f;}
            float baseline=Mathf.Lerp(HipY(start),HipY(end),Mathf.Clamp01(elapsed/Mathf.Max(.001f,length)));
            return Mathf.Clamp(HipY(f)-baseline,0,.8f);
        }
        public string ClipName(int i)=>data!=null&&i>=0&&i<data.clips.Length?data.clips[i].pack+" / "+data.clips[i].name:"Stand";
        public int ClipCount=>data?.clips.Length??0;
        public void Preview(int i){preview=i;active=-1;clipTime=0;}
        Transform Bone(string name){int i=Array.IndexOf(data.bones,name);return i<0?null:bones[i];}
        int Depth(Transform t){int d=0;while(t.parent){d++;t=t.parent;}return d;}
        void Awake(){Initialize();}
        void Initialize()
        {
            if(initialized)return;
            if(!manifest||!samples||!visual||!poseRoot||!model){enabled=false;return;}
            if(cachedManifest!=manifest||cachedSamples!=samples||data==null){
                data=JsonUtility.FromJson<Library>(manifest.text);byte[] raw=samples.bytes;values=new short[raw.Length/2];Buffer.BlockCopy(raw,0,values,0,raw.Length);
                roles=data.slots.ToDictionary(s=>s.id,s=>s.index);cachedManifest=manifest;cachedSamples=samples;
            }
            var all=model.GetComponentsInChildren<Transform>(true);
            bones=data.bones.Select(n=>all.FirstOrDefault(t=>t.name==n)).ToArray();
            if(bones.Any(b=>!b)){Debug.LogError("Animation Lab: unvollständiges Skelett.");enabled=false;return;}
            order=Enumerable.Range(0,bones.Length).OrderBy(i=>Depth(bones[i])).ToArray();
            restWorld=bones.Select(b=>Quaternion.Inverse(visual.rotation)*b.rotation).ToArray();restLocal=bones.Select(b=>b.localRotation).ToArray();
            lastPose=new Quaternion[bones.Length];blendPose=new Quaternion[bones.Length];
            hip=Bone("root.x");head=Bone("head.x");restHip=visual.InverseTransformPoint(hip.position);
            headRest=Quaternion.Inverse(visual.rotation)*head.rotation;capOffset=new Vector3(0,1.759f,.008f)-visual.InverseTransformPoint(head.position);
            if(cap){cap.localPosition=new Vector3(0,1.759f,.008f);}
            int hand=Array.IndexOf(data.bones,"hand.r");
            calibrations[2]=Quaternion.Inverse(Delta(data.clips[Role("pistol.idle")],hand,0)*restWorld[hand]);
            calibrations[3]=Quaternion.Inverse(Delta(data.clips[Role("rifle.idle")],hand,0)*restWorld[hand]);
            // Reflection changes the cross-product handedness; build knife basis in Unity coordinates.
            var rh=bones[hand];Vector3 z=(rh.InverseTransformPoint(Bone("c_index1.r").position)-rh.InverseTransformPoint(Bone("c_pinky1.r").position)).normalized;
            Vector3 y=rh.InverseTransformPoint(Bone("c_middle1.r").position).normalized;Vector3 x=Vector3.Cross(y,z).normalized;y=Vector3.Cross(z,x).normalized;
            calibrations[1]=Quaternion.LookRotation(z,y);
            if(combat&&combat.weapons.Length>3&&combat.weapons[3].foregrip)foregrip=combat.mount.InverseTransformPoint(combat.weapons[3].foregrip.position);
            survival=GetComponent<PlayerSurvival>();shoes=model.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(r=>r.name.Contains("Shoes"));
            if(shoes)soleMesh=new Mesh();initialized=true;
        }
        void OnDestroy(){if(soleMesh)Destroy(soleMesh);}
        static float Frame(Clip c,float t)=>Mathf.Clamp01(t/Mathf.Max(.001f,c.duration))*(c.frames-1);
        static Quaternion RawQ(int off)=>new Quaternion(values[off]/32767f,-values[off+2]/32767f,values[off+1]/32767f,values[off+3]/32767f).normalized;
        static Quaternion Delta(Clip c,int i,float f)
        {
            int a=Mathf.FloorToInt(f),b=Mathf.Min(a+1,c.frames-1);int n=data.bones.Length;
            return Quaternion.Slerp(RawQ(c.offset+(a*n+i)*4),RawQ(c.offset+(b*n+i)*4),f-a);
        }
        static float Ground(Clip c,float f)
        {
            if(c.groundFrames==null||c.groundFrames.Length==0)return c.ground/10000f;
            int a=Mathf.Clamp(Mathf.FloorToInt(f),0,c.groundFrames.Length-1),b=Mathf.Min(a+1,c.groundFrames.Length-1);
            return Mathf.Lerp(c.groundFrames[a],c.groundFrames[b],f-a)/10000f;
        }
        static bool Has(string s,params string[] words)=>words.Any(w=>s.IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0);
        static bool Upper(string n)=>n.StartsWith("spine_")||n.StartsWith("neck.")||n.StartsWith("head.")||n.StartsWith("shoulder.")||n.StartsWith("arm_stretch.")||n.StartsWith("forearm_stretch.")||n.StartsWith("hand.")||n.StartsWith("c_");
        static float Shoulder(Clip c)
        {
            string s=c.name+" "+c.pack;
            if(Has(s,"reload","throw","climb","vault","punch","hit","death","fall","roll","gesture"))return .22f;
            return Has(s,"pistol","rifle","shooter","aim")? .45f:.78f;
        }
        Vector3 Palm(string s)=>Vector3.Lerp(Bone("hand."+s).position,Bone("c_middle1."+s).position,.62f);
        void PistolGrip(Clip c)
        {
            if(!Has(c.name+" "+c.pack,"pistol","handgun")||!Has(c.name,"idle","walk","run","strafe","aim","shoot","fire","crouch","kneel","jump","turn")||Has(c.name,"reload","throw","whip","death","hit","fall","holster","draw"))return;
            var hand=Bone("hand.l");
            var r=Palm("r");var l=Palm("l");var delta=l-r;float gap=delta.magnitude;if(gap<=.048f||gap>=.34f)return;
            float w=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.22f,.34f,gap));
            var goal=Vector3.Lerp(l,r+delta*.048f/gap,w)-(l-hand.position);
            SolveArm("l",goal,hand.rotation);
        }
        // Reuse the two-bone grip solver for both arms. Preserve the animated elbow pole,
        // never stretch the bones, and avoid fully locked or fully folded elbows.
        void SolveArm(string side,Vector3 goal,Quaternion handQ)
        {
            var arm=Bone("arm_stretch."+side);var elbow=Bone("forearm_stretch."+side);var hand=Bone("hand."+side);
            var p=arm.position;var e=elbow.position;var h=hand.position;
            float l1=Vector3.Distance(e,p),l2=Vector3.Distance(h,e);var axis=goal-p;float d=axis.magnitude;
            if(d<.001f||l1<.001f||l2<.001f)return;axis/=d;
            // Law of cosines: constrain elbow flexion to 5–155 degrees.
            float Reach(float flex)=>Mathf.Sqrt(l1*l1+l2*l2+2*l1*l2*Mathf.Cos(flex*Mathf.Deg2Rad));
            d=Mathf.Clamp(d,Reach(155),Reach(5));
            var pole=Vector3.ProjectOnPlane(e-p,axis);if(pole.sqrMagnitude<1e-8f)pole=Vector3.ProjectOnPlane(Vector3.down,axis);
            if(pole.sqrMagnitude<1e-8f)pole=Vector3.ProjectOnPlane(Vector3.right,axis);pole.Normalize();
            float x=(l1*l1+d*d-l2*l2)/(2*d),y=Mathf.Sqrt(Mathf.Max(0,l1*l1-x*x));
            arm.rotation=Quaternion.FromToRotation(e-p,axis*x+pole*y)*arm.rotation;
            elbow.rotation=Quaternion.FromToRotation(hand.position-elbow.position,p+axis*d-elbow.position)*elbow.rotation;hand.rotation=handQ;
        }
        int shotPoseFrame=-1,shotPoseSlot=-1;
        public bool TryGetShotRay(out Ray ray)
        {
            ray=default;
            var weapon=combat.Current;
            if(shotPoseFrame!=Time.frameCount||shotPoseSlot!=combat.Equipped.Value||weapon==null||!weapon.muzzle)return false;
            ray=new Ray(weapon.muzzle.position,weapon.muzzle.forward);
            return true;
        }
        Vector3 BoundedDirection(Vector3 from,Vector2 aim,bool crouch)
        {
            float body=visual.eulerAngles.y;
            float yaw=body+Mathf.Clamp(Mathf.DeltaAngle(body,aim.x),-PlayerSurvival.MaxAimTwist,PlayerSurvival.MaxAimTwist);
            var target=survival.transform.position+Vector3.up*PlayerSurvival.AimHeight(crouch)+Quaternion.Euler(0,yaw,0)*Vector3.forward*aim.y;
            var d=target-from;
            float flat=new Vector2(d.x,d.z).magnitude;
            float actualYaw=flat>.001f?Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg:yaw;
            actualYaw=body+Mathf.Clamp(Mathf.DeltaAngle(body,actualYaw),-PlayerSurvival.MaxAimTwist,PlayerSurvival.MaxAimTwist);
            float pitch=Mathf.Clamp(Mathf.Atan2(d.y,flat)*Mathf.Rad2Deg,-PlayerSurvival.MaxAimPitch,PlayerSurvival.MaxAimPitch);
            return Quaternion.Euler(-pitch,actualYaw,0)*Vector3.forward;
        }
        void AimWeapon(Vector2 aim,bool crouch)
        {
            var w=combat.Current;if(w==null||!w.muzzle)return;
            var mount=combat.mount;var rh=Bone("hand.r");var lh=Bone("hand.l");
            // Preserve the calibrated right-hand transform and the existing support grip
            // in weapon coordinates. Never turn only the prop and leave the hands behind.
            var mountFromPalm=Quaternion.Inverse(rh.rotation)*(mount.position-Palm("r"));
            var mountFromHand=Quaternion.Inverse(rh.rotation)*mount.rotation;
            var support=Palm("l");
            if(combat.Equipped.Value==3&&w.foregrip&&w.root&&w.foregrip!=w.root.transform&&Vector3.Distance(support,w.foregrip.position)<.22f)
                support=w.foregrip.position;
            var leftPalm=mount.InverseTransformPoint(support);
            var leftHand=Quaternion.Inverse(mount.rotation)*lh.rotation;
            var leftWristToPalm=Quaternion.Inverse(lh.rotation)*(Palm("l")-lh.position);
            var total=Quaternion.identity;
            for(int i=0;i<3;i++)
            {
                var wanted=BoundedDirection(w.muzzle.position,aim,crouch);
                var actual=w.muzzle.forward;
                var correction=Quaternion.FromToRotation(actual,wanted);
                var bounded=Quaternion.RotateTowards(Quaternion.identity,correction*total,75);
                correction=bounded*Quaternion.Inverse(total);total=bounded;
                var palm=Palm("r");var wristToPalm=Quaternion.Inverse(rh.rotation)*(palm-rh.position);
                var handQ=correction*rh.rotation;
                SolveArm("r",palm-handQ*wristToPalm,handQ);
                mount.SetPositionAndRotation(Palm("r")+rh.rotation*mountFromPalm,rh.rotation*mountFromHand);
                var leftQ=mount.rotation*leftHand;
                SolveArm("l",mount.TransformPoint(leftPalm)-leftQ*leftWristToPalm,leftQ);
            }
            // Do not fire an off-axis shot if the requested pose cannot be reached.
            if(Vector3.Angle(w.muzzle.forward,BoundedDirection(w.muzzle.position,aim,crouch))<=5f)
            {shotPoseFrame=Time.frameCount;shotPoseSlot=combat.Equipped.Value;}
        }
        void Switch(int index,float dur)
        {
            if(index<0||active==index)return;
            if(hasPose){Array.Copy(lastPose,blendPose,bones.Length);blendHip=lastHip;blendGround=lastGround;blending=true;blendTime=0;blendFor=dur;}
            active=index;clipTime=0;
        }
        void LateUpdate()
        {
            shotPoseFrame=-1;
            if(!initialized)return;
            float dt=Mathf.Min(.1f,Time.deltaTime);bool play=survival&&survival.IsSpawned;
            int weapon=play?combat.Equipped.Value:0;bool crouch=play&&survival.Crouched.Value,air=play&&survival.Airborne.Value;
            int effective=crouch&&weapon==1?0:weapon;
            string family=Family(effective);bool moving=play&&survival.MoveVector.Value.sqrMagnitude>.01f;
            int dir=0;bool run=play&&survival.Running.Value;
            if(moving){var m=visual.InverseTransformDirection(survival.MoveVector.Value);dir=(Mathf.RoundToInt(Mathf.Atan2(m.x,m.z)*Mathf.Rad2Deg/45)+8)%8;}
            string role=family+(crouch?(moving?".crouch."+dir:".crouchIdle"):(moving?(run?".run.":".walk.")+dir:".idle"));
            int index=play?Role(role):preview>=0?preview:Role("free.idle");
            bool dead=play&&(survival.Health.Value<=0||survival.TestDead.Value);
            if(dead){index=Role(crouch?"rifle.deadCrouch":"rifle.dead");gestureClip=-1;oldGesture=play?survival.GestureIndex.Value:-1;oldHit=play?survival.HitIndex.Value:0;air=false;}
            float jumpElapsed=play?survival.JumpElapsed:0;int jump=play?survival.JumpClip.Value:-1;
            if(air&&jump>=0)
            {
                var window=JumpWindow(jump);
                if(jump==Role("rifle.jumpUp")&&jumpElapsed>window.y-window.x){index=Role("rifle.jumpDown");jumpElapsed-=window.y-window.x;}
                else {index=jump;jumpElapsed+=window.x;}
            }
            bool stance=crouch!=oldCrouch;
            Switch(index,air? .09f:stance? .36f:crouch? .28f:.14f);oldCrouch=crouch;
            if(active<0)return;var c=data.clips[active];
            if(air&&jump>=0)clipTime=Mathf.Clamp(jumpElapsed,0,c.duration);
            else {float speed=play?survival.MoveVector.Value.magnitude:0;
                // Running keeps the pre-speed-change clip cadence (all families; pistol used 3 m/s / authored reference).
                // World movement remains 5 m/s. Do not couple sprint animation frequency to travel speed.
                float reference=c.referenceSpeed>0?c.referenceSpeed:crouch?1.2f:run?3f:1.65f;
                float rate=play&&moving&&!dead?(run&&!crouch?(weapon==2&&c.referenceSpeed>0?3f/c.referenceSpeed:1f):Mathf.Clamp(speed/reference,.15f,3f)):1;
                clipTime=dead?Mathf.Min(c.duration,clipTime+dt):Mathf.Repeat(clipTime+dt*rate,c.duration);}
            // Actions use the same role selection as the HTML test. Gun recoil is relative, not a second aiming pose.
            int act=-1;float at=0;
            if(play&&!dead&&!air){if(weapon!=oldWeapon)gestureClip=-1;
                if(survival.GestureIndex.Value!=oldGesture){oldGesture=survival.GestureIndex.Value;if(oldGesture>=0){gestureClip=Role("gesture."+oldGesture%15);gestureTime=0;}}
                if(survival.HitIndex.Value!=oldHit){oldHit=survival.HitIndex.Value;if(oldHit>0){gestureClip=Role("general.hit");gestureTime=0;}}
                float shot=Time.unscaledTime-combat.LastShot;
                if(combat.Reloading.Value&&weapon==3){act=Role("rifle.reload");at=combat.ReloadElapsed;}
                else if(combat.LastShot>-1&&shot>=0&&effective>0){act=Role(family+(effective==1?(combat.LastAttack==2?".attack2":".attack"):".fire"));at=shot;if(act>=0&&at>=data.clips[act].duration)act=-1;}
                if(act<0&&gestureClip>=0){gestureTime+=dt;if(gestureTime<data.clips[gestureClip].duration){act=gestureClip;at=gestureTime;}else gestureClip=-1;}
            }
            oldWeapon=weapon;
            Clip ac=act>=0?data.clips[act]:null;bool full=ac!=null&&effective==1&&act==Role(combat.LastAttack==2?"knife.attack2":"knife.attack");
            bool additive=ac!=null&&ac.additiveRecoil&&effective>=2;
            if(full)c=ac;
            float f=Frame(c,full?at:clipTime),af=ac!=null?Frame(ac,at):0;int a=Mathf.FloorToInt(f),b=Mathf.Min(a+1,c.frames-1);
            poseRoot.localPosition=Vector3.zero;
            int h=c.offset+c.frames*bones.Length*4;
            float dy=Mathf.Lerp(values[h+a*3+2],values[h+b*3+2],f-a)/10000f;
            hip.position=visual.TransformPoint(restHip+Vector3.up*dy);
            int spine=Array.IndexOf(data.bones,"spine_01.x");
            Quaternion basis=additive&&effective==2?Delta(c,spine,f)*Quaternion.Inverse(Delta(ac,spine,0)):Quaternion.identity;
            Quaternion adjust=ac!=null&&!full&&!additive?Delta(c,spine,f)*Quaternion.Inverse(Delta(ac,spine,af)):Quaternion.identity;
            float weight=ac!=null?Mathf.Clamp01(Mathf.Min(at/.035f,(ac.duration-at)/.045f)):0;
            foreach(int i in order)
            {
                var n=data.bones[i];Quaternion q=Delta(c,i,f)*restWorld[i];
                if(additive&&Upper(n)){var recoil=Delta(ac,i,af)*Quaternion.Inverse(Delta(ac,i,0));q=basis*recoil*Quaternion.Inverse(basis)*q;}
                else if(ac!=null&&!full&&!additive&&Upper(n)&&n!="spine_01.x")q=Quaternion.Slerp(q,adjust*Delta(ac,i,af)*restWorld[i],weight);
                bones[i].rotation=visual.rotation*q;
                if(n.StartsWith("shoulder."))bones[i].localRotation=Quaternion.Slerp(bones[i].localRotation,restLocal[i],Shoulder(additive?c:ac??c));
            }
            float ground=Ground(c,f);
            if(blending&&!full){blendTime+=dt;float alpha=Mathf.SmoothStep(0,1,Mathf.Clamp01(blendTime/blendFor));
                for(int i=0;i<bones.Length;i++)bones[i].localRotation=Quaternion.Slerp(blendPose[i],bones[i].localRotation,alpha);
                hip.localPosition=Vector3.Lerp(blendHip,hip.localPosition,alpha);ground=Mathf.Lerp(blendGround,ground,alpha);if(alpha>=1)blending=false;
            }
            poseRoot.localPosition=Vector3.up*ground;
            if(play&&air)poseRoot.localPosition-=Vector3.up*survival.JumpLift.Value;
            // Keep ground contact through non-linear crouch blends using actual skinned shoe vertices.
            if(blending&&blendFor>=.28f&&!air&&shoes&&soleMesh){
                shoes.BakeMesh(soleMesh);var verts=soleMesh.vertices;float min=float.PositiveInfinity;
                foreach(var v in verts)min=Mathf.Min(min,visual.InverseTransformPoint(shoes.transform.TransformPoint(v)).y);
                if(!float.IsInfinity(min)&&!float.IsNaN(min))poseRoot.localPosition=Vector3.up*Mathf.Clamp(ground-min,-.45f,.45f);
            }
            for(int i=0;i<bones.Length;i++)lastPose[i]=bones[i].localRotation;lastHip=hip.localPosition;lastGround=poseRoot.localPosition.y+(play&&air?survival.JumpLift.Value:0);hasPose=true;
            if(!(play&&combat.Reloading.Value))PistolGrip(c);
            if(play&&!air&&!dead){float twist=Mathf.Clamp(Mathf.DeltaAngle(visual.eulerAngles.y,survival.PoseAim.x),-PlayerSurvival.MaxAimTwist,PlayerSurvival.MaxAimTwist);
                var s1=Bone("spine_01.x");var s2=Bone("spine_02.x");s1.rotation=Quaternion.AngleAxis(twist*.4f,Vector3.up)*s1.rotation;s2.rotation=Quaternion.AngleAxis(twist*.6f,Vector3.up)*s2.rotation;}
            if(cap){var q=Quaternion.Inverse(visual.rotation)*head.rotation*Quaternion.Inverse(headRest);cap.localPosition=visual.InverseTransformPoint(head.position)+q*capOffset;cap.localRotation=q;}
            if(!play||effective==0||!combat.mount)return;
            var right=Palm("r");var rot=Bone("hand.r").rotation*calibrations[effective];
            if(effective==3&&foregrip.sqrMagnitude>.0001f&&Has(c.pack,"rifle","shooter")&&Has(c.name,"idle","aim","walk","run","strafe","crouch","shoot","fire","firing","turn")&&!Has(c.name,"reload","throw","jump","fall","death","hit","holster","draw"))
            {var v=Palm("l")-right;float len=v.magnitude;if(len>.08f&&len<foregrip.magnitude+.23f)rot=Quaternion.FromToRotation(rot*foregrip,v)*rot;}
            float pitch=effective==3?-9:0,yaw=effective==3?9:effective==2?-3:0;
            rot=rot*Quaternion.AngleAxis(yaw,Vector3.up)*Quaternion.AngleAxis(pitch,Vector3.right);
            Vector3 offset=effective==3?new(-.01f,-.005f,.005f):effective==2?new(-.01f,.015f,.03f):Vector3.zero;
            combat.mount.SetPositionAndRotation(right+rot*offset,rot);
            if(effective>=2&&!dead&&!air&&!combat.Reloading.Value&&(ac==null||additive))
                AimWeapon(survival.PoseAim,crouch);
        }
    }
}
