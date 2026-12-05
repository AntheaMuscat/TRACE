using System.Collections.Generic;
using Trace.Core;
using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>
    /// A trace that is invisible until lit by the ALS torch. After half a second of
    /// exposure it stays revealed and counts as found.
    /// </summary>
    public class HiddenTrace : MonoBehaviour
    {
        public static readonly List<HiddenTrace> All = new List<HiddenTrace>();

        public bool Revealed { get; private set; }
        public float revealTime = 0.5f;

        Renderer[] m_Renderers;
        float m_Exposure;
        bool m_LitThisFrame;

        void Awake()
        {
            m_Renderers = GetComponentsInChildren<Renderer>();
            SetVisible(false);
        }

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public Vector3 Center => m_Renderers.Length > 0 ? m_Renderers[0].bounds.center : transform.position;

        /// <summary>Called every frame the ALS beam covers this trace.</summary>
        public void Expose(float dt)
        {
            m_LitThisFrame = true;
            SetVisible(true);
            if (Revealed) return;

            m_Exposure += dt;
            if (m_Exposure >= revealTime)
            {
                Revealed = true;
                var item = GetComponent<EvidenceItem>();
                var pm = ProcedureManager.Instance;
                if (item != null && pm != null && !item.Discovered)
                    pm.TryAction(ProcedureAction.DiscoverItem, item);
            }
        }

        void LateUpdate()
        {
            if (!Revealed && !m_LitThisFrame)
                SetVisible(false);
            m_LitThisFrame = false;
        }

        void SetVisible(bool v)
        {
            foreach (var r in m_Renderers)
                if (r.enabled != v) r.enabled = v;
        }
    }
}
