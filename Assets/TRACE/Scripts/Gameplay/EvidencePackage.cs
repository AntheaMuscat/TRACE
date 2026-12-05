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

        void Start()
        {
            if (GetComponentInChildren<Collider>() == null)
                gameObject.AddComponent<BoxCollider>();
            m_Interactable = gameObject.AddComponent<XRSimpleInteractable>();
            m_Interactable.selectEntered.AddListener(OnSelected);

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
