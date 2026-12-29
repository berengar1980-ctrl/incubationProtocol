using System;
using Unity.Netcode;
using UnityEngine;

namespace SurvivalWorld
{
    [Serializable] public sealed class WeaponVisual
    {
        public GameObject root;
        public Transform grip,muzzle,foregrip;
    }

    [RequireComponent(typeof(PlayerSurvival))]
    [DefaultExecutionOrder(100)]
    public sealed class PlayerCombat : NetworkBehaviour
    {
        // Fictional prototype balance values, stored separately per weapon.
        public const int SidearmCapacity=12,PrimaryCapacity=25;
        // Temporary prototype setting: no magazine depletion and no reloading required.
        public static readonly bool UnlimitedAmmo=true;
        public NetworkVariable<int> Equipped=new(0), SidearmRounds=new(SidearmCapacity), PrimaryRounds=new(PrimaryCapacity);
        public NetworkVariable<int> SidearmReserve=new(48), PrimaryReserve=new(75), TargetHits=new(0);
        public NetworkVariable<bool> Reloading=new(false), Aiming=new(false);
        public WeaponVisual[] weapons=Array.Empty<WeaponVisual>();
        public Transform mount;
        public Material tracerMaterial;
        PlayerSurvival survival;
        BakedMotion motion;
        static AudioClip pistolReport,carbineReport;
        static Material shotParticles;
        int pendingShot=-1;
        float nextLocalShot,nextServerShot,reloadFinish,aimSendAt;
        int reloadingSlot;
        public int LastAttack {get;private set;}=1;
        public float ReloadElapsed=>Mathf.Max(0,Time.unscaledTime-reloadStarted);
        float reloadStarted;
        public bool KnifeBusy=>Equipped.Value==1&&!survival.Crouched.Value&&Time.unscaledTime-LastShot<BakedMotion.Duration(LastAttack==2?"knife.attack2":"knife.attack",.8f);
        public float LastShot {get;private set;}=-10;
        public WeaponVisual Current=>weapons!=null&&Equipped.Value>=0&&Equipped.Value<weapons.Length?weapons[Equipped.Value]:null;
        public static readonly string[] Names={"Unbewaffnet","Messer","ZC57","MGP7"};
        public string WeaponName=>Names[Mathf.Clamp(Equipped.Value,0,Names.Length-1)];
        public bool IsGun=>Equipped.Value==2||Equipped.Value==3;
        public bool IsPistol=>Equipped.Value==2;
        public bool IsItem=>Equipped.Value==1&&!survival.Crouched.Value;
        public int CurrentRounds=>!IsGun?0:UnlimitedAmmo?(IsPistol?SidearmCapacity:PrimaryCapacity):IsPistol?SidearmRounds.Value:PrimaryRounds.Value;
        public int CurrentReserve=>!IsGun?0:IsPistol?SidearmReserve.Value:PrimaryReserve.Value;
        void Awake(){survival=GetComponent<PlayerSurvival>();motion=GetComponent<BakedMotion>();}
        public override void OnNetworkSpawn()
        {
            if(IsServer && GameSession.Instance)GameSession.Instance.RestoreEquipment(this);
            Equipped.OnValueChanged+=Changed;survival.Crouched.OnValueChanged+=StanceChanged;Reloading.OnValueChanged+=ReloadChanged;survival.Health.OnValueChanged+=HealthChanged;
            ApplyVisuals();
        }
        public override void OnNetworkDespawn(){Equipped.OnValueChanged-=Changed;survival.Crouched.OnValueChanged-=StanceChanged;Reloading.OnValueChanged-=ReloadChanged;survival.Health.OnValueChanged-=HealthChanged;}
        void HealthChanged(float oldValue,float newValue)
        {
            if(oldValue<=0||newValue<=0)
            {
                pendingShot=-1;LastShot=-10;nextLocalShot=Time.unscaledTime+.35f;
                if(IsServer){Reloading.Value=false;Aiming.Value=false;}
            }
        }
        internal void ResetForRestart()
        {
            if(!IsServer)return;
            Equipped.Value=0;SidearmRounds.Value=SidearmCapacity;PrimaryRounds.Value=PrimaryCapacity;
            SidearmReserve.Value=48;PrimaryReserve.Value=75;TargetHits.Value=0;
            Reloading.Value=false;Aiming.Value=false;pendingShot=-1;LastShot=-10;LastAttack=1;
            nextServerShot=Time.time+.35f;reloadFinish=0;
        }
        void Changed(int oldValue,int newValue){LastShot=-10;pendingShot=-1;ApplyVisuals();}
        void StanceChanged(bool oldValue,bool newValue)=>ApplyVisuals();
        void ReloadChanged(bool oldValue,bool newValue){if(newValue)reloadStarted=Time.unscaledTime;}
        void ApplyVisuals()
        {
            for(int i=0;i<weapons.Length;i++)if(weapons[i]!=null&&weapons[i].root)weapons[i].root.SetActive(i==Equipped.Value&&!(i==1&&survival.Crouched.Value));
        }
        void Update()
        {
            if(!IsSpawned||survival.IsDead)return;
            if(IsServer&&Reloading.Value&&Time.time>=reloadFinish)
            {
                if(reloadingSlot==2)
                {int n=Mathf.Min(SidearmCapacity-SidearmRounds.Value,SidearmReserve.Value);SidearmRounds.Value+=n;SidearmReserve.Value-=n;}
                else
                {int n=Mathf.Min(PrimaryCapacity-PrimaryRounds.Value,PrimaryReserve.Value);PrimaryRounds.Value+=n;PrimaryReserve.Value-=n;}
                Reloading.Value=false;
            }
            if(!IsOwner)return;
            int k=ControlInput.WeaponKey;
            if(k>=0&&k<weapons.Length)EquipRpc(k);
            if(!UnlimitedAmmo&&(ControlInput.Reload||(ControlInput.Fire&&IsGun&&CurrentRounds==0&&!Reloading.Value)))ReloadRpc();
            bool aim=ControlInput.Aim&&!ControlInput.PointerOverHud&&IsGun;
            if(aim!=Aiming.Value&&Time.unscaledTime>=aimSendAt){aimSendAt=Time.unscaledTime+.12f;AimRpc(aim);}
            if((ControlInput.Fire||IsItem&&ControlInput.Aim)&&!ControlInput.PointerOverHud&&Time.unscaledTime>=nextLocalShot&&!Reloading.Value&&(IsGun&&CurrentRounds>0||IsItem))
            {
                var cam=TacticalCamera.Instance;if(!cam)return;
                nextLocalShot=Time.unscaledTime+(IsPistol? .30f:IsItem ? .7f : .13f);
                var aimSample=survival.LocalAim;
                FireRpc(aimSample.x,aimSample.y,survival.AimSequence,Equipped.Value,IsItem&&!ControlInput.Fire?2:1);
            }
        }
        public void SelectSlot(int slot){if(IsOwner&&IsSpawned)EquipRpc(slot);}
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        void EquipRpc(int slot)
        {
            if(slot<0||slot>=weapons.Length||survival.Airborne.Value||(survival.Health.Value<=0||survival.TestDead.Value)||slot==Equipped.Value)return;
            Reloading.Value=false;Equipped.Value=slot;
            nextServerShot=Mathf.Max(nextServerShot,Time.time+.2f);
        }
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        void AimRpc(bool aim){Aiming.Value=aim&&survival.Health.Value>0;}
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        public void ReloadRpc()
        {
            if(UnlimitedAmmo||!IsGun||survival.Airborne.Value||Reloading.Value||(survival.Health.Value<=0||survival.TestDead.Value)||CurrentRounds>=(IsPistol?SidearmCapacity:PrimaryCapacity)||CurrentReserve<=0)return;
            reloadingSlot=Equipped.Value;Reloading.Value=true;reloadFinish=Time.time+(reloadingSlot==2?1.3f:BakedMotion.Duration("rifle.reload",1.75f));
        }
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        void FireRpc(float aimYaw,float aimRange,uint sequence,int slot,int attack)
        {
            if(slot!=Equipped.Value||float.IsNaN(aimYaw)||float.IsInfinity(aimYaw)||float.IsNaN(aimRange)||float.IsInfinity(aimRange)||(survival.Health.Value<=0||survival.TestDead.Value)||survival.Airborne.Value||Reloading.Value||(!IsGun&&!IsItem)||(IsGun&&CurrentRounds<=0)||Time.time<nextServerShot)return;
            // Trust no client hit decision or ammo state. Restrict angle to the authoritative heading.
            if(Mathf.Abs(Mathf.DeltaAngle(survival.AimYaw.Value,aimYaw))>35||Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y,aimYaw))>70)return;
            // An older reliable request can arrive after a newer movement packet. Never rewind
            // the pose; accept the shot only if it is still close to the latest aim.
            if(!survival.ApplyAim(aimYaw,aimRange,sequence)&&
                (Mathf.Abs(Mathf.DeltaAngle(survival.AimYaw.Value,aimYaw))>5||
                 Mathf.Abs(survival.AimRange.Value-aimRange)>2))return;
            if(IsItem)
            {
                attack=attack==2?2:1;nextServerShot=Time.time+BakedMotion.Duration(attack==2?"knife.attack2":"knife.attack",.8f);
                if(Equipped.Value==1)
                {
                    var start=transform.position+Vector3.up*1.1f;var direction=Quaternion.Euler(0,aimYaw,0)*Vector3.forward;
                    bool worldHit=FirstExternalHit(start,direction,1.8f,out var hit);
                    float limit=worldHit?hit.distance:1.8f;
                    bool crowdHit=ZombieDirector.Instance&&ZombieDirector.Instance.TryHitCrowd(start,direction,limit,30f,out _);
                    if(!crowdHit&&worldHit)
                    {
                        if(hit.collider.GetComponentInParent<PracticeTarget>())TargetHits.Value++;
                        if(hit.collider.GetComponentInParent<ZombieAgent>() is ZombieAgent zombie)zombie.TakeDamage(30f);
                    }
                }
                ItemFxRpc(attack);return;
            }
            // Resolve after BakedMotion.LateUpdate, on the server's own final IK pose.
            pendingShot=slot;
        }
        void LateUpdate()
        {
            if(!IsSpawned||!IsServer||pendingShot<0)return;
            int slot=pendingShot;pendingShot=-1;
            if(slot!=Equipped.Value||!IsGun||Reloading.Value||survival.Airborne.Value||survival.TestDead.Value||
                survival.Health.Value<=0||CurrentRounds<=0||Time.time<nextServerShot||!motion||!motion.TryGetShotRay(out var ray))return;
            var start=ray.origin;var direction=ray.direction;
            Vector3 end=start+direction*70;
            bool target=false,impact=false,flesh=false;
            Vector3 impactNormal=Vector3.up;
            // A protruding muzzle must not let the player shoot through nearby walls.
            var body=transform.position+Vector3.up*PlayerSurvival.AimHeight(survival.Crouched.Value);
            var toMuzzle=start-body;
            Physics.SyncTransforms();
            if(toMuzzle.sqrMagnitude>.0001f&&FirstExternalHit(body,toMuzzle.normalized,toMuzzle.magnitude,out _))return;
            nextServerShot=Time.time+Mathf.Max(IsPistol? .24f:.14f,BakedMotion.Duration(IsPistol?"pistol.fire":"rifle.fire",.15f));
            if(!UnlimitedAmmo){if(IsPistol)SidearmRounds.Value--;else PrimaryRounds.Value--;}
            bool worldHit=FirstExternalHit(start,direction,70,out var hit);
            float limit=worldHit?hit.distance:70;
            if(ZombieDirector.Instance&&ZombieDirector.Instance.TryHitCrowd(start,direction,limit,IsPistol?24f:20f,out float crowdHit))
            {end=start+direction*crowdHit;impact=true;flesh=true;}
            else if(worldHit)
            {
                end=hit.point;impact=true;impactNormal=hit.normal;target=hit.collider.GetComponentInParent<PracticeTarget>()!=null;
                if(hit.collider.GetComponentInParent<ZombieAgent>() is ZombieAgent zombie){flesh=true;zombie.TakeDamage(IsPistol?24f:20f);}
            }
            if(target)TargetHits.Value++;
            // Only an accepted server shot creates noise; a rejected request or knife swing does not.
            if(ZombieDirector.Instance)ZombieDirector.Instance.ReportGunshot(start);
            FireFxRpc(start,end,impact,impactNormal,flesh,slot);
        }
        bool FirstExternalHit(Vector3 start,Vector3 direction,float length,out RaycastHit first)
        {
            var hits=Physics.RaycastAll(start,direction,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var hit in hits)
            {
                if(hit.collider.transform.IsChildOf(transform))continue;
                first=hit;return true;
            }
            first=default;return false;
        }
        [Rpc(SendTo.Everyone,InvokePermission=RpcInvokePermission.Server)]
        void FireFxRpc(Vector3 start,Vector3 end,bool impact,Vector3 normal,bool flesh,int slot)
        {
            LastShot=Time.unscaledTime;
            if(!IsClient)return;
            var direction=(end-start).normalized;
            if(direction.sqrMagnitude<.01f)direction=transform.forward;
            PlayReport(start,slot);
            // Ordinary projectiles are not luminous: no line from muzzle to hit point.
            var flash=new GameObject("Muzzle flash");flash.transform.position=start;
            var light=flash.AddComponent<Light>();light.color=new Color(1,.76f,.45f);
            light.range=slot==2?2.1f:3f;light.intensity=slot==2?1.8f:2.7f;Destroy(flash,.045f);
            EmitShotParticles(start+direction*.035f,direction,3,new Color(1f,.88f,.60f,.9f),.035f,.065f,.055f,1.8f);
            EmitShotParticles(start,direction+Vector3.up*.35f,4,new Color(.55f,.54f,.51f,.20f),.055f,.16f,.32f,.65f);
            if(impact&&!flesh)
                EmitShotParticles(end+normal*.035f,normal+Vector3.up*.35f,5,new Color(.63f,.60f,.55f,.45f),.045f,.095f,.27f,1.4f);
        }
        void PlayReport(Vector3 position,int slot)
        {
            if(!pistolReport)pistolReport=Resources.Load<AudioClip>("Incubation/Audio/PistolShot");
            if(!carbineReport)carbineReport=Resources.Load<AudioClip>("Incubation/Audio/CarbineShot");
            var clip=slot==2?pistolReport:carbineReport;
            if(!clip)return;
            // Listen from the local character rather than the zoomable tactical camera.
            var local=NetworkManager.LocalClient?.PlayerObject;
            Vector3 delta=local?position-local.transform.position:Vector3.zero;
            float distance=delta.magnitude;
            if(distance>250f)return;
            var obj=new GameObject("Gunshot audio");obj.transform.position=position;
            var source=obj.AddComponent<AudioSource>();source.playOnAwake=false;source.spatialBlend=0;
            source.clip=clip;source.pitch=UnityEngine.Random.Range(.94f,1.06f);
            source.volume=.85f/(1f+distance/18f)*(1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(180,250,distance)));
            if(!IsOwner&&local&&TacticalCamera.Instance&&delta.sqrMagnitude>.01f)
                source.panStereo=Mathf.Clamp(Vector3.Dot(TacticalCamera.Instance.transform.right,delta.normalized)*.7f,-.7f,.7f);
            source.Play();Destroy(obj,clip.length/source.pitch+.07f);
        }
        static void EmitShotParticles(Vector3 position,Vector3 direction,int count,Color color,float minSize,float maxSize,float lifetime,float speed)
        {
            if(!shotParticles)
            {
                var shader=Resources.Load<Shader>("Incubation/Effects/ShotParticle");
                if(!shader)return;
                shotParticles=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
            }
            var obj=new GameObject("Shot particles");obj.transform.position=position;
            var ps=obj.AddComponent<ParticleSystem>();ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main=ps.main;main.loop=false;main.playOnAwake=false;main.duration=lifetime;
            main.simulationSpace=ParticleSystemSimulationSpace.World;main.maxParticles=count;main.startLifetime=lifetime;
            var emission=ps.emission;emission.enabled=false;
            var fade=ps.colorOverLifetime;fade.enabled=true;
            var gradient=new Gradient();
            gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,1)},
                new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.60f,.35f),new GradientAlphaKey(0,1)});
            fade.color=new ParticleSystem.MinMaxGradient(gradient);
            var grow=ps.sizeOverLifetime;grow.enabled=true;
            grow.size=new ParticleSystem.MinMaxCurve(1f,new AnimationCurve(new Keyframe(0,.8f),new Keyframe(1,1.45f)));
            var renderer=obj.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=shotParticles;
            renderer.renderMode=ParticleSystemRenderMode.Billboard;
            ps.Play();
            for(int i=0;i<count;i++)
            {
                var emit=new ParticleSystem.EmitParams{position=position,startColor=color,
                    velocity=(direction.normalized+UnityEngine.Random.insideUnitSphere*.42f)*UnityEngine.Random.Range(speed*.45f,speed),
                    startSize=UnityEngine.Random.Range(Mathf.Min(minSize,maxSize),Mathf.Max(minSize,maxSize)),
                    startLifetime=lifetime*UnityEngine.Random.Range(.75f,1f)};
                ps.Emit(emit,1);
            }
            Destroy(obj,lifetime+.08f);
        }
        [Rpc(SendTo.Everyone,InvokePermission=RpcInvokePermission.Server)]
        void ItemFxRpc(int attack){LastAttack=attack;LastShot=Time.unscaledTime;}
        public void AddSupplies()
        {
            if(!IsServer)return;
            SidearmReserve.Value=Mathf.Min(240,SidearmReserve.Value+12);
            PrimaryReserve.Value=Mathf.Min(300,PrimaryReserve.Value+20);
        }
    }
}
