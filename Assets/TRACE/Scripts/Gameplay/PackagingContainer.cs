using System.Collections.Generic;
using Trace.Core;
using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>
    /// A paper bag, plastic bag or box on the packaging table. Bring collected evidence
    /// (or the tool holding it) into the container to package it. A labelled package
    /// then appears in the packaged-evidence area, ready to be sealed.
    /// </summary>
    public class PackagingContainer : MonoBehaviour
    {
        public PackagingType type = PackagingType.PaperBag;
        [Tooltip("Where finished packages are laid out.")]
        public Transform packagedArea;
        public float packageSpacing = 0.3f;

        static int s_PackageCount;
        Bounds m_Zone;
        readonly Dictionary<EvidenceCarrier, float> m_Cooldown = new Dictionary<EvidenceCarrier, float>();

        void Start()
        {
            m_Zone = TraceUtil.WorldBounds(transform);
            m_Zone.Expand(new Vector3(0.06f, 0.06f, 0.06f));
            m_Zone.max += Vector3.up * 0.12f;
        }

        void Update()
        {
            var pm = ProcedureManager.Instance;
            if (pm == null || !pm.Started) return;

            for (int i = EvidenceCarrier.All.Count - 1; i >= 0; i--)
            {
                var c = EvidenceCarrier.All[i];
                if (c == null || !c.HasEvidence || !m_Zone.Contains(c.Center)) continue;
                if (m_Cooldown.TryGetValue(c, out float until) && Time.time < until) continue;
                m_Cooldown[c] = Time.time + 2f;
                Receive(pm, c);
            }
        }

        void Receive(ProcedureManager pm, EvidenceCarrier c)
        {
            if (c.needsBackingCard)
            {
                pm.Info("Mount the lift on a backing card first, then package the card.");
                return;
            }

            var item = c.item;
            if (pm.TryAction(ProcedureAction.PackageItem, item, type))
            {
                SpawnPackage(item);
                c.NotifyPackaged();
            }
        }

        void SpawnPackage(EvidenceItem item)
        {
            Transform area = packagedArea != null ? packagedArea : transform;
            Vector3 pos = area.position + area.right * (s_PackageCount * packageSpacing);
            s_PackageCount++;

            var pkg = Instantiate(gameObject, pos, transform.rotation);
            pkg.name = $"Package_{item.EvidenceId}";
            Destroy(pkg.GetComponent<PackagingContainer>());
            pkg.transform.localScale = transform.lossyScale * 0.8f;
            var p = pkg.AddComponent<EvidencePackage>();
            p.item = item;
            p.packaging = type;
        }
    }
}
