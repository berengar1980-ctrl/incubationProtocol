using UnityEngine;
namespace SurvivalWorld
{
    [RequireComponent(typeof(Camera))]
    public sealed class TacticalCamera : MonoBehaviour
    {
        public static TacticalCamera Instance { get; private set; }
        public Transform target;
        [Range(30,75)] public float pitch=53;
        public float yaw=35, distance=17, minDistance=3, maxDistance=210;
        public bool orthographic;
        void Awake(){ Instance=this; }
        void OnDestroy(){ if(Instance==this) Instance=null; }
        void LateUpdate()
        {
            if(!target) return;
            yaw+=ControlInput.Rotate*95*Time.unscaledDeltaTime;
            // Full 3–210 m traverse in 18 wheel detents, independent of current distance.
            float scroll=ControlInput.PointerOverHud?0:ControlInput.Zoom;
            distance=Mathf.Clamp(distance*Mathf.Exp(-Mathf.Clamp(scroll,-18,18)*Mathf.Log(maxDistance/minDistance)/18f),minDistance,maxDistance);
            var rot=Quaternion.Euler(pitch,yaw,0);
            var focus=target.position+Vector3.up*1.1f;
            var desired=focus-rot*Vector3.forward*distance;
            // Do not place the camera underground on hills.
            var stream=WorldStreamer.Instance;
            if(stream) desired.y=Mathf.Max(desired.y,stream.world.Height(desired.x,desired.z)+2);
            transform.position=Vector3.Lerp(transform.position,desired,1-Mathf.Exp(-22*Time.unscaledDeltaTime));
            transform.rotation=Quaternion.LookRotation(focus-transform.position,Vector3.up);
            var cam=GetComponent<Camera>(); cam.orthographic=orthographic; cam.orthographicSize=distance*.48f;
        }
        public Vector3 Movement(Vector2 raw) => Quaternion.Euler(0,yaw,0)*new Vector3(raw.x,0,raw.y);
        public Vector2 Aim(Vector3 pos,bool crouched,Vector2 fallback)
        {
            var ray=GetComponent<Camera>().ScreenPointToRay(ControlInput.MousePosition);
            var plane=new Plane(Vector3.up,pos+Vector3.up*PlayerSurvival.AimHeight(crouched));
            if(!plane.Raycast(ray,out float d)) return fallback;
            var v=ray.GetPoint(d)-pos; v.y=0;
            return v.sqrMagnitude>.04f?new Vector2(Mathf.Atan2(v.x,v.z)*Mathf.Rad2Deg,Mathf.Clamp(v.magnitude,PlayerSurvival.MinAimRange,PlayerSurvival.MaxAimRange)):fallback;
        }
    }
}
