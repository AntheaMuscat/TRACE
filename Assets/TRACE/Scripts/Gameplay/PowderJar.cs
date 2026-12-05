using System.Collections.Generic;
using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>Fingerprint powder. Dipping the brush near the jar's mouth loads it.</summary>
    public class PowderJar : MonoBehaviour
    {
        public static readonly List<PowderJar> All = new List<PowderJar>();

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public Vector3 Mouth
        {
            get
            {
                var b = TraceUtil.WorldBounds(transform);
                return new Vector3(b.center.x, b.max.y, b.center.z);
            }
        }
    }
}
