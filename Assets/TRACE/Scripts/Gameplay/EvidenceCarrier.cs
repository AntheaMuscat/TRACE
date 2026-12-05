using System;
using System.Collections.Generic;
using Trace.Core;
using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>
    /// Anything that can carry collected evidence into packaging: the evidence itself
    /// (dropped glove), tweezers holding a fibre, a swab, or a backing card with a lift.
    /// </summary>
    public class EvidenceCarrier : MonoBehaviour
    {
        public static readonly List<EvidenceCarrier> All = new List<EvidenceCarrier>();

        public EvidenceItem item;
        [Tooltip("A fingerprint lift must be put on a backing card before it can be packaged.")]
        public bool needsBackingCard;
        [Tooltip("Hide this object once its evidence is packaged.")]
        public bool consumeOnPackage = true;

        public Action<EvidenceCarrier> onPackaged;

        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        public bool HasEvidence => item != null && item.Collected && item.PackagedIn == PackagingType.None;

        public Vector3 Center
        {
            get
            {
                var r = GetComponentInChildren<Renderer>();
                return r != null ? r.bounds.center : transform.position;
            }
        }

        public void NotifyPackaged()
        {
            onPackaged?.Invoke(this);
            if (consumeOnPackage)
                gameObject.SetActive(false);
            else
                item = null;
        }
    }
}
