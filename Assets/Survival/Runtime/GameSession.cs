using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
namespace SurvivalWorld
{
    [RequireComponent(typeof(NetworkObject))]
    public sealed class GameSession : NetworkBehaviour
    {
        public static GameSession Instance {get;private set;}
        public NetworkManager manager;
        public UnityTransport transport;
        public Light sun;
        public NetworkVariable<float> Hours=new(9);
        public int maxPlayers=2;
        public float dayMinutes=35;
        public string Status {get;private set;}="Bereit";
        public string Address="127.0.0.1", ProfileName="spieler1", Port="7777";
        public int LocalStyle;
        readonly Dictionary<ulong,string> profiles=new();
        SaveData save;
        string PathName=>Path.Combine(Application.persistentDataPath,"incubation-protocol-v4.json");
        float saveAt, clock;
        void Awake(){Instance=this;}
        void Start()
        {
            manager.NetworkConfig.ConnectionApproval=true;
            manager.ConnectionApprovalCallback+=Approve;
            manager.OnClientConnectedCallback+=Connected;
            manager.OnClientDisconnectCallback+=Disconnected;
            ZombieDirector.Ensure(manager);
        }
        public override void OnDestroy()
        {
            if(manager)
            {
                manager.ConnectionApprovalCallback-=Approve;
                manager.OnClientConnectedCallback-=Connected;
                manager.OnClientDisconnectCallback-=Disconnected;
            }
            if(Instance==this) Instance=null;
            base.OnDestroy();
        }
        public string ProfileFor(ulong id)=>profiles.TryGetValue(id,out var p)?p:ProfileName;
        bool ValidProfile(string p)
        {
            if(string.IsNullOrEmpty(p)||p.Length>24) return false;
            foreach(char c in p) if(!((c>='a'&&c<='z'||c>='A'&&c<='Z'||c>='0'&&c<='9')||c=='-'||c=='_')) return false;
            return true;
        }
        public void Begin(bool host)
        {
            if(manager.IsListening) return;
            ZombieDirector.Ensure(manager);
            ProfileName=ProfileName.Trim().ToLowerInvariant();
            if(!ValidProfile(ProfileName)){Status="Profil: 1–24 Zeichen, A–Z, 0–9, - oder _.";return;}
            if(!ushort.TryParse(Port,out ushort port)||port==0){Status="Ungültiger Port.";return;}
            if(string.IsNullOrWhiteSpace(Address)){Status="Adresse fehlt.";return;}
            profiles.Clear();
            if(host)
            {
                ReadSave(); clock=save.hours;
                transport.SetConnectionData("127.0.0.1",port,"0.0.0.0");
            }
            else transport.SetConnectionData(Address.Trim(),port);
            manager.NetworkConfig.ConnectionData=Encoding.UTF8.GetBytes(ProfileName);
            try
            {
                bool started=host?manager.StartHost():manager.StartClient();
                Status=started?(host?"Host gestartet":"Verbinde ..."):"Start fehlgeschlagen";
            }
            catch(Exception e){Status=e.Message;Debug.LogException(e);}
        }
        void Approve(NetworkManager.ConnectionApprovalRequest request,NetworkManager.ConnectionApprovalResponse response)
        {
            var p=request.ClientNetworkId==Unity.Netcode.NetworkManager.ServerClientId?ProfileName:
                (request.Payload.Length<=24?Encoding.UTF8.GetString(request.Payload):"");
            if(profiles.Count>=maxPlayers || !ValidProfile(p) || profiles.ContainsValue(p))
            {
                response.Approved=false;response.Reason="Server voll oder Profil bereits aktiv/ungültig.";response.Pending=false;return;
            }
            var world=WorldStreamer.Instance.world;
            var record=save?.Find(p);
            var pos=record!=null?WorldDefinition.Clamp(record.position):world.Spawn(profiles.Count);
            pos.y=Mathf.Max(pos.y,world.Height(pos.x,pos.z)+.15f);
            WorldStreamer.Instance.EnsureAt(pos);
            profiles[request.ClientNetworkId]=p;
            response.Approved=true;response.CreatePlayerObject=true;response.Position=pos;
            response.Rotation=Quaternion.Euler(0,record?.yaw??0,0);response.Pending=false;
        }
        void Connected(ulong id){if(id==manager.LocalClientId)Status="Verbunden";}
        void Disconnected(ulong id)
        {
            if(manager.IsServer){
                if(manager.ConnectedClients.TryGetValue(id,out var client)&&client.PlayerObject&&client.PlayerObject.TryGetComponent<PlayerSurvival>(out var player))Capture(player);
                profiles.Remove(id); WriteSave(); }
            if(id==manager.LocalClientId) Status=string.IsNullOrEmpty(manager.DisconnectReason)?"Verbindung beendet":manager.DisconnectReason;
        }
        // Compact authoritative snapshots, targeted only to the client whose 80 m bubble contains members.
        public void SendHordeSnapshot(ulong clientId,int[] ids,Vector3[] positions,float[] yaw,byte[] gait)
        {
            if(!IsSpawned||!IsServer)return;
            HordeSnapshotRpc(ids,positions,yaw,gait,RpcTarget.Single(clientId,RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams,InvokePermission=RpcInvokePermission.Server)]
        void HordeSnapshotRpc(int[] ids,Vector3[] positions,float[] yaw,byte[] gait,RpcParams rpcParams=default)
        {
            if(IsClient&&ZombieDirector.Instance)ZombieDirector.Instance.ReceiveHorde(ids,positions,yaw,gait);
        }
        public override void OnNetworkSpawn()
        {
            if(IsServer && save!=null){clock=save.hours;Hours.Value=clock;}
        }
        void Update()
        {
            if(IsSpawned&&IsServer)
            {
                clock=Mathf.Repeat(clock+Time.deltaTime*24/(60*Mathf.Max(1,dayMinutes)),24);
                if(Mathf.Abs(clock-Hours.Value)>.015f) Hours.Value=clock;
                if(Time.unscaledTime>saveAt){saveAt=Time.unscaledTime+20;SaveNow();}
            }
            float hour=IsSpawned?Hours.Value:9;
            if(sun)
            {
                float angle=(hour-6)*15; float daylight=Mathf.Clamp01(Mathf.Sin(angle*Mathf.Deg2Rad)*1.5f);
                sun.transform.rotation=Quaternion.Euler(angle,135,0);
                sun.intensity=daylight*1.25f;
                sun.color=Color.Lerp(new Color(1,.55f,.34f),Color.white,daylight);
                RenderSettings.ambientLight=Color.Lerp(new Color(.10f,.13f,.19f),new Color(.48f,.5f,.5f),daylight);
                Color haze=Color.Lerp(new Color(.055f,.075f,.105f),new Color(.40f,.51f,.57f),daylight);
                RenderSettings.fogColor=haze;
                if(TacticalCamera.Instance && TacticalCamera.Instance.TryGetComponent<Camera>(out var camera))camera.backgroundColor=haze;
            }
        }
        public bool IsDay=>Hours.Value>=6&&Hours.Value<18;
        public void ToggleDayNight()
        {
            if(!IsSpawned||!IsServer)return;
            clock=IsDay?0f:12f;
            Hours.Value=clock;
            SaveNow();
        }
        void ReadSave()
        {
            int seed=WorldStreamer.Instance.world.seed; save=new SaveData{seed=seed};
            foreach(var path in new[]{PathName,PathName+".bak"})
            {
                if(!File.Exists(path)) continue;
                try
                {
                    var loaded=JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
                    if(loaded==null||(loaded.version!=2&&loaded.version!=3)||loaded.seed!=seed||loaded.players==null) throw new Exception("Andere Welt oder Version.");
                    loaded.players.RemoveAll(p=>p==null||!ValidProfile(p.profile)||!Finite(p.position.x)||!Finite(p.position.y)||!Finite(p.position.z)||!Finite(p.yaw));
                    if(loaded.version==2){foreach(var record in loaded.players)record.equipped=Mathf.Clamp(record.equipped+1,1,2);loaded.version=3;}
                    loaded.hours=Finite(loaded.hours)?Mathf.Repeat(loaded.hours,24):9;
                    save=loaded;return;
                }
                catch(Exception e){Debug.LogWarning("Save nicht lesbar: "+e.Message);}
            }
        }
        static bool Finite(float f)=>!float.IsNaN(f)&&!float.IsInfinity(f);
        public void Restore(PlayerSurvival p)
        {
            var r=save?.Find(p.Profile);if(r==null)return;
            p.Hunger.Value=Mathf.Clamp(r.hunger,0,100);p.Thirst.Value=Mathf.Clamp(r.thirst,0,100);p.Health.Value=Mathf.Clamp(r.health,0,100);
            p.Food.Value=Mathf.Clamp(r.food,0,20);p.Water.Value=Mathf.Clamp(r.water,0,20);p.Scrap.Value=Mathf.Clamp(r.scrap,0,99);
        }
        public void RestoreEquipment(PlayerCombat p)
        {
            var r=save?.Find(ProfileFor(p.OwnerClientId));if(r==null)return;
            p.Equipped.Value=Mathf.Clamp(r.equipped,0,3);
            p.SidearmRounds.Value=Mathf.Clamp(r.sidearmRounds,0,PlayerCombat.SidearmCapacity);
            p.PrimaryRounds.Value=Mathf.Clamp(r.primaryRounds,0,PlayerCombat.PrimaryCapacity);
            p.SidearmReserve.Value=Mathf.Clamp(r.sidearmReserve,0,240);
            p.PrimaryReserve.Value=Mathf.Clamp(r.primaryReserve,0,300);
            p.TargetHits.Value=Mathf.Max(0,r.targetHits);
        }
        public void Capture(PlayerSurvival p)
        {
            if(save==null||string.IsNullOrEmpty(p.Profile))return;
            var r=save.Find(p.Profile);
            if(r==null){r=new PlayerRecord{profile=p.Profile};save.players.Add(r);}
            r.position=p.transform.position;r.yaw=p.transform.eulerAngles.y;
            r.hunger=p.Hunger.Value;r.thirst=p.Thirst.Value;r.health=p.Health.Value;
            r.food=p.Food.Value;r.water=p.Water.Value;r.scrap=p.Scrap.Value;r.appearance=p.Appearance.Value;
            if(p.TryGetComponent<PlayerCombat>(out var c)){
                r.equipped=c.Equipped.Value;r.sidearmRounds=c.SidearmRounds.Value;r.primaryRounds=c.PrimaryRounds.Value;
                r.sidearmReserve=c.SidearmReserve.Value;r.primaryReserve=c.PrimaryReserve.Value;r.targetHits=c.TargetHits.Value;
            }
        }
        public void SaveNow()
        {
            if(!manager||!manager.IsServer||save==null)return;
            foreach(var c in manager.ConnectedClientsList)
                if(c.PlayerObject && c.PlayerObject.TryGetComponent<PlayerSurvival>(out var p))Capture(p);
            WriteSave();
        }
        void WriteSave()
        {
            if(save==null)return;
            save.hours=clock;
            try
            {
                string tmp=PathName+".tmp";
                File.WriteAllText(tmp,JsonUtility.ToJson(save,true));
                if(File.Exists(PathName)) File.Replace(tmp,PathName,PathName+".bak");
                else File.Move(tmp,PathName);
            }
            catch(Exception e){Debug.LogError("Speichern fehlgeschlagen: "+e.Message);Status="Speicherfehler";}
        }
        public void Stop(){if(manager.IsServer)SaveNow();manager.Shutdown();Status="Verbindung beendet";}
        void OnApplicationQuit(){if(manager && manager.IsServer)SaveNow();}
    }
}
