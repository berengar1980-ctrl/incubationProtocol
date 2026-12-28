"""Offline checks for native v9 clip data and generated source meshes. Python standard library only."""
import json, struct, pathlib, re, math, sys
P=pathlib.Path(__file__).resolve().parents[1]
S=P/'Assets/Survival/Source'
a=json.loads((S/'Motion.json').read_text()); raw=(S/'Motion.bytes').read_bytes()
assert len(a['bones'])==51 and len(a['clips'])==301
roles={r['id']:r['index'] for r in a['slots']}
assert len(roles)==140
assert sum(v<0 for v in roles.values())==1 and roles['pistol.reload']==-1
for family in ('free','knife','pistol','rifle'):
    for mode in ('walk','run'):
        for d in range(8): assert roles[f'{family}.{mode}.{d}']>=0
    if family!='knife':
        for d in range(8):assert roles[f'{family}.crouch.{d}']>=0
    assert roles[f'{family}.idle']>=0
assert a['clips'][roles['pistol.walk.0']]['pack']=='Pistol Walk Correction v9'
for k in ('pistol.fire','rifle.fire'):assert a['clips'][roles[k]]['additiveRecoil']
for k in ('pistol.jump','pistol.jumpRun','rifle.jumpUp','rifle.jumpWalk','rifle.jumpRun','knife.attack','knife.attack2'):assert roles[k]>=0
offset=0
for c in a['clips']:
    assert c['offset']==offset and c['frames']>=2 and c['duration']>0
    assert len(c['groundFrames']) in (0,c['frames'])
    n=c['frames']*51*4
    q=struct.unpack_from('<'+'h'*n,raw,offset*2)
    for i in range(0,n,4):
        norm=sum(x*x for x in q[i:i+4])/32767**2
        assert .98<norm<1.02,(c['name'],i,norm)
    offset+=c['frames']*(51*4+3)
assert offset*2==len(raw)
print('OK: 301 Clips, 51 Knochen, 140 Rollen, alle Quaternionen und Offsets; 8 Richtungen pro Bewegungsmodus.')
for name in ('urban','cap','Messer','ZC57','MGP7'):
    d=json.loads((S/(name+'.json')).read_text())
    for i,n in enumerate(d['nodes']):
        assert n['parent']<len(d['nodes']) and n['parent']!=i
        assert n['mesh']<len(d['meshes']) and n['skin']<len(d['skins'])
    for m in d['meshes']:
        n=len(m['vertices'])//3
        assert len(m['normals'])==3*n and len(m['uv'])==2*n and max(m['indices'])<n
        assert all(math.isfinite(x) for x in m['vertices']+m['normals']+m['uv'])
        if m['weights']:
            assert len(m['weights'])==len(m['joints'])==n*4
            assert all(abs(sum(m['weights'][i:i+4])-1)<.001 for i in range(0,n*4,4))
    if name=='urban':assert set(a['bones'])<=set(n['name'] for n in d['nodes'])
    print('OK:',name,len(d['meshes']),'Meshes')
assert not list((P/'Assets').glob('SimplePoly*'))
assert not list((P/'Assets/Survival').glob('Mixamo*'))
assert 'digit4Key' in (P/'Assets/Survival/Runtime/ControlInput.cs').read_text()
assert 'digit5Key' not in (P/'Assets/Survival/Runtime/ControlInput.cs').read_text()
assert 'new Vector3(x,Height(x,196)' in (P/'Assets/Survival/Runtime/WorldDefinition.cs').read_text()
print('OK: City-Asset aus Assets entfernt; 4 Waffenslots; Spawn in Chunk 16/16.')
print('Unity-Kompilierung, Rendering, Physik und Multiplayer: hier nicht ausführbar.')
