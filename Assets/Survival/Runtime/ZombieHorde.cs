using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SurvivalWorld
{
    // Crowd members are server-side data, not GameObjects, NetworkObjects, controllers or skeletons.
    // The local view draws batches of pre-baked poses from the existing zombie model.
    internal sealed class ZombieHorde
    {
        internal sealed class Member
        {
            public int id;
            public Vector3 position,offset;
            public float yaw,health=65,speed;
            public bool runner,promoted,dead;
            public byte gait;
            public Group group;
        }
        internal sealed class Group
        {
            public Vector3 center,goal;
            public int shot;
            public readonly List<Member> members=new();
        }
        sealed class View
        {
            public Vector3 position,target;
            public float yaw,targetYaw;
            public byte gait;
            public int seen;
        }
        readonly ZombieDirector director;
        readonly List<Group> groups=new();
        readonly Dictionary<int,Member> members=new();
        readonly Dictionary<int,View> views=new();
        readonly List<int> remove=new();
        readonly List<Matrix4x4>[] batches=new List<Matrix4x4>[13];
        readonly Mesh[] poses=new Mesh[13];
        readonly Matrix4x4[] drawMatrices=new Matrix4x4[192];
        Material[] materials;
        GameObject baker;
        ZombieMotion bakeMotion;
        SkinnedMeshRenderer bakeSkin;
        int baked,sequence,nextId;
        float nextWave,stepAt;
        bool bakeFailed,instancingFailed;
        public int Count {get {int n=0;foreach(var m in members.Values)if(!m.dead)n++;return n;}}
        public int CountVisible(Vector3 player)
        {
            int n=0;float r=director.ViewRadius;
            foreach(var v in views.Values)if(Flat(v.position-player).sqrMagnitude<=r*r)n++;
            return n;
        }
        public ZombieHorde(ZombieDirector owner)
        {
            director=owner;
            for(int i=0;i<batches.Length;i++)batches[i]=new List<Matrix4x4>(32);
        }

        public void OnShot(Vector3 origin,int shot,int limit)
        {
            if(bakeFailed&&baked==0)return;
            foreach(var group in groups)
            {
                bool heard=false;
                foreach(var m in group.members)
                    if(!m.dead&&!m.promoted&&Flat(m.position-origin).sqrMagnitude<=director.GunshotRadius*director.GunshotRadius)
                    {heard=true;break;}
                if(heard){group.goal=origin;group.shot=shot;}
            }
            // One wave, not a new horde for every bullet. Groups are staged outside the danger bubble.
            if(director.GunshotRadius<60f||Time.time<nextWave||Count>=limit||groups.Count>=8)return;
            nextWave=Time.time+55f;
            int remaining=Mathf.Min(limit-Count,96);
            for(int g=0;g<3&&remaining>0&&groups.Count<8;g++)
            {
                int wanted=Mathf.Min(32,remaining);
                var group=new Group{goal=origin,shot=shot};
                float angle=UnityEngine.Random.Range(0f,360f);
                Vector3 center=default;bool found=false;
                for(int attempt=0;attempt<12;attempt++)
                {
                    var dir=Quaternion.Euler(0,angle+attempt*30,0)*Vector3.forward;
                    var point=origin+dir*UnityEngine.Random.Range(53f,Mathf.Max(54f,director.GunshotRadius-9f));
                    if(director.TryCrowdGround(point,out center)&&director.NearestLivingPlayer(center)>40f&&
                        !NearOtherGroup(center)){found=true;break;}
                }
                if(!found)continue;
                group.center=center;
                for(int i=0;i<wanted;i++)
                {
                    bool ok=false;Vector3 pos=default,offset=default;
                    for(int attempt=0;attempt<5;attempt++)
                    {
                        var r=UnityEngine.Random.insideUnitCircle*7.5f;
                        offset=new Vector3(r.x,0,r.y);
                        if(Flat(offset).sqrMagnitude<.3f)continue;
                        if(director.TryCrowdGround(center+offset,out pos)&&!TooClose(group,pos)){ok=true;break;}
                    }
                    if(!ok)continue;
                    bool runner=UnityEngine.Random.value<.32f;
                    var m=new Member{id=++nextId,group=group,position=pos,offset=offset,runner=runner,
                        speed=runner?UnityEngine.Random.Range(2.4f,3.2f):UnityEngine.Random.Range(.48f,.78f),yaw=angle+180f};
                    members.Add(m.id,m);group.members.Add(m);remaining--;
                }
                if(group.members.Count>0)groups.Add(group);
            }
        }
        bool NearOtherGroup(Vector3 point)
        {
            foreach(var g in groups)if(Flat(g.center-point).sqrMagnitude<18f*18f)return true;
            return false;
        }
        static bool TooClose(Group g,Vector3 position)
        {
            foreach(var m in g.members)if(Flat(m.position-position).sqrMagnitude<1.05f*1.05f)return true;
            return false;
        }
        static Vector3 Flat(Vector3 v){v.y=0;return v;}
        public bool Step()
        {
            if(Time.time<stepAt)return false;
            float dt=stepAt>0?Mathf.Clamp(Time.time-stepAt+.25f,.10f,.5f):.25f;stepAt=Time.time+.25f;
            for(int gi=groups.Count-1;gi>=0;gi--)
            {
                var g=groups[gi];Vector3 sum=Vector3.zero;int n=0;bool hasPromoted=false;
                foreach(var m in g.members)
                {
                    if(m.dead)continue;
                    if(m.promoted){hasPromoted=true;continue;}
                    sum+=m.position;n++;
                }
                if(n==0||(!hasPromoted&&director.NearestLivingPlayer(sum/n)>200f))
                {
                    // Finished/abandoned waves do not accumulate unlimited data.
                    if(!hasPromoted){foreach(var m in g.members)members.Remove(m.id);groups.RemoveAt(gi);}
                    continue;
                }
                g.center=sum/n;
                if(director.NearestLivingPlayer(g.center)>director.ViewRadius+35f)continue;
                // One route per group. Individuals only advance toward that route plus their offset.
                Vector3 waypoint=director.InvestigationWaypoint(g.center,g.goal);
                foreach(var m in g.members)
                {
                    if(m.dead||m.promoted)continue;
                    m.gait=0;
                    float distance=director.NearestLivingPlayer(m.position);
                    // The nearby full-agent budget handles actual attacks and collisions.
                    // A wave queues outside melee range instead of walking through a player.
                    if(distance<13f)continue;
                    Vector3 delta=Flat(waypoint+m.offset*.65f-m.position);
                    if(delta.sqrMagnitude<1.5f*1.5f)continue;
                    // Cheap group-local separation. No individual physics broadphase or path search.
                    Vector3 separation=Vector3.zero;
                    foreach(var other in g.members)
                    {
                        if(other==m||other.dead||other.promoted)continue;
                        var away=Flat(m.position-other.position);float sq=away.sqrMagnitude;
                        if(sq>.001f&&sq<1f)separation+=away*(1f-Mathf.Sqrt(sq))/Mathf.Sqrt(sq);
                    }
                    Vector3 step=(delta.normalized+Vector3.ClampMagnitude(separation,1f)*.65f).normalized*Mathf.Min(delta.magnitude,m.speed*dt);
                    if(!director.TryCrowdGround(m.position+step,out var next))
                    {
                        if(!director.TryCrowdGround(m.position+Quaternion.Euler(0,(m.id%2==0?65f:-65f),0)*step,out next)&&
                           !director.TryCrowdGround(m.position+Quaternion.Euler(0,(m.id%2==0?-65f:65f),0)*step,out next))continue;
                    }
                    var move=Flat(next-m.position);
                    if(move.sqrMagnitude<.0001f)continue;
                    m.yaw=Mathf.Atan2(move.x,move.z)*Mathf.Rad2Deg;
                    m.position=next;m.gait=(byte)(m.runner?2:1);
                }
            }
            return true;
        }
        public Member PromotionCandidate()
        {
            Member best=null;float nearest=23f;
            foreach(var m in members.Values)
            {
                if(m.promoted||m.dead)continue;
                float d=director.NearestLivingPlayer(m.position);
                if(d<nearest&&director.CanPromoteCrowd(m.position)){nearest=d;best=m;}
            }
            return best;
        }
        public void MarkPromoted(Member m){m.promoted=true;views.Remove(m.id);}
        public void Demote(int id,Vector3 position,float yaw,float health)
        {
            if(!members.TryGetValue(id,out var m)||m.dead)return;
            m.position=position;m.yaw=yaw;m.health=health;m.promoted=false;
        }
        public void MarkDead(int id)
        {
            if(members.TryGetValue(id,out var m)){m.dead=true;m.promoted=false;}
            views.Remove(id);
        }
        public bool TryHit(Vector3 start,Vector3 direction,float limit,float damage,out float distance)
        {
            Member best=null;distance=limit;
            foreach(var m in members.Values)
            {
                if(m.dead||m.promoted)continue;
                // Approximate a distant zombie's body by a small vertical capsule of two spheres.
                for(int i=0;i<3;i++)
                {
                    var center=m.position+Vector3.up*(.38f+i*.51f);
                    var rel=center-start;float t=Vector3.Dot(rel,direction);
                    if(t<0||t>distance+.43f)continue;
                    float perpendicular=rel.sqrMagnitude-t*t;
                    if(perpendicular>.43f*.43f)continue;
                    float entry=Mathf.Max(0,t-Mathf.Sqrt(Mathf.Max(0,.43f*.43f-perpendicular)));
                    if(entry<distance){distance=entry;best=m;}
                }
            }
            if(best==null)return false;
            best.health-=damage;
            if(best.health<=0)
            {
                MarkDead(best.id);
                director.AddCrowdCorpse(best.position,Quaternion.Euler(0,best.yaw,0),best.runner);
            }
            return true;
        }
        public void Snapshot(Vector3 player,out int[] ids,out Vector3[] positions,out float[] yaw,out byte[] gait)
        {
            var a=new List<int>();var b=new List<Vector3>();var c=new List<float>();var d=new List<byte>();
            float range=director.ViewRadius+3f;
            foreach(var m in members.Values)
            {
                if(m.dead||m.promoted||Flat(m.position-player).sqrMagnitude>range*range)continue;
                a.Add(m.id);b.Add(m.position);c.Add(m.yaw);d.Add(m.gait);
            }
            ids=a.ToArray();positions=b.ToArray();yaw=c.ToArray();gait=d.ToArray();
        }
        public void Receive(int[] ids,Vector3[] positions,float[] yaw,byte[] gait)
        {
            if(ids==null||positions==null||yaw==null||gait==null||ids.Length!=positions.Length||ids.Length!=yaw.Length||ids.Length!=gait.Length||ids.Length>192)return;
            sequence++;
            for(int i=0;i<ids.Length;i++)
            {
                if(!views.TryGetValue(ids[i],out var v))
                {v=new View{position=positions[i],yaw=yaw[i]};views.Add(ids[i],v);}
                v.target=positions[i];v.targetYaw=yaw[i];v.gait=gait[i];v.seen=sequence;
            }
            remove.Clear();foreach(var pair in views)if(pair.Value.seen!=sequence)remove.Add(pair.Key);
            foreach(var id in remove)views.Remove(id);
        }
        public void Reset()
        {
            groups.Clear();members.Clear();views.Clear();nextWave=stepAt=0;nextId=sequence=0;
        }
        public void Dispose()
        {
            Reset();
            if(baker)UnityEngine.Object.Destroy(baker);
            foreach(var mesh in poses)if(mesh)UnityEngine.Object.Destroy(mesh);
            if(materials!=null)foreach(var mat in materials)if(mat)UnityEngine.Object.Destroy(mat);
        }
        void WarmOnePose()
        {
            if(bakeFailed||baked>=poses.Length)return;
            try
            {
                if(!baker)
                {
                    if(!director.zombiePrefab)return;
                    var sourceMotion=director.zombiePrefab.GetComponent<ZombieMotion>();
                    var sourceSkin=director.zombiePrefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
                    if(!sourceMotion||!sourceSkin)throw new InvalidOperationException("Zombie mesh/animation unavailable");
                    // Clone only the visual hierarchy, not the network prefab or its controller.
                    baker=UnityEngine.Object.Instantiate(sourceSkin.gameObject,Vector3.zero,Quaternion.identity);
                    baker.name="Temporary zombie crowd bake";baker.hideFlags=HideFlags.HideAndDontSave;
                    bakeSkin=baker.GetComponent<SkinnedMeshRenderer>();
                    bakeSkin.enabled=false;
                    bakeMotion=baker.AddComponent<ZombieMotion>();
                    bakeMotion.manifest=sourceMotion.manifest;bakeMotion.samples=sourceMotion.samples;bakeMotion.bones=bakeSkin.bones;
                    bakeMotion.Initialize();
                    if(!bakeMotion.Ready)throw new InvalidOperationException("Zombie crowd skeleton unavailable");
                    var source=bakeSkin.sharedMaterials;materials=new Material[source.Length];
                    for(int i=0;i<source.Length;i++)materials[i]=new Material(source[i]){enableInstancing=true};
                }
                int gait=baked==0?0:baked<=6?1:2;
                int clip=bakeMotion.Find(gait==0?"zombie idle":gait==1?"walking":"zombie running");
                if(clip<0)throw new InvalidOperationException("Zombie crowd clip missing");
                float phase=gait==0?0:(baked-1)%6/6f;
                bakeMotion.SampleImmediate(clip,phase);
                var mesh=new Mesh{name="Zombie crowd pose "+baked};
                try{bakeSkin.BakeMesh(mesh);mesh.RecalculateBounds();}
                catch{UnityEngine.Object.Destroy(mesh);throw;}
                if(mesh.vertexCount==0){UnityEngine.Object.Destroy(mesh);throw new InvalidOperationException("Empty zombie crowd mesh");}
                poses[baked++]=mesh;
                if(baked==poses.Length){UnityEngine.Object.Destroy(baker);baker=null;}
            }
            catch(Exception e)
            {
                bakeFailed=true;if(baker)UnityEngine.Object.Destroy(baker);
                if(baked==0)Reset();
                Debug.LogError("Zombie-Horde Mesh: "+e.Message);
            }
        }
        public void Draw(Vector3 player)
        {
            WarmOnePose();
            if(baked==0||materials==null||views.Count==0)return;
            foreach(var batch in batches)batch.Clear();
            float limit=director.ViewRadius*director.ViewRadius;
            foreach(var pair in views)
            {
                var v=pair.Value;
                v.position=Vector3.Lerp(v.position,v.target,1f-Mathf.Exp(-11f*Time.deltaTime));
                v.yaw=Mathf.LerpAngle(v.yaw,v.targetYaw,1f-Mathf.Exp(-13f*Time.deltaTime));
                if(Flat(v.position-player).sqrMagnitude>limit)continue;
                int frame=v.gait==0?0:v.gait==1?1+(Mathf.FloorToInt(Time.time*4f)+pair.Key)%6:7+(Mathf.FloorToInt(Time.time*7.5f)+pair.Key)%6;
                if(!poses[frame])frame=0;
                batches[frame].Add(Matrix4x4.TRS(v.position,Quaternion.Euler(0,v.yaw,0),Vector3.one));
            }
            for(int frame=0;frame<batches.Length;frame++)
            {
                var batch=batches[frame];if(batch.Count==0||!poses[frame])continue;
                int count=Mathf.Min(drawMatrices.Length,batch.Count);
                for(int i=0;i<count;i++)drawMatrices[i]=batch[i];
                for(int sub=0;sub<poses[frame].subMeshCount&&sub<materials.Length;sub++)
                {
                    var rp=new RenderParams(materials[sub]){shadowCastingMode=ShadowCastingMode.Off,receiveShadows=false,lightProbeUsage=LightProbeUsage.Off,
                        worldBounds=new Bounds(player,new Vector3(180,100,180))};
                    if(SystemInfo.supportsInstancing&&!instancingFailed)
                    {
                        try{Graphics.RenderMeshInstanced(rp,poses[frame],sub,drawMatrices,count);continue;}
                        catch(Exception e){instancingFailed=true;Debug.LogWarning("Zombie-Horde: GPU-Instancing nicht verfügbar: "+e.Message);}
                    }
                    // Rare non-instancing fallback: draw the same shared poses without GameObjects.
                    for(int i=0;i<count;i++)Graphics.RenderMesh(rp,poses[frame],sub,drawMatrices[i]);
                }
            }
        }
    }
}
