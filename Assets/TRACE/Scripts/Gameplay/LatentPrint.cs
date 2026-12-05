using System.Collections.Generic;
using Trace.Core;
using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>
    /// A latent fingerprint on a surface. Brushing with a loaded powder brush develops it
    /// gradually; brushing on after it is developed over-powders it and spoils the ridges.
    /// </summary>
    [RequireComponent(typeof(EvidenceItem))]
    public class LatentPrint : MonoBehaviour
    {
        public static readonly List<LatentPrint> All = new List<LatentPrint>();

        public float developRate = 0.6f;
        public float overPowderTime = 1.5f;

        public float Development { get; private set; }
        public bool IsDeveloped => Development >= 1f;
        public bool Lifted { get; private set; }
        public EvidenceItem Item { get; private set; }

        Renderer m_Renderer;
        Material m_Material;
        float m_Over, m_Cooldown;
        bool m_OverFlagged;

        void Awake()
        {
            Item = GetComponent<EvidenceItem>();
            m_Renderer = GetComponent<Renderer>();
            m_Material = TraceUtil.TransparentUnlit(TraceUtil.Fingerprint(), Color.white);
            if (m_Renderer != null) m_Renderer.material = m_Material;
            UpdateVisual();
        }

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public Vector3 Center => m_Renderer != null ? m_Renderer.bounds.center : transform.position;

        void Update()
        {
            if (m_Cooldown > 0f) m_Cooldown -= Time.deltaTime;
        }

        /// <summary>Called by the brush every frame it sweeps across this print.</summary>
        public void Brush(float dt)
        {
            var pm = ProcedureManager.Instance;
            if (Lifted || pm == null || m_Cooldown > 0f) return;

            if (!IsDeveloped)
            {
                Development = Mathf.Min(1f, Development + dt * developRate);
                if (IsDeveloped && !pm.TryAction(ProcedureAction.DevelopPrint, Item))
                {
                    Development = 0.3f;
                    m_Cooldown = 2f;
                }
            }
            else
            {
                m_Over += dt;
                if (m_Over > overPowderTime && !m_OverFlagged)
                {
                    m_OverFlagged = true;
                    pm.Flag(MistakeType.OverPowdered, Item, "Too much powder: the ridge detail is filling in.", ProcedureAction.DevelopPrint);
                }
            }
            UpdateVisual();
        }

        public void MarkLifted()
        {
            Lifted = true;
            UpdateVisual();
        }

        void UpdateVisual()
        {
            Color c;
            if (Lifted) c = new Color(0.3f, 0.3f, 0.3f, 0.12f);
            else if (m_OverFlagged) c = new Color(0.45f, 0.45f, 0.45f, 0.95f);
            else c = new Color(0.08f, 0.08f, 0.08f, 0.12f + 0.85f * Development);
            m_Material.SetColor("_BaseColor", c);
        }
    }
}
