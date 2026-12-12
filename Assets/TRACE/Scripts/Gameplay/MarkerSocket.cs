using Trace.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Trace.Gameplay
{
    /// <summary>
    /// Spot beside an evidence item where a numbered marker snaps into place.
    /// Accepts markers only, and only once the item has been found.
    /// Once the item is found, a pulsing yellow ring shows where to drop the marker,
    /// and a marker released anywhere within <see cref="snapRadius"/> of it snaps in.
    /// </summary>
    public class MarkerSocket : XRSocketInteractor
    {
        public EvidenceItem item;
        [Tooltip("How close (in metres) a marker must be released to snap into this spot.")]
        public float snapRadius = 0.3f;
        [Tooltip("Colour of the drop-spot ring shown after the item is found.")]
        public Color ringColor = new Color(1f, 0.85f, 0.1f, 0.45f);

        Transform m_Ring;
        Material m_RingMat;

        protected override void Awake()
        {
            // Widen the trigger before the socket registers its colliders.
            var sphere = GetComponent<SphereCollider>();
            if (sphere != null)
            {
                sphere.isTrigger = true;
                sphere.radius = snapRadius;
                sphere.center = new Vector3(0f, 0.05f, 0f);
            }
            base.Awake();
            CreateRing();
        }

        void CreateRing()
        {
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = "Marker Drop Spot";
            Destroy(ring.GetComponent<Collider>());
            ring.transform.SetParent(transform, false);
            ring.transform.localPosition = new Vector3(0f, 0.003f, 0f);
            ring.transform.localScale = new Vector3(0.14f, 0.002f, 0.14f);
            m_RingMat = TraceUtil.TransparentUnlit(null, ringColor);
            ring.GetComponent<Renderer>().sharedMaterial = m_RingMat;
            m_Ring = ring.transform;
            ring.SetActive(false);
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (m_RingMat != null) Destroy(m_RingMat);
        }

        void LateUpdate()
        {
            if (m_Ring == null) return;
            bool show = item != null && item.Discovered && !item.Marked && !hasSelection;
            if (m_Ring.gameObject.activeSelf != show) m_Ring.gameObject.SetActive(show);
            if (!show) return;

            // Gentle pulse so the spot is easy to notice in the dark scene.
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f);
            var c = ringColor;
            c.a = Mathf.Lerp(ringColor.a * 0.4f, ringColor.a, pulse);
            m_RingMat.SetColor("_BaseColor", c);
            float s = Mathf.Lerp(0.13f, 0.16f, pulse);
            m_Ring.localScale = new Vector3(s, 0.002f, s);
        }

        static bool IsMarker(IXRInteractable interactable) =>
            interactable is Component c && c.GetComponent<EvidenceMarker>() != null;

        public override bool CanHover(IXRHoverInteractable interactable) =>
            base.CanHover(interactable) && IsMarker(interactable) && item != null && item.Discovered;

        public override bool CanSelect(IXRSelectInteractable interactable) =>
            base.CanSelect(interactable) && IsMarker(interactable) && item != null && item.Discovered &&
            (IsSelecting(interactable) || !item.Marked);

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            var pm = ProcedureManager.Instance;
            if (pm != null && item != null && !item.Marked)
                pm.TryAction(ProcedureAction.PlaceMarker, item);
        }
    }
}
