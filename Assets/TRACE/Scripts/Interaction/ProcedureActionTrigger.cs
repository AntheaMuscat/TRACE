using Trace.Core;
using UnityEngine;

namespace Trace.Interaction
{
    /// <summary>
    /// Inspector-friendly bridge: call Trigger() from any XR interactable event
    /// (for example XRSimpleInteractable > Select Entered) to report an action.
    /// Used for the entry log, PPE station, glove bin and the Submit button.
    /// </summary>
    public class ProcedureActionTrigger : MonoBehaviour
    {
        [SerializeField] ProcedureAction m_Action = ProcedureAction.SignEntryLog;
        [SerializeField] EvidenceItem m_Item;
        [SerializeField] PackagingType m_Packaging = PackagingType.None;
        [Tooltip("Hide this object after a successful action (e.g. PPE picked up from the station).")]
        [SerializeField] bool m_HideOnSuccess;

        public void Trigger()
        {
            if (ProcedureManager.Instance == null)
            {
                Debug.LogWarning("[TRACE] No ProcedureManager in the scene.");
                return;
            }

            bool accepted = ProcedureManager.Instance.TryAction(m_Action, m_Item, m_Packaging);
            if (accepted && m_HideOnSuccess)
                gameObject.SetActive(false);
        }
    }
}
