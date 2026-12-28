using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Netcode;

namespace SurvivalWorld.Editor
{
    public static class ProjectChecks
    {
        [MenuItem("Survival/Projekt prüfen")]
        public static void Check()
        {
            int errors=0;
            void Assert(bool ok,string msg){if(!ok){errors++;Debug.LogError("Survival: "+msg);}}
            var w=AssetDatabase.LoadAssetAtPath<WorldDefinition>(ProjectSetup.WorldPath);
            Assert(w,"World.asset fehlt; Setup ausführen.");
            Assert(GraphicsSettings.defaultRenderPipeline!=null,"URP nicht gesetzt.");
            Assert(System.IO.File.Exists(ProjectSetup.ScenePath),"Hauptszene fehlt.");
            Assert(WorldDefinition.Count*WorldDefinition.CellSize==16000,"Weltgröße falsch.");
            Assert(WorldDefinition.Cell(new Vector3(-8000,0,-8000))==Vector2Int.zero,"Linke Weltgrenze.");
            Assert(WorldDefinition.Cell(new Vector3(8000,0,8000))==new Vector2Int(31,31),"Rechte Weltgrenze.");
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(ProjectSetup.Root+"/Prefabs/Player.prefab");
            Assert(prefab&&prefab.GetComponent<NetworkObject>()&&prefab.GetComponent<PlayerSurvival>(),"Spieler-Prefab unvollständig.");
            if(prefab)
            {
                var c=prefab.GetComponent<PlayerCombat>();var rig=prefab.GetComponent<BakedMotion>();
                Assert(c&&c.weapons.Length==4&&!c.weapons[0].root&&c.weapons[1].root&&c.weapons[2].muzzle&&c.weapons[3].muzzle,"Waffen-Setup fehlt.");
                var appearance=prefab.GetComponentInChildren<CharacterAppearance>(true);
                Assert(appearance&&appearance.hoodDown&&appearance.hoodUp&&appearance.cap&&appearance.neutralTexture,"Charaktervarianten fehlen.");
                Assert(rig&&rig.manifest&&rig.samples&&rig.model,"V9 Animationsdaten fehlen.");
                if(rig&&rig.manifest&&rig.samples){
                    var data=JsonUtility.FromJson<BakedMotion.Library>(rig.manifest.text);
                    Assert(data.bones.Length==51&&data.clips.Length==301,"V9 Bibliothek unvollständig.");
                    foreach(var slot in data.slots)Assert(slot.index>=-1&&slot.index<data.clips.Length,"Ungültige Rolle "+slot.id);
                    int byteCount=rig.samples.bytes.Length;
                    foreach(var clip in data.clips)Assert((clip.offset+clip.frames*(data.bones.Length*4+3))*2<=byteCount,"Clip außerhalb Sample-Daten: "+clip.name);
                }
            }
            if(w)
            {
                Assert(w.roadStraight&&w.roadIntersection&&w.vehicles.Length>=6&&w.residentialBuildings.Length>=3&&w.commercialBuildings.Length>=3&&w.industrialBuildings.Length>=2,"Urban-Prefabs fehlen.");
                Assert(w.trainingTarget&&w.streetLight,"Stadt-Props fehlen.");
                Assert(w.house&&w.shed&&w.tree&&w.supply,"Welt-Prefabs fehlen.");
                var a=w.CreateTerrain(new Vector2Int(15,16));var b=w.CreateTerrain(new Vector2Int(16,16));
                try
                {
                    var r=WorldDefinition.Resolution;
                    var left=a.GetHeights(r-1,0,1,r);var right=b.GetHeights(0,0,1,r);
                    for(int i=0;i<r;i++)Assert(Mathf.Abs(left[i,0]-right[i,0])<.0001f,"Terrain-Kante "+i);
                    Assert(a.size==new Vector3(500,220,500),"Terrain-Größe falsch.");
                }
                finally{Object.DestroyImmediate(a);Object.DestroyImmediate(b);}
            }
            if(errors==0)Debug.Log("Survival: Editor-Strukturprüfung erfolgreich. Jetzt Play-Mode und Netzwerk testen.");
            else Debug.LogError($"Survival: {errors} Prüfungen fehlgeschlagen.");
        }
    }
}
