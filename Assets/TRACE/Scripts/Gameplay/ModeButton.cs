using Trace.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Trace.Gameplay
{
    /// <summary>
    /// Button on the start panel that begins the session in Training or Assessment mode.
    /// Lights up while a controller ray is pointing at it, so the player knows it is aimed correctly.
    /// Pressed with the controller's Select input (grip on the starter rig; G in the XR Interaction Simulator).
    /// </summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class ModeButton : MonoBehaviour
    {
        public SessionMode mode = SessionMode.Training;
        [Tooltip("Hidden once a mode has been chosen.")]
        public GameObject panel;
        [Tooltip("How much brighter the button gets while hovered.")]
        public float hoverBrightness = 1.8f;

        static readonly int k_BaseColor = Shader.PropertyToID("_BaseColor");

        XRSimpleInteractable m_Interactable;
        Renderer m_Renderer;
        MaterialPropertyBlock m_Block;
        Color m_BaseColor = Color.white;

        void Awake()
        {
            m_Interactable = GetComponent<XRSimpleInteractable>();
            m_Renderer = GetComponent<Renderer>();
            m_Block = new MaterialPropertyBlock();
            if (m_Renderer != null && m_Renderer.sharedMaterial != null && m_Renderer.sharedMaterial.HasProperty(k_BaseColor))
                m_BaseColor = m_Renderer.sharedMaterial.GetColor(k_BaseColor);
        }

        void OnEnable()
        {
            m_Interactable.selectEntered.AddListener(OnSelected);
            m_Interactable.hoverEntered.AddListener(OnHoverEntered);
            m_Interactable.hoverExited.AddListener(OnHoverExited);
        }

        void OnDisable()
        {
            m_Interactable.selectEntered.RemoveListener(OnSelected);
            m_Interactable.hoverEntered.RemoveListener(OnHoverEntered);
            m_Interactable.hoverExited.RemoveListener(OnHoverExited);
        }

        void OnHoverEntered(HoverEnterEventArgs args) => SetColor(m_BaseColor * hoverBrightness);
        void OnHoverExited(HoverExitEventArgs args) { if (!m_Interactable.isHovered) SetColor(m_BaseColor); }

        void SetColor(Color c)
        {
            if (m_Renderer == null) return;
            m_Renderer.GetPropertyBlock(m_Block);
            m_Block.SetColor(k_BaseColor, c);
            m_Renderer.SetPropertyBlock(m_Block);
        }

        void OnSelected(SelectEnterEventArgs args)
        {
            var pm = ProcedureManager.Instance;
            if (pm == null || pm.Started) return;
            pm.BeginSession(mode);
            if (panel != null) panel.SetActive(false);
        }
    }
}
