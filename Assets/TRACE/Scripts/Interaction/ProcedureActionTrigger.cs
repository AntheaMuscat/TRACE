using Trace.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Trace.Interaction
{
    /// <summary>
    /// Reports a procedure action when the object on this GameObject is selected
    /// (pointed at and trigger/grip pressed). Used for the entry log, PPE items,
    /// the glove bin and the case tablet.
    /// </summary>
    public class ProcedureActionTrigger : MonoBehaviour
    {
        public ProcedureAction action = ProcedureAction.SignEntryLog;
        public EvidenceItem item;
        public PackagingType packaging = PackagingType.None;
        [Tooltip("Hide this object after a successful action (e.g. mask picked up from the station).")]
        public bool hideOnSuccess;

        XRBaseInteractable m_Interactable;

        void Awake()
        {
            m_Interactable = GetComponent<XRBaseInteractable>();
        }

        void OnEnable()
        {
            if (m_Interactable != null)
                m_Interactable.selectEntered.AddListener(OnSelected);
        }

        void OnDisable()
        {
            if (m_Interactable != null)
                m_Interactable.selectEntered.RemoveListener(OnSelected);
        }

        void OnSelected(SelectEnterEventArgs args)
        {
            Trigger();
        }

        public void Trigger()
        {
            if (ProcedureManager.Instance == null)
            {
                Debug.LogWarning("[TRACE] No ProcedureManager in the scene.");
                return;
            }

            bool accepted = ProcedureManager.Instance.TryAction(action, item, packaging);
            if (accepted && hideOnSuccess)
                gameObject.SetActive(false);
        }
    }
}
