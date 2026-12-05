using System.Collections.Generic;
using Trace.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Trace.Gameplay
{
    /// <summary>
    /// Lifting tape. Hold it on a developed, photographed print and pull the trigger to
    /// lift the print; then touch the tape to a backing card.
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable), typeof(EvidenceCarrier))]
    public class LiftingTape : MonoBehaviour
    {
        public static readonly List<LiftingTape> All = new List<LiftingTape>();
        public float liftDistance = 0.07f;

        XRGrabInteractable m_Grab;
        EvidenceCarrier m_Carrier;
        GameObject m_PrintCopy;

        public EvidenceItem HeldPrint => m_Carrier.item;
        public Vector3 Center => m_Carrier.Center;

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            m_Carrier = GetComponent<EvidenceCarrier>();
            m_Carrier.needsBackingCard = true;
            m_Carrier.consumeOnPackage = false;
        }

        void OnEnable()
        {
            All.Add(this);
            m_Grab.activated.AddListener(OnActivated);
        }

        void OnDisable()
        {
            All.Remove(this);
            m_Grab.activated.RemoveListener(OnActivated);
        }

        void OnActivated(ActivateEventArgs args)
        {
            var pm = ProcedureManager.Instance;
            if (pm == null || m_Carrier.item != null) return;

            LatentPrint target = null;
            float best = liftDistance;
            foreach (var p in LatentPrint.All)
            {
                float d = Vector3.Distance(Center, p.Center);
                if (d < best && !p.Lifted) { best = d; target = p; }
            }
            if (target == null)
            {
                pm.Info("Hold the tape right on a print to lift it.");
                return;
            }
            if (!target.IsDeveloped)
            {
                pm.Info("There is nothing to lift yet. Develop the print with powder first.");
                return;
            }

            if (pm.TryAction(ProcedureAction.LiftPrint, target.Item))
            {
                target.MarkLifted();
                m_Carrier.item = target.Item;
                m_PrintCopy = MakePrintQuad(transform);
            }
        }

        /// <summary>Called by a backing card when the lift is transferred to it.</summary>
        public EvidenceItem TakePrint()
        {
            var item = m_Carrier.item;
            m_Carrier.item = null;
            if (m_PrintCopy != null) Destroy(m_PrintCopy);
            return item;
        }

        public static GameObject MakePrintQuad(Transform parent)
        {
            var b = TraceUtil.WorldBounds(parent);
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = "Lifted Print";
            q.transform.SetParent(parent, true);
            q.transform.position = new Vector3(b.center.x, b.max.y + 0.0015f, b.center.z);
            q.transform.rotation = Quaternion.LookRotation(Vector3.down, parent.forward);
            q.transform.localScale = Vector3.one * 0.022f;
            q.GetComponent<Renderer>().material = TraceUtil.TransparentUnlit(TraceUtil.Fingerprint(), new Color(0.05f, 0.05f, 0.05f, 0.9f));
            return q;
        }
    }
}
