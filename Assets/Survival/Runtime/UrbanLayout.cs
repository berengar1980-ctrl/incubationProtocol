using UnityEngine;
namespace SurvivalWorld
{
    // One hand-designed settlement, entirely in chunk 16/16. All buildings are actual modular interiors.
    public static class UrbanLayout
    {
        public const float CenterX=150, CenterZ=150, Plateau=28;
        static readonly Vector2 Center=new(CenterX,CenterZ);
        public static bool IsUrbanChunk(Vector2Int c)=>c==new Vector2Int(16,16);
        public static bool IsUrban(float x,float z,float margin=0)=>Mathf.Abs(x-CenterX)<115+margin&&Mathf.Abs(z-CenterZ)<110+margin;
        public static float Flatten(float x,float z,float hill)
        {
            float d=Mathf.Max(Mathf.Abs(x-CenterX)-115,Mathf.Abs(z-CenterZ)-110);
            return Mathf.Lerp(Plateau,hill,Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,90,d)));
        }
        public static float RoadDistance(float x,float z)
        {
            // Main road extends to the world edges; the settlement includes a cross road and drive.
            float road=Mathf.Abs(x-150);
            if(x>30&&x<270)road=Mathf.Min(road,Mathf.Abs(z-150));
            if(z>65&&z<235)road=Mathf.Min(road,Mathf.Abs(x-96),Mathf.Abs(x-204));
            return road;
        }
        public static void Populate(WorldDefinition w,Vector2Int c,Transform parent)
        {
            if(!IsUrbanChunk(c))return;
            void P(GameObject prefab,float x,float z,float yaw=0,float scale=1,float lift=0)=>w.Place(prefab,x,z,yaw,parent,scale,lift);
            void B(GameObject prefab,float x,float z,float yaw,int food,int water)
            {
                var building=w.Place(prefab,x,z,yaw,parent);
                if(!building||!building.TryGetComponent<RoofVisibility>(out var roof))return;
                // Front-left interior, beside rather than across the doorway, clear of standard furniture.
                var point=building.transform.TransformPoint(new Vector3(-1.65f,0,-roof.footprint.y*.5f+.95f));
                w.PlaceSupply(point.x,point.z,parent,food,water,0,.65f,.08f);
            }
            GameObject Pick(GameObject[] arr,int i,GameObject fallback)=>arr!=null&&arr.Length>0?arr[i%arr.Length]:fallback;
            // Roads, paved sidewalks and parking. Each road prefab is 12m x 30m.
            for(int z=60;z<=240;z+=30)if(z!=150)P(w.roadStraight,150,z);
            for(int x=60;x<=240;x+=30)if(x!=150&&x!=90&&x!=210)P(w.roadStraight,x,150,90);
            P(w.roadIntersection,150,150);
            for(int z=90;z<=210;z+=30){if(z!=150){P(w.roadStraight,96,z);P(w.roadStraight,204,z);}}
            for(int x=96;x<=204;x+=108)P(w.roadIntersection,x,150);
            // Residential neighbourhood: different floorplans with open front doors.
            for(int i=0;i<4;i++){float z=81+i*16;B(Pick(w.residentialBuildings,i,w.house),116,z,90,1+i%2,2+i%2);B(Pick(w.residentialBuildings,i+1,w.house),78,z,270,2,2);}
            for(int i=0;i<4;i++){float z=181+i*16;B(Pick(w.residentialBuildings,i+2,w.house),116,z,90,2,2+i%2);B(Pick(w.residentialBuildings,i,w.house),78,z,270,1+i%2,3);}
            // Central shops / health post and residential east side.
            B(Pick(w.commercialBuildings,0,w.house),178,119,180,4,6);B(Pick(w.commercialBuildings,1,w.house),178,181,0,2,6);
            B(Pick(w.commercialBuildings,2,w.house),230,130,270,4,4);B(Pick(w.commercialBuildings,0,w.house),230,169,270,4,6);
            B(Pick(w.industrialBuildings,0,w.shed),235,211,270,1,3);
            B(Pick(w.industrialBuildings,1,w.shed),235,86,270,1,3);
            // Safehouse and spawn court on foot, away from chunk edges.
            B(Pick(w.residentialBuildings,0,w.house),126,192,270,3,4);
            P(w.shed,126,207,270);
            w.PlaceSupply(134.5f,197.5f,parent,3,4,1);w.PlaceSupply(132,192,parent,2,3,1);w.PlaceSupply(129,205,parent,2,3,1);w.PlaceSupply(178,126,parent,3,4,1);w.PlaceSupply(178,174,parent,2,4,1);w.PlaceSupply(225,211,parent,1,3,2);
            P(w.pavedLot,173,78);P(w.pavedLot,173,220);
            if(w.vehicles.Length>0){
                for(int i=0;i<4;i++){P(w.vehicles[i%w.vehicles.Length],166+i*4.5f,78,180);P(w.vehicles[(i+2)%w.vehicles.Length],166+i*4.5f,220);}
                P(w.vehicles[0],110,135,90);P(w.vehicles[1%w.vehicles.Length],216,186,180);
            }
            for(int i=0;i<8;i++){P(w.streetLight,142,48+i*30);P(w.streetLight,158,48+i*30,180);}
            // Outdoor training yard with three targets and supply crate.
            P(w.pavedLot,178,250);
            for(int i=0;i<3;i++)P(w.trainingTarget,172+i*6,258,180);
            P(w.supply,169,244);
            // Trees and street furniture break up the road grid.
            for(int i=0;i<8;i++){P(w.tree,57,65+i*24,0,.8f);P(w.tree,253,65+i*24,0,.85f);}
            for(int i=0;i<4;i++)P(Pick(w.streetProps,i,null),140,76+i*48,90);
        }
    }
}
