using Trace.Core;
using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>
    /// Marks an evidence item as found when the player looks straight at it from close range.
    /// Hidden traces must first be revealed with the ALS torch.
    /// </summary>
    [RequireComponent(typeof(EvidenceItem))]
    public class EvidenceDiscovery : MonoBehaviour
    {
        public float maxDistance = 2.5f;
        public float maxAngle = 12f;
        public float dwellTime = 0.6f;

        EvidenceItem m_Item;
        HiddenTrace m_Hidden;
        float m_Timer, m_Cooldown;

        void Awake()
        {
            m_Item = GetComponent<EvidenceItem>();
            m_Hidden = GetComponent<HiddenTrace>();
        }

        void Update()
        {
            var pm = ProcedureManager.Instance;
            var cam = Camera.main;
            if (pm == null || cam == null || !pm.Started || m_Item.Discovered) return;
            if (m_Hidden != null && !m_Hidden.Revealed) return;
            if (m_Cooldown > 0f) { m_Cooldown -= Time.deltaTime; return; }

            Vector3 to = m_Item.Center - cam.transform.position;
            if (to.magnitude > maxDistance || Vector3.Angle(cam.transform.forward, to) > maxAngle)
            {
                m_Timer = 0f;
                return;
            }

            m_Timer += Time.deltaTime;
            if (m_Timer >= dwellTime)
            {
                m_Timer = 0f;
                if (!pm.TryAction(ProcedureAction.DiscoverItem, m_Item))
                    m_Cooldown = 3f;
            }
        }
    }
}
