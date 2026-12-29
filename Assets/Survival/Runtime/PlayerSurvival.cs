using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

namespace SurvivalWorld
{
    [RequireComponent(typeof(CharacterController),typeof(NetworkTransform))]
    public sealed class PlayerSurvival : NetworkBehaviour
    {
        public NetworkVariable<float> Hunger=new(100), Thirst=new(100), Health=new(100);
        public NetworkVariable<int> Food=new(2), Water=new(2), Scrap=new(0);
        public Animator visualAnimator;
        public NetworkVariable<float> AimYaw=new(0), AimRange=new(20);
        public const float MinAimRange=1.5f, MaxAimRange=500f, MaxAimTwist=60f, MaxAimPitch=25f;
        public static float AimHeight(bool crouched)=>crouched?.85f:1.35f;
        Vector2 localAim=new(0,20);
        uint aimSequence, serverAimSequence;
        bool receivedAim;
        public Vector2 LocalAim=>localAim;
        public uint AimSequence=>aimSequence;
        public Vector2 PoseAim=>IsOwner&&!IsServer?localAim:new Vector2(AimYaw.Value,AimRange.Value);
        public NetworkVariable<bool> Crouched=new(false), Running=new(false), Airborne=new(false);
        public NetworkVariable<Vector3> MoveVector=new(Vector3.zero);
        public NetworkVariable<int> JumpClip=new(-1), HitIndex=new(0);
        public NetworkVariable<float> JumpLift=new(0);
        public NetworkVariable<bool> TestDead=new(false);
        public NetworkVariable<double> JumpStart=new(0);
        public float JumpElapsed=>NetworkManager!=null?(float)(NetworkManager.ServerTime.Time-JumpStart.Value):0;
        public NetworkVariable<int> Appearance=new(0), GestureIndex=new(-1);
        CharacterAppearance appearance;
        bool jumpQueued,localCrouch;
        Vector3 jumpMove;float jumpSpeed,jumpYaw;
        float nextGesture;

        public const float WalkSpeed=2.2f, RunSpeed=5f, CrouchSpeed=1.4f, AimWalkSpeed=1.6f;
        public static float MovementSpeed(bool crouch,bool run,bool aim)=>crouch?CrouchSpeed:aim?AimWalkSpeed:run?RunSpeed:WalkSpeed;
        CharacterController controller;
        Vector3 input, lastVisualPos;
        float heading, lastInput, vertical, sendAt, supplyAt, actionAt, saveAt;
        public const float SupplyCooldown=10f;
        bool sprint;
        public string Profile { get; private set; }
        public bool IsDead=>Health.Value<=0;
        float safeUntil;
        public bool RespawnProtected=>IsServer&&Time.time<safeUntil;
        void Awake(){controller=GetComponent<CharacterController>();controller.enabled=false;appearance=GetComponentInChildren<CharacterAppearance>(true);}
        public override void OnNetworkSpawn()
        {
            lastVisualPos=transform.position;
            localAim=new Vector2(transform.eulerAngles.y,20);aimSequence=serverAimSequence=0;receivedAim=false;
            Appearance.OnValueChanged+=StyleChanged;Health.OnValueChanged+=HealthChanged;
            if(appearance)appearance.Apply(Appearance.Value);
            if(IsServer)
            {
                Profile=GameSession.Instance.ProfileFor(OwnerClientId);
                var stream=WorldStreamer.Instance;
                stream.EnsureAt(transform.position);
                controller.enabled=true;
                GameSession.Instance.Restore(this);
                heading=transform.eulerAngles.y;AimYaw.Value=heading;
                lastInput=Time.unscaledTime;
            }
            if(IsOwner)SetStyleRpc(GameSession.Instance.LocalStyle);
            if(IsOwner && TacticalCamera.Instance)
            {
                var camera=TacticalCamera.Instance;camera.target=transform;
                camera.transform.position=transform.position+new Vector3(0,20,-16);
                WorldStreamer.Instance.EnsureAt(transform.position);
            }
        }
        public override void OnNetworkDespawn()
        {
            Appearance.OnValueChanged-=StyleChanged;Health.OnValueChanged-=HealthChanged;
            if(IsServer && GameSession.Instance) GameSession.Instance.Capture(this);
            if(IsOwner && TacticalCamera.Instance && TacticalCamera.Instance.target==transform) TacticalCamera.Instance.target=null;
            controller.enabled=false;
        }
        void Update()
        {
            if(!IsSpawned) return;
            if(IsOwner&&!IsDead)
            {
                var cam=TacticalCamera.Instance;
                if(ControlInput.Crouch&&!Airborne.Value)localCrouch=!localCrouch;
                if(cam&&!ControlInput.PointerOverHud){localAim=cam.Aim(transform.position,localCrouch,localAim);aimSequence++;}
                if(cam && Time.unscaledTime>=sendAt)
                {
                    sendAt=Time.unscaledTime+.05f;
                    var m=cam.Movement(ControlInput.Move);
                    InputRpc(m.x,m.z,localAim.x,localAim.y,aimSequence,ControlInput.Sprint,localCrouch);
                }
                if(ControlInput.Interact) InteractRpc();
                if(ControlInput.Jump)JumpRpc();
                if(ControlInput.Gesture)GestureRpc();
                if(ControlInput.TestHit)TestRpc(false);
                if(ControlInput.TestDeath)TestRpc(true);

            }
            if(visualAnimator)
            {
                float speed=(transform.position-lastVisualPos).magnitude/Mathf.Max(Time.deltaTime,.001f);
                visualAnimator.SetFloat("Speed",speed,.1f,Time.deltaTime);
            }
            lastVisualPos=transform.position;
        }
        void HealthChanged(float oldValue,float newValue)
        {
            if(IsOwner&&oldValue<=0&&newValue>0){localCrouch=false;localAim=new Vector2(AimYaw.Value,AimRange.Value);sendAt=0;}
        }
        void StyleChanged(int oldValue,int newValue){if(appearance)appearance.Apply(newValue);}
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        void SetStyleRpc(int value){Appearance.Value=CharacterAppearance.Clamp(value);}
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        void JumpRpc(){if(!IsDead)jumpQueued=true;}
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        void GestureRpc()
        {
            if(Time.time<nextGesture||Health.Value<=0||input.sqrMagnitude>.05f)return;
            nextGesture=Time.time+3;GestureIndex.Value=(GestureIndex.Value+1)%15;
        }
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        void TestRpc(bool dead)
        {
            if(IsDead||!Debug.isDebugBuild||OwnerClientId!=Unity.Netcode.NetworkManager.ServerClientId)return;
            if(dead)TestDead.Value=!TestDead.Value;else HitIndex.Value++;
        }
        static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner,Delivery=RpcDelivery.Unreliable)]
        void InputRpc(float x,float z,float yaw,float range,uint sequence,bool running,bool crouch)
        {
            if(IsDead||!Finite(x)||!Finite(z)||!Finite(yaw)||!Finite(range)) return;
            input=Vector3.ClampMagnitude(new Vector3(x,0,z),1); ApplyAim(yaw,range,sequence);
            sprint=running;if(!Airborne.Value)Crouched.Value=crouch;lastInput=Time.unscaledTime;
        }
        // The reliable fire request and periodic unreliable input share the same aim sequence.
        // Late packets cannot overwrite the direction of a newer shot.
        internal bool ApplyAim(float yaw,float range,uint sequence)
        {
            if(!IsServer||!Finite(yaw)||!Finite(range))return false;
            if(receivedAim&&unchecked((int)(sequence-serverAimSequence))<0)return false;
            receivedAim=true;serverAimSequence=sequence;
            heading=Mathf.Repeat(yaw,360);AimYaw.Value=heading;AimRange.Value=Mathf.Clamp(range,MinAimRange,MaxAimRange);
            return true;
        }
        void FixedUpdate()
        {
            if(!IsSpawned||!IsServer) return;
            float dt=Time.fixedDeltaTime;
            // Death is terminal until an explicit, server-authorized restart. Never regenerate from zero HP.
            if(IsDead)
            {
                input=Vector3.zero;sprint=false;jumpQueued=false;Running.Value=false;MoveVector.Value=Vector3.zero;
                Airborne.Value=false;JumpClip.Value=-1;JumpLift.Value=0;
                vertical=controller.isGrounded?-2:Mathf.Max(-30,vertical-20*dt);controller.Move(Vector3.up*(vertical*dt));
                if(Time.unscaledTime>=saveAt){saveAt=Time.unscaledTime+2;GameSession.Instance.Capture(this);}
                return;
            }
            if(Time.unscaledTime-lastInput>.4f){input=Vector3.zero;sprint=false;}
            var combat=GetComponent<PlayerCombat>();
            if(jumpQueued){
                if(controller.isGrounded&&!Crouched.Value&&!Airborne.Value&&Health.Value>0&&!TestDead.Value){
                    JumpClip.Value=BakedMotion.JumpRole(combat.Equipped.Value,input.sqrMagnitude>.01f,sprint);
                    JumpStart.Value=NetworkManager.ServerTime.Time;Airborne.Value=true;
                    jumpMove=input;jumpSpeed=MovementSpeed(false,sprint&&Thirst.Value>8,combat.Aiming.Value);jumpYaw=input.sqrMagnitude>.01f?Mathf.Atan2(input.x,input.z)*Mathf.Rad2Deg:transform.eulerAngles.y;
                    JumpLift.Value=0;
                }
                jumpQueued=false;
            }
            if(Airborne.Value&&JumpElapsed>=BakedMotion.JumpDuration(JumpClip.Value)){Airborne.Value=false;JumpClip.Value=-1;}
            float height=Crouched.Value?1.20f:1.85f;
            controller.height=height;controller.center=new Vector3(0,height*.5f,0);controller.stepOffset=Mathf.Min(.25f,height*.2f);
            var move=Airborne.Value?jumpMove:input;
            if(Health.Value<=0||TestDead.Value||combat.KnifeBusy)move=Vector3.zero;
            bool running=!Crouched.Value&&!combat.Aiming.Value&&sprint&&Thirst.Value>8&&Health.Value>0&&move.sqrMagnitude>.01f;
            Running.Value=running;
            float speed=Airborne.Value?jumpSpeed:MovementSpeed(Crouched.Value,running,combat.Aiming.Value);
            float bodyYaw=heading;
            if(move.sqrMagnitude>.01f){
                float moveYaw=Mathf.Atan2(move.x,move.z)*Mathf.Rad2Deg;
                float d=Mathf.DeltaAngle(moveYaw,heading),a=Mathf.Abs(d);
                float offset=Mathf.Sign(d)*(a<=60?a:60*(180-a)/120);
                bodyYaw=Airborne.Value?moveYaw:heading-offset;
            }
            if(Airborne.Value)bodyYaw=jumpYaw;transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.Euler(0,bodyYaw,0),720*dt);
            var dest=WorldDefinition.Clamp(transform.position+move*speed*dt);
            WorldStreamer.Instance.EnsureCell(dest);
            var change=dest-transform.position;vertical=Airborne.Value?0:controller.isGrounded?-2:Mathf.Max(-30,vertical-20*dt);change.y=vertical*dt;
            // Move collision capsule by the animation-derived jump lift, while preserving the original visible pose.
            float wantedLift=Airborne.Value?BakedMotion.JumpLift(JumpClip.Value,JumpElapsed):0;
            float liftDelta=wantedLift-JumpLift.Value;change.y+=liftDelta;
            var before=transform.position;var flags=controller.Move(change);JumpLift.Value=(flags&CollisionFlags.Above)!=0?Mathf.Min(wantedLift,JumpLift.Value):wantedLift;
            var actual=transform.position-before;actual.y=0;MoveVector.Value=Vector3.ClampMagnitude(actual/dt,RunSpeed);
            if(transform.position.y < -10)
            {
                var p=WorldDefinition.Clamp(transform.position); p.y=WorldStreamer.Instance.world.Height(p.x,p.z)+1;
                controller.enabled=false; transform.position=p; controller.enabled=true;
                GetComponent<NetworkTransform>().Teleport(p,transform.rotation,transform.localScale);
                vertical=0;
            }
            Hunger.Value=Mathf.Max(0,Hunger.Value-dt*(running? .11f:.045f));
            Thirst.Value=Mathf.Max(0,Thirst.Value-dt*(running? .19f:.075f));
            if(Hunger.Value<=0||Thirst.Value<=0) Health.Value=Mathf.Max(0,Health.Value-dt*.3f);
            else if(Hunger.Value>65&&Thirst.Value>65) Health.Value=Mathf.Min(100,Health.Value+dt*.3f);
            if(Time.unscaledTime>=saveAt){ saveAt=Time.unscaledTime+2; GameSession.Instance.Capture(this); }
        }
        // Restart only this dead avatar; do not reset the shared world or other profiles.
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        public void RestartRpc()
        {
            if(!IsSpawned||!IsServer||!IsDead||!WorldStreamer.Instance||!WorldStreamer.Instance.world||!GameSession.Instance)return;
            int slot=OwnerClientId==Unity.Netcode.NetworkManager.ServerClientId?0:1;
            var stream=WorldStreamer.Instance;var position=stream.world.Spawn(slot);position.y=Mathf.Max(position.y,stream.world.Height(position.x,position.z)+.15f);stream.EnsureAt(position);
            input=Vector3.zero;jumpMove=Vector3.zero;sprint=false;jumpQueued=false;vertical=0;jumpSpeed=0;jumpYaw=0;
            Crouched.Value=false;Running.Value=false;Airborne.Value=false;MoveVector.Value=Vector3.zero;
            JumpClip.Value=-1;JumpLift.Value=0;JumpStart.Value=0;TestDead.Value=false;GestureIndex.Value=-1;HitIndex.Value=0;
            heading=0;AimYaw.Value=0;AimRange.Value=20;lastInput=Time.unscaledTime;nextGesture=0;supplyAt=0;actionAt=0;
            controller.enabled=false;controller.height=1.85f;controller.center=Vector3.up*.925f;controller.stepOffset=.25f;
            transform.SetPositionAndRotation(position,Quaternion.identity);controller.enabled=true;
            GetComponent<NetworkTransform>().Teleport(position,Quaternion.identity,transform.localScale);
            lastVisualPos=position;
            if(TryGetComponent<PlayerCombat>(out var combat))combat.ResetForRestart();
            Hunger.Value=100;Thirst.Value=100;Food.Value=2;Water.Value=2;Scrap.Value=0;
            safeUntil=Time.time+5f;Health.Value=100;
            GameSession.Instance.SaveNow();
        }
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        public void InteractRpc()
        {
            if(Time.unscaledTime<supplyAt||Health.Value<=0) return;
            var supply=SupplyPoint.Nearest(transform.position);
            if(!supply) return;
            supplyAt=Time.unscaledTime+SupplyCooldown;
            Food.Value=Mathf.Min(20,Food.Value+Mathf.Max(0,supply.food));
            Water.Value=Mathf.Min(20,Water.Value+Mathf.Max(0,supply.water));
            Scrap.Value=Mathf.Min(99,Scrap.Value+Mathf.Max(0,supply.scrap));
            if(TryGetComponent<PlayerCombat>(out var combat))combat.AddSupplies();
        }
        [Rpc(SendTo.Server,InvokePermission=RpcInvokePermission.Owner)]
        public void ConsumeRpc(int item)
        {
            if(IsDead||Time.unscaledTime<actionAt) return;
            actionAt=Time.unscaledTime+.35f;
            if(item==0&&Food.Value>0&&Hunger.Value<100){Food.Value--;Hunger.Value=Mathf.Min(100,Hunger.Value+30);}
            if(item==1&&Water.Value>0&&Thirst.Value<100){Water.Value--;Thirst.Value=Mathf.Min(100,Thirst.Value+35);}
        }
    }
}
