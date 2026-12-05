using Trace.Core;
using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>
    /// Backing card for fingerprint lifts. Touch a tape holding a lift to the card to
    /// transfer it. A fresh blank card appears at the supply spot once this one is used.
    /// </summary>
    [RequireComponent(typeof(EvidenceCarrier))]
    public class BackingCard : MonoBehaviour
    {
        public float transferDistance = 0.09f;

        EvidenceCarrier m_Carrier;
        GameObject m_PrintCopy;
        Vector3 m_HomePos;
        Quaternion m_HomeRot;
        bool m_Used, m_Replaced;

        void Awake()
        {
            m_Carrier = GetComponent<EvidenceCarrier>();
            m_Carrier.needsBackingCard = false;
            m_Carrier.consumeOnPackage = true;
            m_HomePos = transform.position;
            m_HomeRot = transform.rotation;
        }

        void Update()
        {
            if (!m_Used)
            {
                foreach (var tape in LiftingTape.All)
                {
                    if (tape.HeldPrint != null && Vector3.Distance(tape.Center, m_Carrier.Center) <= transferDistance)
                    {
                        Transfer(tape);
                        break;
                    }
                }
            }
            else if (!m_Replaced && Vector3.Distance(transform.position, m_HomePos) > 0.15f)
            {
                // Lay out a fresh blank card once this one has been taken away.
                m_Replaced = true;
                var fresh = Instantiate(gameObject, m_HomePos, m_HomeRot);
                fresh.name = name;
                fresh.GetComponent<BackingCard>().ResetBlank(m_HomePos, m_HomeRot);
            }
        }

        void Transfer(LiftingTape tape)
        {
            var item = tape.TakePrint();
            if (item == null) return;
            m_Used = true;
            m_Carrier.item = item;
            m_PrintCopy = LiftingTape.MakePrintQuad(transform);
            if (ProcedureManager.Instance != null)
                ProcedureManager.Instance.Info($"Lift of the {item.DisplayName} mounted on a backing card. Now package the card.");
        }

        void ResetBlank(Vector3 home, Quaternion rot)
        {
            m_Used = false;
            m_Replaced = false;
            m_HomePos = home;
            m_HomeRot = rot;
            if (m_Carrier == null) m_Carrier = GetComponent<EvidenceCarrier>();
            m_Carrier.item = null;
            if (m_PrintCopy != null) Destroy(m_PrintCopy);
            var rb = GetComponent<Rigidbody>();
            if (rb != null) { rb.isKinematic = false; rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
        }
    }
}
