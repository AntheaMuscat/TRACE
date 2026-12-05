using Trace.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Trace.Gameplay
{
    /// <summary>
    /// Tweezers for trace evidence. Pull the trigger with the tips on a fibre to pick it
    /// up; it stays in the tips until the tweezers are put into packaging.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable), typeof(EvidenceCarrier))]
    public class Tweezers : MonoBehaviour
    {
        public float pickDistance = 0.06f;

        XRGrabInteractable m_Grab;
        EvidenceCarrier m_Carrier;
        Renderer m_Base, m_Arm;
        EvidenceItem m_Held;

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            m_Carrier = GetComponent<EvidenceCarrier>();
            m_Carrier.consumeOnPackage = false;
            m_Carrier.onPackaged = OnPackaged;
            m_Base = GetComponent<Renderer>();
            m_Arm = TraceUtil.FindRenderer(transform, "Tweezers_Arm");
        }

        void OnEnable() { m_Grab.activated.AddListener(OnActivated); }
        void OnDisable() { m_Grab.activated.RemoveListener(OnActivated); }

        /// <summary>Tip position: the far end of the arms, measured from the hinge.</summary>
        Vector3 Tip
        {
            get
            {
                if (m_Base == null || m_Arm == null) return transform.position;
                Vector3 hinge = m_Base.bounds.center, mid = m_Arm.bounds.center;
                return hinge + (mid - hinge) * 2f;
            }
        }

        void OnActivated(ActivateEventArgs args)
        {
            var pm = ProcedureManager.Instance;
            if (pm == null || m_Held != null) return;

            EvidenceItem target = null;
            float best = pickDistance;
            foreach (var e in pm.Evidence)
            {
                if (e == null || e.Type != EvidenceType.Fibre || e.Collected || !e.gameObject.activeInHierarchy) continue;
                float d = Vector3.Distance(Tip, e.Center);
                if (d < best) { best = d; target = e; }
            }
            if (target == null)
            {
                pm.Info("Close the tweezer tips right on the fibre to pick it up.");
                return;
            }

            if (pm.TryAction(ProcedureAction.CollectItem, target))
            {
                m_Held = target;
                m_Held.transform.SetParent(null, true);
                m_Carrier.item = target;
            }
        }

        void LateUpdate()
        {
            if (m_Held != null)
                m_Held.transform.position += Tip - m_Held.Center;
        }

        void OnPackaged(EvidenceCarrier c)
        {
            if (m_Held != null) m_Held.gameObject.SetActive(false);
            m_Held = null;
        }
    }
}
