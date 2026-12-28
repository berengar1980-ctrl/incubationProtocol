using UnityEngine;
namespace SurvivalWorld
{
    // Cosmetic only; distant streetlights do not consume dynamic-light slots.
    public sealed class LocalStreetLight : MonoBehaviour
    {
        public Light lamp;
        float nextCheck;
        void Update()
        {
            if(!lamp||Time.unscaledTime<nextCheck)return;
            nextCheck=Time.unscaledTime+.5f;
            var cam=TacticalCamera.Instance;var session=GameSession.Instance;
            bool night=session&&session.IsSpawned&&(session.Hours.Value<6.8f||session.Hours.Value>18.3f);
            lamp.enabled=night&&cam&&(cam.transform.position-transform.position).sqrMagnitude<65*65;
        }
    }
}
