using System.Collections.Generic;
using UnityEngine;
namespace SurvivalWorld
{
    public sealed class SupplyPoint : MonoBehaviour
    {
        static readonly HashSet<SupplyPoint> active=new();
        public int food=1, water=1, scrap=2;
        void OnEnable()=>active.Add(this);
        void OnDisable()=>active.Remove(this);
        public static SupplyPoint Nearest(Vector3 p,float range=3)
        {
            SupplyPoint best=null; float dist=range*range;
            foreach(var s in active)
            {
                if(!s) continue;
                float d=(s.transform.position-p).sqrMagnitude;
                if(d<dist){best=s;dist=d;}
            }
            return best;
        }
    }
}
