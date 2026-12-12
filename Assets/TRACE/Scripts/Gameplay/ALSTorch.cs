using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Trace.Gameplay
{
    /// <summary>
    /// Alternate light source. Pull the trigger while holding it to switch the blue
    /// beam on or off; hidden traces inside the beam are revealed.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class ALSTorch : MonoBehaviour
    {
        public float range = 3f;
        public float halfAngle = 22f;
        public Color beamColor = new Color(0.35f, 0.45f, 1f);

        XRGrabInteractable m_Grab;
        Light m_Beam;
        Renderer m_Lens;
        Color m_LensBase;
        bool m_On;

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            m_Lens = TraceUtil.FindRenderer(transform, "ALSTorch_Lens");
            var body = GetComponent<Renderer>();

            Vector3 lensPos = m_Lens != null ? m_Lens.bounds.center : transform.position;
            Vector3 dir = body != null ? (lensPos - body.bounds.center).normalized : transform.forward;
            if (dir.sqrMagnitude < 0.01f) dir = transform.forward;
            TraceUtil.PointingGrip(m_Grab, lensPos);

            var go = new GameObject("ALS Beam");
            go.transform.SetParent(transform, false);
            go.transform.position = lensPos;
            go.transform.rotation = Quaternion.LookRotation(dir);
            m_Beam = go.AddComponent<Light>();
            m_Beam.type = LightType.Spot;
            m_Beam.color = beamColor;
            m_Beam.intensity = 4f;
            m_Beam.range = range;
            m_Beam.spotAngle = halfAngle * 2f;
            m_Beam.shadows = LightShadows.None;
            m_Beam.enabled = false;

            if (m_Lens != null) m_LensBase = m_Lens.material.color;
        }

        void OnEnable() { m_Grab.activated.AddListener(OnActivated); }
        void OnDisable() { m_Grab.activated.RemoveListener(OnActivated); }

        void OnActivated(ActivateEventArgs args)
        {
            m_On = !m_On;
            m_Beam.enabled = m_On;
            if (m_Lens != null) m_Lens.material.color = m_On ? beamColor * 2f : m_LensBase;
        }

        void Update()
        {
            if (!m_On) return;
            var t = m_Beam.transform;
            foreach (var h in HiddenTrace.All)
            {
                Vector3 v = h.Center - t.position;
                if (v.magnitude <= range && Vector3.Angle(t.forward, v) <= halfAngle)
                    h.Expose(Time.deltaTime);
            }
        }
    }
}
