using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>Alternates a red and a blue light, like a police beacon outside the cordon.</summary>
    public class PoliceLightFlasher : MonoBehaviour
    {
        public Light red;
        public Light blue;
        public float interval = 0.45f;
        public float intensity = 3f;

        void Update()
        {
            bool phase = Mathf.Repeat(Time.time, interval * 2f) < interval;
            // a quick double flash on each side reads as an emergency beacon
            float t = Mathf.Repeat(Time.time, interval) / interval;
            float pulse = (t < 0.25f || (t > 0.4f && t < 0.6f)) ? 1f : 0.1f;
            if (red != null) red.intensity = phase ? intensity * pulse : 0f;
            if (blue != null) blue.intensity = phase ? 0f : intensity * pulse;
        }
    }
}
