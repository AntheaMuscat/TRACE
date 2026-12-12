using System.Collections.Generic;
using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>
    /// The forensic scale. Close-up photos only count when one is beside the evidence:
    /// within <see cref="CloseUpRadius"/> sideways, and up to <see cref="MaxHeightGap"/> below or
    /// above it (so a ruler on the sill or floor counts for a trace on the wall above it).
    /// </summary>
    public class ScaleRuler : MonoBehaviour
    {
        public const float CloseUpRadius = 0.3f;
        public const float MaxHeightGap = 0.8f;

        static readonly List<ScaleRuler> s_All = new List<ScaleRuler>();
        Renderer m_Renderer;

        void Awake() { m_Renderer = GetComponent<Renderer>(); }
        void OnEnable() { s_All.Add(this); }
        void OnDisable() { s_All.Remove(this); }

        Vector3 Center => m_Renderer != null ? m_Renderer.bounds.center : transform.position;

        public static bool IsNear(Vector3 point, float radius)
        {
            foreach (var r in s_All)
            {
                Vector3 d = r.Center - point;
                if (Mathf.Abs(d.y) > MaxHeightGap) continue;
                d.y = 0f;
                if (d.magnitude <= radius) return true;
            }
            return false;
        }
    }
}
