using TMPro;
using Trace.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Trace.Gameplay
{
    /// <summary>
    /// A filled evidence package. Select it to seal it with evidence tape and sign
    /// across the seal, completing the chain of custody.
    /// </summary>
    public class EvidencePackage : MonoBehaviour
    {
        public EvidenceItem item;
        public PackagingType packaging;

        XRSimpleInteractable m_Interactable;
        TextMeshPro m_Label;
        Renderer[] m_Renderers;
        MaterialPropertyBlock m_Block;

        // Brightens the package while a controller ray points at it, so it is clear it can be selected.
        void SetHighlight(bool on)
        {
            if (m_Renderers == null) return;
            m_Block ??= new MaterialPropertyBlock();
            foreach (var r in m_Renderers)
            {
                if (r == null || r.GetComponent<TextMeshPro>() != null) continue;
                r.GetPropertyBlock(m_Block);
                if (on && r.sharedMaterial != null && r.sharedMaterial.HasProperty("_BaseColor"))
                    m_Block.SetColor("_BaseColor", r.sharedMaterial.GetColor("_BaseColor") * 1.6f);
                else
                    m_Block.Clear();
                r.SetPropertyBlock(m_Block);
            }
        }

        void Start()
        {
            // The package is a copy of the bag or box on the packaging table, which only has thin,
            // static mesh colliders. Swap them for one solid box so the controller ray hits it reliably.
            foreach (var c in GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
            var bounds = TraceUtil.WorldBounds(transform);
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = transform.InverseTransformPoint(bounds.center);
            var ls = transform.lossyScale;
            box.size = new Vector3(bounds.size.x / Mathf.Max(ls.x, 1e-4f), bounds.size.y / Mathf.Max(ls.y, 1e-4f), bounds.size.z / Mathf.Max(ls.z, 1e-4f));
            foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 0;

            m_Interactable = gameObject.AddComponent<XRSimpleInteractable>();
            m_Interactable.selectEntered.AddListener(OnSelected);
            m_Interactable.hoverEntered.AddListener(_ => SetHighlight(true));
            m_Interactable.hoverExited.AddListener(_ => { if (!m_Interactable.isHovered) SetHighlight(false); });
            m_Renderers = GetComponentsInChildren<Renderer>();

            var b = TraceUtil.WorldBounds(transform);
            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(transform, true);
            labelGo.transform.position = new Vector3(b.center.x, b.max.y + 0.08f, b.center.z);
            m_Label = labelGo.AddComponent<TextMeshPro>();
            m_Label.fontSize = 0.6f;
            m_Label.alignment = TextAlignmentOptions.Center;
            m_Label.rectTransform.sizeDelta = new Vector2(0.5f, 0.15f);
            UpdateLabel();
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (m_Label != null && cam != null)
                m_Label.transform.rotation = Quaternion.LookRotation(m_Label.transform.position - cam.transform.position);
        }

        void OnSelected(SelectEnterEventArgs args)
        {
            var pm = ProcedureManager.Instance;
            if (pm == null || item == null || item.Sealed) return;
            if (pm.TryAction(ProcedureAction.SealPackage, item))
            {
                var b = TraceUtil.WorldBounds(transform);
                var seal = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(seal.GetComponent<Collider>());
                seal.name = "Evidence Seal";
                seal.transform.SetParent(transform, true);
                seal.transform.position = new Vector3(b.center.x, b.max.y + 0.002f, b.center.z);
                seal.transform.localScale = new Vector3(b.size.x * 1.02f, 0.004f, 0.025f);
                seal.GetComponent<Renderer>().material.color = new Color(0.8f, 0.05f, 0.05f);
                UpdateLabel();
            }
        }

        void UpdateLabel()
        {
            if (m_Label == null || item == null) return;
            m_Label.text = $"{item.EvidenceId}: {item.DisplayName}\n{ProcedureManager.Pretty(packaging)}" +
                           (item.Sealed ? "\n<color=#ff5050>SEALED + SIGNED</color>" : "\n<color=#ffd24d>select to seal</color>");
        }
    }
}
