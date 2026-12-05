using System.Collections.Generic;
using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>The forensic scale. Close-up photos only count when one is beside the evidence.</summary>
    public class ScaleRuler : MonoBehaviour
    {
        static readonly List<ScaleRuler> s_All = new List<ScaleRuler>();
        Renderer m_Renderer;

        void Awake() { m_Renderer = GetComponent<Renderer>(); }
        void OnEnable() { s_All.Add(this); }
        void OnDisable() { s_All.Remove(this); }

        Vector3 Center => m_Renderer != null ? m_Renderer.bounds.center : transform.position;

        public static bool IsNear(Vector3 point, float radius)
        {
            foreach (var r in s_All)
                if (Vector3.Distance(r.Center, point) <= radius)
                    return true;
            return false;
        }
    }
}
