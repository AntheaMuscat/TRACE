using Trace.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Trace.Gameplay
{
    /// <summary>
    /// Sterile swab. Hold the tip on a biological stain and pull the trigger to collect it;
    /// the cotton tip turns red. Then put the swab in packaging.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable), typeof(EvidenceCarrier))]
    public class Swab : MonoBehaviour
    {
        public float swabDistance = 0.07f;

        XRGrabInteractable m_Grab;
        EvidenceCarrier m_Carrier;
        Renderer m_Head;

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            m_Carrier = GetComponent<EvidenceCarrier>();
            m_Carrier.consumeOnPackage = true;
            m_Head = TraceUtil.FindRenderer(transform, "Swab_Head");
            TraceUtil.PointingGrip(m_Grab, Tip);
        }

        void OnEnable() { m_Grab.activated.AddListener(OnActivated); }
        void OnDisable() { m_Grab.activated.RemoveListener(OnActivated); }

        Vector3 Tip => m_Head != null ? m_Head.bounds.center : transform.position;

        void OnActivated(ActivateEventArgs args)
        {
            var pm = ProcedureManager.Instance;
            if (pm == null || m_Carrier.item != null) return;

            EvidenceItem target = null;
            float best = swabDistance;
            foreach (var e in pm.Evidence)
            {
                if (e == null || e.Type != EvidenceType.Biological || e.Collected) continue;
                float d = Vector3.Distance(Tip, e.Center);
                if (d < best) { best = d; target = e; }
            }
            if (target == null)
            {
                pm.Info("Hold the swab tip on the stain to collect it.");
                return;
            }

            if (pm.TryAction(ProcedureAction.CollectItem, target))
            {
                m_Carrier.item = target;
                if (m_Head != null) m_Head.material.color = new Color(0.45f, 0.05f, 0.05f);
            }
        }
    }
}
