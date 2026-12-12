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
    /// When the item is ready for a close-up photo, a cyan ring shows where to lay the scale ruler.
    /// </summary>
    public class MarkerSocket : XRSocketInteractor
    {
        public EvidenceItem item;
        [Tooltip("How close (in metres) a marker must be released to snap into this spot.")]
        public float snapRadius = 0.3f;
        [Tooltip("Colour of the drop-spot ring shown after the item is found.")]
        public Color ringColor = new Color(1f, 0.85f, 0.1f, 0.45f);

        [Tooltip("Colour of the ruler spot shown when the item needs a close-up photo.")]
        public Color rulerColor = new Color(0.2f, 0.9f, 1f, 0.45f);

        Transform m_Ring, m_RulerRing;
        Material m_RingMat, m_RulerMat;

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
            m_Ring = CreateRing("Marker Drop Spot", ringColor, out m_RingMat);
            m_Ring.SetParent(transform, false);
            m_Ring.localPosition = new Vector3(0f, 0.003f, 0f);
        }

        protected override void Start()
        {
            base.Start();
            if (item == null) return;

            // Ruler spot: on the surface between the marker spot and the item, a little closer to the item.
            Vector3 c = item.Center;
            Vector3 p = Vector3.Lerp(transform.position, c, 0.6f);
            float y = transform.position.y;
            if (Physics.Raycast(new Vector3(p.x, c.y + 0.05f, p.z), Vector3.down, out var hit, 3f,
                                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                y = hit.point.y;
            m_RulerRing = CreateRing("Ruler Spot", rulerColor, out m_RulerMat);
            m_RulerRing.position = new Vector3(p.x, y + 0.003f, p.z);
        }

        static Transform CreateRing(string name, Color color, out Material mat)
        {
            var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            ring.name = name;
            Destroy(ring.GetComponent<Collider>());
            ring.transform.localScale = new Vector3(0.14f, 0.002f, 0.14f);
            mat = TraceUtil.TransparentUnlit(null, color);
            ring.GetComponent<Renderer>().sharedMaterial = mat;
            ring.SetActive(false);
            return ring.transform;
        }

        protected override void OnDestroy()
        {
            base.OnDestroy();
            if (m_RingMat != null) Destroy(m_RingMat);
            if (m_RulerMat != null) Destroy(m_RulerMat);
            if (m_RulerRing != null) Destroy(m_RulerRing.gameObject);
        }

        void LateUpdate()
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f);

            bool showMarker = item != null && item.Discovered && !item.Marked && !hasSelection;
            Pulse(m_Ring, m_RingMat, ringColor, showMarker, pulse);

            bool needsCloseUp = item != null && item.Marked &&
                ((item.PhotoMidRange && !item.PhotoCloseUp) || (item.PrintDeveloped && !item.DevelopedPrintPhotographed));
            bool showRuler = needsCloseUp && !ScaleRuler.IsNear(item.Center, ScaleRuler.CloseUpRadius);
            Pulse(m_RulerRing, m_RulerMat, rulerColor, showRuler, pulse);
        }

        // Shows or hides a ring and gives it a gentle pulse so it is easy to notice in the dark scene.
        static void Pulse(Transform ring, Material mat, Color color, bool show, float pulse)
        {
            if (ring == null) return;
            if (ring.gameObject.activeSelf != show) ring.gameObject.SetActive(show);
            if (!show) return;
            var c = color;
            c.a = Mathf.Lerp(color.a * 0.4f, color.a, pulse);
            mat.SetColor("_BaseColor", c);
            float s = Mathf.Lerp(0.13f, 0.16f, pulse);
            ring.localScale = new Vector3(s, 0.002f, s);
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
