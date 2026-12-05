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
        [SerializeField] string m_DisplayName = "evidence item";
        [SerializeField] EvidenceType m_Type = EvidenceType.Object;
        [SerializeField] PackagingType m_CorrectPackaging = PackagingType.PaperBag;
        [Tooltip("Hidden traces only become discoverable under the alternate light source.")]
        [SerializeField] bool m_RequiresALS;
        [Tooltip("Evidence that is only documented (marked and photographed), never collected.")]
        [SerializeField] bool m_DocumentOnly;
        [Tooltip("Picking this item up by hand collects it (once it has been documented).")]
        [SerializeField] bool m_CollectOnGrab;

        public string EvidenceId => m_EvidenceId;
        public string DisplayName => m_DisplayName;
        public EvidenceType Type => m_Type;
        public PackagingType CorrectPackaging => m_CorrectPackaging;
        public bool RequiresALS => m_RequiresALS;
        public bool DocumentOnly => m_DocumentOnly;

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

        /// <summary>True when nothing more is required for this item.</summary>
        public bool Complete => m_DocumentOnly ? Documented : Sealed;

        // Integrity flags shown in the end report
        public bool Contaminated { get; internal set; }
        public bool PositionUndocumented { get; internal set; }
        public bool IntegrityCompromised { get; internal set; }
        public float PrintQuality { get; internal set; } = 1f;

        XRBaseInteractable m_Interactable;
        Renderer m_Renderer;

        /// <summary>World-space centre of the item, used for aiming and proximity checks.</summary>
        public Vector3 Center
        {
            get
            {
                if (m_Renderer == null) m_Renderer = GetComponentInChildren<Renderer>(true);
                return m_Renderer != null ? m_Renderer.bounds.center : transform.position;
            }
        }

        /// <summary>Used by the scene builder to set up each item.</summary>
        public void Configure(string id, string displayName, EvidenceType type, PackagingType packaging,
            bool requiresALS = false, bool documentOnly = false, bool collectOnGrab = false)
        {
            m_EvidenceId = id;
            m_DisplayName = displayName;
            m_Type = type;
            m_CorrectPackaging = packaging;
            m_RequiresALS = requiresALS;
            m_DocumentOnly = documentOnly;
            m_CollectOnGrab = collectOnGrab;
        }

        void Awake()
        {
            m_Interactable = GetComponent<XRBaseInteractable>();
            m_Renderer = GetComponent<Renderer>();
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

        void Update()
        {
            // In Training mode an item cannot be picked up until it has been documented.
            if (!m_CollectOnGrab || m_Interactable == null || ProcedureManager.Instance == null)
                return;
            var pm = ProcedureManager.Instance;
            bool allow = pm.Mode != SimulationMode.Training || Documented || Collected;
            if (m_Interactable.enabled != allow)
                m_Interactable.enabled = allow;
        }

        void OnSelected(SelectEnterEventArgs args)
        {
            var pm = ProcedureManager.Instance;
            if (pm == null)
                return;

            pm.ReportHandled(this);
            if (m_CollectOnGrab && Documented && !Collected)
                pm.TryAction(ProcedureAction.CollectItem, this);
        }
    }
}
