using Trace.Core;
using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>
    /// Powder brush. Touch the powder jar to load it, then sweep it lightly across a
    /// latent print to develop it. Powder runs out and needs reloading.
    /// </summary>
    public class FingerprintBrush : MonoBehaviour
    {
        public float loadDistance = 0.09f;
        public float brushDistance = 0.06f;
        public float minSpeed = 0.03f;
        public float powderPerSecond = 0.25f;

        public float Powder { get; private set; }

        Renderer m_Bristles;
        Color m_BaseColor;
        Vector3 m_LastTip;
        AudioSource m_Audio;

        void Awake()
        {
            m_Bristles = TraceUtil.FindRenderer(transform, "FingerprintBrush_Bristles");
            TraceUtil.PointingGrip(GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(), Tip);
            if (m_Bristles != null) m_BaseColor = m_Bristles.material.color;
            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.spatialBlend = 1f;
            m_Audio.clip = TraceUtil.Tone("Load", 660f, 0.08f);
        }

        Vector3 Tip => m_Bristles != null ? m_Bristles.bounds.center : transform.position;

        void Update()
        {
            Vector3 tip = Tip;
            float speed = Time.deltaTime > 0f ? (tip - m_LastTip).magnitude / Time.deltaTime : 0f;
            m_LastTip = tip;

            foreach (var jar in PowderJar.All)
            {
                if (Vector3.Distance(tip, jar.Mouth) <= loadDistance)
                {
                    if (Powder < 0.5f) m_Audio.Play();
                    Powder = 1f;
                }
            }

            if (Powder > 0f && speed >= minSpeed)
            {
                LatentPrint nearest = null;
                float best = brushDistance;
                foreach (var p in LatentPrint.All)
                {
                    float d = Vector3.Distance(tip, p.Center);
                    if (d < best) { best = d; nearest = p; }
                }
                if (nearest != null)
                {
                    nearest.Brush(Time.deltaTime);
                    Powder = Mathf.Max(0f, Powder - powderPerSecond * Time.deltaTime);
                    if (Powder <= 0f && ProcedureManager.Instance != null)
                        ProcedureManager.Instance.Info("The brush is out of powder. Touch it to the powder jar again.");
                }
            }

            if (m_Bristles != null)
                m_Bristles.material.color = Color.Lerp(m_BaseColor, new Color(0.02f, 0.02f, 0.02f), Powder);
        }
    }
}
