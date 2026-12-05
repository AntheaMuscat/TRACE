using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Trace.Core
{
    /// <summary>
    /// A piece of evidence in the scene. Holds its procedural state and reports
    /// grabs to the ProcedureManager so moving it before documentation is caught.
    /// </summary>
    public class EvidenceItem : MonoBehaviour
    {
        [SerializeField] string m_EvidenceId = "E01";
        [SerializeField] string m_DisplayName = "Evidence item";
        [SerializeField] EvidenceType m_Type = EvidenceType.Object;
        [SerializeField] PackagingType m_CorrectPackaging = PackagingType.PaperBag;
        [Tooltip("Hidden traces only become discoverable under the alternate light source.")]
        [SerializeField] bool m_RequiresALS;

        public string EvidenceId => m_EvidenceId;
        public string DisplayName => m_DisplayName;
        public EvidenceType Type => m_Type;
        public PackagingType CorrectPackaging => m_CorrectPackaging;
        public bool RequiresALS => m_RequiresALS;

        // Procedural state
        public bool Discovered { get; internal set; }
        public bool Marked { get; internal set; }
        public bool PhotoOverall { get; internal set; }
        public bool PhotoMidRange { get; internal set; }
        public bool PhotoCloseUp { get; internal set; }
        public bool Documented => Marked && PhotoOverall && PhotoMidRange && PhotoCloseUp;
        public bool PrintDeveloped { get; internal set; }
        public bool DevelopedPrintPhotographed { get; internal set; }
        public bool Collected { get; internal set; }
        public PackagingType PackagedIn { get; internal set; } = PackagingType.None;
        public bool Sealed { get; internal set; }

        // Integrity flags shown in the end report
        public bool Contaminated { get; internal set; }
        public bool PositionUndocumented { get; internal set; }
        public bool IntegrityCompromised { get; internal set; }
        public float PrintQuality { get; internal set; } = 1f;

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
            if (ProcedureManager.Instance != null)
                ProcedureManager.Instance.ReportHandled(this);
        }
    }
}
