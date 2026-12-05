using Trace.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Trace.Gameplay
{
    /// <summary>Button on the start panel that begins the session in Training or Assessment mode.</summary>
    [RequireComponent(typeof(XRSimpleInteractable))]
    public class ModeButton : MonoBehaviour
    {
        public SimulationMode mode = SimulationMode.Training;
        [Tooltip("Hidden once a mode has been chosen.")]
        public GameObject panel;

        XRSimpleInteractable m_Interactable;

        void Awake() { m_Interactable = GetComponent<XRSimpleInteractable>(); }
        void OnEnable() { m_Interactable.selectEntered.AddListener(OnSelected); }
        void OnDisable() { m_Interactable.selectEntered.RemoveListener(OnSelected); }

        void OnSelected(SelectEnterEventArgs args)
        {
            var pm = ProcedureManager.Instance;
            if (pm == null || pm.Started) return;
            pm.BeginSession(mode);
            if (panel != null) panel.SetActive(false);
        }
    }
}
