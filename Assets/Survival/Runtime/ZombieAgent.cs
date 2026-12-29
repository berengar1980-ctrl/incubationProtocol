using System;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace SurvivalWorld
{
    [RequireComponent(typeof(NetworkObject),typeof(NetworkTransform),typeof(CharacterController))]
    public sealed class ZombieAgent : NetworkBehaviour
    {
        public ZombieMotion motion;
        [Header("Perception")]
        public float sightRange=18f;
        [Range(10,180)] public float sightAngle=110f;
        public float walkHearing=6f,runHearing=10f,standingHearing=2f,memorySeconds=5f;
        [Header("Combat")]
        [Range(0,1)] public float runnerChance=.35f;
        public float attackRange=1.35f,damage=12f;
        public NetworkVariable<float> Health=new(65f);
        public NetworkVariable<bool> Runner=new(false);
        public NetworkVariable<int> Pose=new(-1);
        public NetworkVariable<double> PoseStart=new(0);
        public NetworkVariable<float> PoseRate=new(1f);
        public NetworkVariable<bool> PoseLoop=new(true);
        CharacterController controller;
        Renderer[] visualRenderers;
        bool rendered=true,populationConfigured,populationRunner,corpseFrozen,corpseBakeAttempted;
        float nextVisualSample,nextSteering;
        Vector3 steeringInput,cachedSteering;
        readonly RaycastHit[] sightHits=new RaycastHit[16],obstacleHits=new RaycastHit[24];
        static readonly float[] avoidAngles={45f,80f,115f,-45f,-80f,-115f,180f};
        static readonly Dictionary<(int,int),Mesh> corpseMeshes=new();
        public static void ClearCorpseMeshes()
        {
            foreach(var mesh in corpseMeshes.Values)if(mesh)Destroy(mesh);
            corpseMeshes.Clear();
        }
        float populationHealth=65f;
        int populationDeathClip=-1;
        public void ConfigurePopulation(float health,bool runner,int deadClip=-1)
        {populationConfigured=true;populationRunner=runner;populationHealth=health;populationDeathClip=deadClip;}
        PlayerSurvival target,attackTarget;
        Vector3 lastKnown,home,wanderGoal,steer;
        float alertedUntil,nextSense,nextWander,nextAttack,attackEnd,hitAt,vertical;
        Vector3 gunshotOrigin;
        float gunshotUntil,gunshotSearchUntil;
        int heardShot;
        public int HeardShot=>heardShot;
        public bool InvestigatingGunshot=>!Dead&&Time.time<gunshotUntil;
        public bool Lost {get;private set;}
        bool attacking,hitDone,hasMemory,wanderMoving;
        int idle,walk,run,death,activeAttack=-1;
        int[] attacks;
        float walkRate,runRate,avoidUntil,farStep;
        int avoidSide;
        public bool Dead=>Health.Value<=0;
        public void HearGunshot(Vector3 origin,int sequence)
        {
            if(!IsServer||Dead||sequence<=heardShot)return;
            heardShot=sequence;gunshotOrigin=origin;gunshotSearchUntil=0;
            // Deliberately allow the very slow walkers to travel the entire audible distance.
            float speed=Mathf.Max(.2f,motion.ReferenceSpeed(Runner.Value&&run>=0?run:walk)*(Runner.Value?runRate:walkRate));
            gunshotUntil=Time.time+Mathf.Max(30f,Flat(origin-transform.position).magnitude/speed*1.6f+25f);
        }
        public static Vector3 Flat(Vector3 v){v.y=0;return v;}
        public static bool InCone(Vector3 facing,Vector3 direction,float angle)
        {
            var f=Flat(facing);var d=Flat(direction);
            return d.sqrMagnitude<.0001f||Vector3.Angle(f,d)<=angle*.5f;
        }
        public static float Hearing(bool crouched,bool running,float speed,float standing,float walking,float sprinting)
            =>crouched?0:running?sprinting:speed>.1f?walking:standing;
        void Awake(){controller=GetComponent<CharacterController>();controller.enabled=false;visualRenderers=GetComponentsInChildren<Renderer>(true);}
        public override void OnNetworkSpawn()
        {
            if(!motion)motion=GetComponent<ZombieMotion>();if(motion)motion.Initialize();
            if(!IsServer)return;
            if(!motion||!motion.Ready)
            {Debug.LogError("Zombie assets missing.",this);Lost=true;Health.Value=0;return;}
            controller.enabled=true;home=transform.position;
            Runner.Value=populationConfigured?populationRunner:UnityEngine.Random.value<runnerChance;
            if(populationConfigured)Health.Value=Mathf.Max(0f,populationHealth);
            walkRate=UnityEngine.Random.Range(.95f,1.30f);runRate=UnityEngine.Random.Range(1.05f,1.35f);
            idle=FindRandom("zombie idle","zombie idle (2)","zombie idle (3)","zombie idle (4)","zombie scratch idle");
            walk=FindRandom("walking","walking (2)");run=motion.Find("zombie running");
            death=populationDeathClip>=0?populationDeathClip:FindRandom("zombie stand up","zombie stand up (2)");
            attacks=new[]{motion.Find("zombie punching"),motion.Find("zombie headbutt"),motion.Find("zombie kicking")};
            nextSense=Time.time;nextWander=Time.time+UnityEngine.Random.Range(.5f,3f);
            if(Dead)
            {
                controller.enabled=false;SetPose(death,false,-2.8f,true);
                PoseStart.Value=Clock-60; // distant corpse reloaded directly in its final ground pose
            }
            else SetPose(idle,true,1f);
        }
        public override void OnNetworkDespawn(){if(controller)controller.enabled=false;}
        int FindRandom(params string[] names)=>motion.Find(names[UnityEngine.Random.Range(0,names.Length)]);
        double Clock=>NetworkManager!=null?NetworkManager.ServerTime.Time:Time.timeAsDouble;
        void SetPose(int clip,bool loop,float rate,bool restart=false)
        {
            if(clip<0)return;
            if(!restart&&Pose.Value==clip&&PoseLoop.Value==loop&&Mathf.Abs(PoseRate.Value-rate)<.001f)return;
            PoseStart.Value=Clock;PoseRate.Value=rate;PoseLoop.Value=loop;Pose.Value=clip;
        }
        void LateUpdate()
        {
            if(!IsSpawned||!IsClient)return;
            var local=NetworkManager.LocalClient?.PlayerObject;
            float radius=ZombieDirector.Instance?ZombieDirector.Instance.ViewRadius:ZombieDirector.DefaultViewRadius;
            float distance=local?Flat(local.transform.position-transform.position).magnitude:float.PositiveInfinity;
            bool visible=distance<=radius;
            if(visible!=rendered){rendered=visible;foreach(var r in visualRenderers)if(r)r.enabled=visible;nextVisualSample=0;}
            if(!visible||corpseFrozen||!motion||!motion.Ready||Time.unscaledTime<nextVisualSample)return;
            // Keep close combat smooth; avoid evaluating 65 bones on every frame for distant agents.
            nextVisualSample=Time.unscaledTime+(distance<20f?0f:distance<40f?1f/20f:1f/12f);
            var shadow=distance<35f?UnityEngine.Rendering.ShadowCastingMode.On:UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach(var r in visualRenderers)if(r&&r.shadowCastingMode!=shadow)r.shadowCastingMode=shadow;
            motion.Sample(Pose.Value,PoseStart.Value,PoseRate.Value,PoseLoop.Value,Clock);
            if(Dead&&motion.HeldFinal&&!corpseBakeAttempted)FreezeCorpse();
        }
        void FreezeCorpse()
        {
            corpseBakeAttempted=true;
            var skin=GetComponentInChildren<SkinnedMeshRenderer>(true);
            if(!skin||!skin.sharedMesh)return;
            // Same two final poses for every zombie: share the baked static meshes.
            // Retain the network object and death location; stop skinning the body.
            try
            {
                var key=(skin.sharedMesh.GetInstanceID(),Pose.Value);
                if(!corpseMeshes.TryGetValue(key,out var baked)||!baked)
                {
                    baked=new Mesh{name="Zombie corpse "+Pose.Value};
                    try{skin.BakeMesh(baked);baked.RecalculateBounds();}
                    catch{Destroy(baked);throw;}
                    if(baked.vertexCount==0){Destroy(baked);return;}
                    corpseMeshes[key]=baked;
                }
                var visual=new GameObject("Frozen corpse visual");
                visual.transform.SetParent(skin.transform,false);
                visual.AddComponent<MeshFilter>().sharedMesh=baked;
                var renderer=visual.AddComponent<MeshRenderer>();
                renderer.sharedMaterials=skin.sharedMaterials;
                renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                skin.enabled=false;visualRenderers=new Renderer[]{renderer};corpseFrozen=true;
            }
            catch(Exception e){Debug.LogWarning("Zombie: Leichen-Mesh konnte nicht eingefroren werden: "+e.Message,this);}
        }
        static bool Alive(PlayerSurvival p)=>p&&p.IsSpawned&&p.Health.Value>0&&!p.TestDead.Value&&!p.RespawnProtected;
        bool ClearSight(PlayerSurvival p)
        {
            if(!Alive(p))return false;
            Vector3 from=transform.position+Vector3.up*1.52f;
            Vector3 to=p.transform.position+Vector3.up*(p.Crouched.Value?.83f:1.28f);
            var delta=to-from;
            if(delta.sqrMagnitude<.0001f)return true;
            int count=Physics.RaycastNonAlloc(from,delta.normalized,sightHits,delta.magnitude,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var collider=sightHits[i].collider;
                if(!collider||collider.transform.IsChildOf(transform)||collider.transform.IsChildOf(p.transform))continue;
                return false;
            }
            return count<sightHits.Length;
        }
        bool See(PlayerSurvival p,float distance)=>distance<=sightRange&&InCone(transform.forward,p.transform.position-transform.position,sightAngle)&&ClearSight(p);
        bool Hear(PlayerSurvival p,float distance)
        {
            float radius=Hearing(p.Crouched.Value,p.Running.Value,p.MoveVector.Value.magnitude,standingHearing,walkHearing,runHearing);
            return radius>0&&distance<=radius;
        }
        void Sense()
        {
            PlayerSurvival best=null;float bestDistance=float.PositiveInfinity;
            foreach(var c in NetworkManager.ConnectedClientsList)
            {
                if(!c.PlayerObject||!c.PlayerObject.TryGetComponent<PlayerSurvival>(out var p)||!Alive(p))continue;
                float distance=Vector3.Distance(transform.position,p.transform.position);
                if(distance>=bestDistance)continue;
                if(!See(p,distance)&&!Hear(p,distance))continue;
                best=p;bestDistance=distance;
            }
            if(best)
            {
                target=best;lastKnown=best.transform.position;hasMemory=true;alertedUntil=Time.time+memorySeconds;
            }
            else if(Time.time>=alertedUntil||!Alive(target)){target=null;hasMemory=false;}
        }
        public void TakeDamage(float amount)
        {
            if(!IsSpawned||!IsServer||Dead||amount<=0||float.IsNaN(amount)||float.IsInfinity(amount))return;
            Health.Value=Mathf.Max(0,Health.Value-amount);
            if(!Dead)return;
            attacking=false;attackTarget=null;controller.enabled=false;
            target=null;hasMemory=false;gunshotUntil=0;SetPose(death,false,-2.8f,true);
        }
        void StartAttack(PlayerSurvival p)
        {
            int pick=UnityEngine.Random.Range(0,attacks.Length);
            activeAttack=attacks[pick];if(activeAttack<0)return;
            attacking=true;attackTarget=p;hitDone=false;float duration=motion.Duration(activeAttack);
            // Impact positions measured approximately from the Ch10 animation samples.
            float contact=pick==0?.33f:pick==1?.40f:.87f;
            hitAt=Time.time+Mathf.Min(contact,duration*.85f);
            attackEnd=Time.time+duration;nextAttack=attackEnd+.30f;
            SetPose(activeAttack,false,1f,true);
        }
        void AttackTick(float dt)
        {
            if(Alive(attackTarget)&&ClearSight(attackTarget))Turn(Flat(attackTarget.transform.position-transform.position),dt);
            if(!hitDone&&Time.time>=hitAt)
            {
                hitDone=true;
                if(Alive(attackTarget)&&Vector3.Distance(transform.position,attackTarget.transform.position)<=attackRange+.25f&&
                   InCone(transform.forward,attackTarget.transform.position-transform.position,90f)&&ClearSight(attackTarget))
                    attackTarget.Health.Value=Mathf.Max(0,attackTarget.Health.Value-damage);
            }
            Gravity(Vector3.zero,dt);
            if(Time.time>=attackEnd){attacking=false;attackTarget=null;}
        }
        void FixedUpdate()
        {
            if(!IsSpawned||!IsServer||Dead||!controller.enabled)return;
            float distance=ZombieDirector.Instance?ZombieDirector.Instance.NearestLivingPlayer(transform.position):0;
            float interval=distance<20f?.04f:distance<45f?.08f:.14f;
            farStep+=Time.fixedDeltaTime;if(farStep+.0001f<interval)return;
            float dt=farStep;farStep=0;
            if(Time.time>=nextSense){nextSense=Time.time+(distance<20f?.20f:.40f);Sense();}
            if(attacking){AttackTick(dt);return;}
            if(hasMemory)
            {
                var delta=Flat(lastKnown-transform.position);
                if(Alive(target)&&Vector3.Distance(transform.position,target.transform.position)<=attackRange&&
                   ClearSight(target)&&InCone(transform.forward,target.transform.position-transform.position,100f))
                {
                    if(Time.time>=nextAttack)StartAttack(target);
                    else SetPose(idle,true,1f);
                    Gravity(Vector3.zero,dt);return;
                }
                if(delta.magnitude>.40f)
                {
                    bool running=Runner.Value&&run>=0;
                    Move(delta,running?run:walk,running?runRate:walkRate,dt);return;
                }
                // Investigate the last known position; never home in on a silent unseen player.
                SetPose(idle,true,1f);Gravity(Vector3.zero,dt);return;
            }
            if(InvestigatingGunshot)
            {
                // A report gives a location, not magical knowledge of a moving player.
                var delta=Flat(gunshotOrigin-transform.position);
                if(delta.magnitude>1.3f)
                {
                    bool running=Runner.Value&&run>=0;
                    var waypoint=ZombieDirector.Instance?ZombieDirector.Instance.InvestigationWaypoint(transform.position,gunshotOrigin):gunshotOrigin;
                    Move(Flat(waypoint-transform.position),running?run:walk,running?runRate:walkRate,dt);return;
                }
                if(gunshotSearchUntil<=0)gunshotSearchUntil=Time.time+8f;
                if(Time.time>=gunshotSearchUntil)gunshotUntil=0;
                SetPose(idle,true,1f);Gravity(Vector3.zero,dt);return;
            }
            if(Time.time>=nextWander)
            {
                wanderMoving=!wanderMoving;
                nextWander=Time.time+UnityEngine.Random.Range(2f,wanderMoving?8f:5f);
                if(wanderMoving)
                {
                    var r=UnityEngine.Random.insideUnitCircle*UnityEngine.Random.Range(3f,9f);
                    wanderGoal=WorldDefinition.Clamp(home+new Vector3(r.x,0,r.y));
                }
                else idle=FindRandom("zombie idle","zombie idle (2)","zombie idle (3)","zombie idle (4)","zombie scratch idle");
            }
            var wander=Flat(wanderGoal-transform.position);
            if(wanderMoving&&wander.magnitude>.35f)Move(wander,walk,walkRate,dt);
            else {SetPose(idle,true,1f);Gravity(Vector3.zero,dt);}
        }
        void Turn(Vector3 direction,float dt)
        {
            if(direction.sqrMagnitude>.0001f)transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(direction),480f*dt);
        }
        bool Obstructed(Vector3 direction,float length)
        {
            var start=transform.position+Vector3.up*.80f;
            int count=Physics.SphereCastNonAlloc(start,.28f,direction,obstacleHits,length,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var collider=obstacleHits[i].collider;
                if(collider&&!collider.transform.IsChildOf(transform)&&!(collider is TerrainCollider)&&
                   !(hasMemory&&Alive(target)&&collider.transform.IsChildOf(target.transform)))return true;
            }
            return count>=obstacleHits.Length;
        }
        Vector3 Avoid(Vector3 direction)
        {
            if(!Obstructed(direction,1.15f)&&Time.time>=avoidUntil)return direction;
            if(Time.time>=avoidUntil){avoidSide=UnityEngine.Random.value<.5f?-1:1;avoidUntil=Time.time+.85f;}
            foreach(float a in avoidAngles)
            {
                var test=Quaternion.Euler(0,a*avoidSide,0)*direction;
                if(!Obstructed(test,1.15f))return test;
            }
            return Vector3.zero;
        }
        void Move(Vector3 delta,int clip,float rate,float dt)
        {
            var wanted=delta.normalized;
            if(wanted.sqrMagnitude<.001f){SetPose(idle,true,1f);Gravity(Vector3.zero,dt);return;}
            if(Time.time>=nextSteering||Vector3.Dot(wanted,steeringInput)<.85f)
            {
                steeringInput=wanted;cachedSteering=Avoid(wanted);nextSteering=Time.time+.12f;
            }
            var direction=cachedSteering;
            if(direction.sqrMagnitude<.001f){SetPose(idle,true,1f);Gravity(Vector3.zero,dt);return;}
            Turn(direction,dt);
            float speed=Mathf.Max(.2f,motion.ReferenceSpeed(clip))*rate;
            Vector3 desired=Vector3.ClampMagnitude(direction*speed,delta.magnitude/dt);
            // Match travel to measured clip speed, rather than sliding a fast animation over the ground.
            if(Vector3.Dot(transform.forward,direction)<.25f)desired=Vector3.zero;
            var before=transform.position;Gravity(desired,dt);
            float actual=Flat(transform.position-before).magnitude/dt;
            if(actual<.08f)SetPose(idle,true,1f);else SetPose(clip,true,rate);
        }
        void Gravity(Vector3 desired,float dt)
        {
            vertical=controller.isGrounded?-2f:Mathf.Max(-25f,vertical-20f*dt);
            var wanted=WorldDefinition.Clamp(transform.position+desired*dt);
            var stream=WorldStreamer.Instance;
            if(stream)
            {
                if(!stream.IsLoaded(WorldDefinition.Cell(transform.position)))return;
                if(!stream.IsLoaded(WorldDefinition.Cell(wanted)))wanted=transform.position;
            }
            var step=wanted-transform.position;step.y=vertical*dt;
            controller.Move(step);
            if(transform.position.y<-10f){Lost=true;Health.Value=0;controller.enabled=false;}
        }
    }
}
