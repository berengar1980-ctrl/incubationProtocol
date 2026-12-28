using UnityEngine;
namespace SurvivalWorld
{
    public sealed class RoofVisibility : MonoBehaviour
    {
        public Renderer[] roofRenderers,wallRenderers;
        bool previous;int previousSide=-1;
        public Vector2 footprint=new(8,6);
        void LateUpdate()
        {
            var camera=TacticalCamera.Instance;
            bool hide=false;
            if(camera && camera.target)
            {
                var v=transform.InverseTransformPoint(camera.target.position);
                hide=Mathf.Abs(v.x)<footprint.x/2+.5f && Mathf.Abs(v.z)<footprint.y/2+.5f && v.y<3;
            }
            int side=-1;
            if(hide&&camera){var p=transform.InverseTransformPoint(camera.transform.position);side=Mathf.Abs(p.x/footprint.x)>Mathf.Abs(p.z/footprint.y)?(p.x>0?0:1):(p.z>0?2:3);}
            if(hide==previous&&side==previousSide)return;previous=hide;previousSide=side;
            foreach(var r in roofRenderers)if(r)r.enabled=!hide;
            if(wallRenderers!=null)foreach(var r in wallRenderers)if(r){
                var p=transform.InverseTransformPoint(r.transform.position);
                bool near=side==0&&p.x>footprint.x*.45f||side==1&&p.x< -footprint.x*.45f||side==2&&p.z>footprint.y*.45f||side==3&&p.z< -footprint.y*.45f;
                r.enabled=!hide||!near; // only visual cutaway; physical walls remain solid
            }
        }
    }
}
