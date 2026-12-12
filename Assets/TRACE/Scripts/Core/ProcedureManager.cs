using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Trace.Core
{
    /// <summary>
    /// Central rule engine. Every tool reports an action here; the manager checks it
    /// against the documented procedure, updates state and raises feedback events.
    /// In Training mode wrong actions are blocked; in Assessment mode they are allowed
    /// but recorded as mistakes.
    /// </summary>
    [RequireComponent(typeof(ProcedureLogger))]
    public class ProcedureManager : MonoBehaviour
    {
        public static ProcedureManager Instance { get; private set; }

        [SerializeField] SessionMode m_Mode = SessionMode.Training;
        [SerializeField] PlayerPPE m_PPE;
        [SerializeField] List<EvidenceItem> m_Evidence = new List<EvidenceItem>();

        [Serializable] public class ActionEvent : UnityEvent<ProcedureAction, EvidenceItem> { }
        [Serializable] public class MistakeEvent : UnityEvent<MistakeType, string> { }
        [Serializable] public class InfoEvent : UnityEvent<string> { }

        [Tooltip("Raised when an action is accepted as correct.")]
        public ActionEvent onCorrectAction = new ActionEvent();
        [Tooltip("Raised with the mistake and a short explanation for feedback UI and audio.")]
        public MistakeEvent onMistake = new MistakeEvent();
        [Tooltip("Neutral guidance messages.")]
        public InfoEvent onInfo = new InfoEvent();
        public UnityEvent onCaseSubmitted = new UnityEvent();

        public SessionMode Mode => m_Mode;
        public bool Started { get; private set; }
        public bool Submitted { get; private set; }
        public bool LogSigned { get; private set; }
        public PlayerPPE PPE => m_PPE;
        public IReadOnlyList<EvidenceItem> Evidence => m_Evidence;
        public ProcedureLogger EventLog { get; private set; }

        float m_StartTime, m_EndTime;
        public float ElapsedTime => !Started ? 0f : (Submitted ? m_EndTime : Time.time) - m_StartTime;

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            EventLog = GetComponent<ProcedureLogger>();
            if (m_PPE == null) m_PPE = FindFirstObjectByType<PlayerPPE>();
        }

        void Start()
        {
            if (m_Evidence.Count == 0)
            {
                m_Evidence.AddRange(FindObjectsByType<EvidenceItem>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
                m_Evidence.Sort((a, b) => string.CompareOrdinal(a.EvidenceId, b.EvidenceId));
            }
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        /// <summary>Start a session in the chosen mode (called by the mode panel).</summary>
        public void BeginSession(SessionMode mode)
        {
            if (Started)
                return;
            m_Mode = mode;
            Started = true;
            m_StartTime = Time.time;
            EventLog.BeginSession(mode);
            Info(mode == SessionMode.Training
                ? "Training mode: follow the hints. Wrong actions are blocked and explained."
                : "Assessment mode: no hints. Mistakes are recorded for your report.");
        }

        public void Info(string message)
        {
            onInfo.Invoke(message);
        }

        /// <summary>
        /// Try to perform an action. Returns true if the action takes effect.
        /// Training mode returns false for a broken rule; Assessment mode still returns true.
        /// </summary>
        public bool TryAction(ProcedureAction action, EvidenceItem item = null, PackagingType packaging = PackagingType.None, float value = -1f)
        {
            if (!Started)
            {
                Info("Choose Training or Assessment mode on the panel first.");
                return false;
            }
            if (Submitted)
                return false;

            var (mistake, reason) = Check(action, item, packaging);

            if (mistake != MistakeType.None)
            {
                EventLog.Record(action, item, mistake, reason, value);
                onMistake.Invoke(mistake, reason);
                if (m_Mode == SessionMode.Training)
                    return false;
                ApplyMistakeConsequence(mistake, item);
            }

            // Record before applying, so the final SubmitCase event is in the saved session file.
            if (mistake == MistakeType.None)
                EventLog.Record(action, item, MistakeType.None, null, value);
            Apply(action, item, packaging);
            if (mistake == MistakeType.None)
                onCorrectAction.Invoke(action, item);
            return true;
        }

        /// <summary>Called by EvidenceItem when the player grabs it.</summary>
        public void ReportHandled(EvidenceItem item)
        {
            if (!Started || Submitted || item == null)
                return;

            if (m_PPE != null && !m_PPE.HasGloves)
                Flag(MistakeType.TouchedWithoutGloves, item, "Evidence was touched without gloves.");
            else if (m_PPE != null && !m_PPE.GlovesClean && m_PPE.GlovesLastHandled != item)
                Flag(MistakeType.CrossContamination, item, "Gloves were not changed after handling another item.");

            if (!item.Documented && !item.Collected)
                Flag(MistakeType.MovedBeforePhotographing, item, "The item was moved before it was marked and photographed.");

            if (m_PPE != null)
                m_PPE.MarkHandled(item);
        }

        /// <summary>Record a mistake that does not come from TryAction (e.g. grabbing, over-powdering).</summary>
        public void Flag(MistakeType mistake, EvidenceItem item, string reason, ProcedureAction action = ProcedureAction.HandleItem, float value = -1f)
        {
            if (!Started || Submitted)
                return;
            EventLog.Record(action, item, mistake, reason, value);
            onMistake.Invoke(mistake, reason);
            ApplyMistakeConsequence(mistake, item);
        }

        // ----- Rules (see proposal Section 5: Prerequisite enforced) -----

        (MistakeType, string) Check(ProcedureAction action, EvidenceItem item, PackagingType packaging)
        {
            bool ppeOn = m_PPE == null || m_PPE.FullyEquipped;

            if (NeedsItem(action) && item == null)
                return (MistakeType.StepOutOfOrder, "No evidence item selected for this action.");

            switch (action)
            {
                case ProcedureAction.SignEntryLog:
                case ProcedureAction.ChangeGloves:
                case ProcedureAction.HandleItem:
                    return Ok;

                case ProcedureAction.PutOnGloves:
                case ProcedureAction.PutOnMask:
                case ProcedureAction.PutOnOvershoes:
                    return LogSigned ? Ok : (MistakeType.EnteredWithoutSigningLog, "Sign the scene entry log first.");

                case ProcedureAction.DiscoverItem:
                    return ppeOn ? Ok : (MistakeType.TouchedWithoutGloves, "Put on gloves, mask and overshoes before searching the scene.");

                case ProcedureAction.PlaceMarker:
                    return item.Discovered ? Ok : (MistakeType.StepOutOfOrder, "This item has not been found yet.");

                case ProcedureAction.PhotographOverall:
                    return item.Marked ? Ok : (MistakeType.StepOutOfOrder, "Place a numbered marker before photographing.");

                case ProcedureAction.PhotographMidRange:
                    if (!item.Marked) return (MistakeType.StepOutOfOrder, "Place a numbered marker before photographing.");
                    return item.PhotoOverall ? Ok : (MistakeType.StepOutOfOrder, "Take the overall photograph first.");

                case ProcedureAction.PhotographCloseUp:
                    if (!item.Marked) return (MistakeType.StepOutOfOrder, "Place a numbered marker before photographing.");
                    return item.PhotoMidRange ? Ok : (MistakeType.CloseUpWithoutPriorPhotos, "Take the overall and mid-range photographs first.");

                case ProcedureAction.DevelopPrint:
                    if (item.Type != EvidenceType.LatentPrint) return (MistakeType.StepOutOfOrder, "Only latent prints are developed with powder.");
                    return item.Documented ? Ok : (MistakeType.StepOutOfOrder, "Mark and photograph the surface before powdering.");

                case ProcedureAction.PhotographDevelopedPrint:
                    return item.PrintDeveloped ? Ok : (MistakeType.StepOutOfOrder, "Develop the print first.");

                case ProcedureAction.LiftPrint:
                    if (!item.PrintDeveloped) return (MistakeType.StepOutOfOrder, "Develop the print first.");
                    return item.DevelopedPrintPhotographed ? Ok : (MistakeType.LiftedBeforePhotographing, "Photograph the developed print before lifting it.");

                case ProcedureAction.CollectItem:
                    if (!item.Documented) return (MistakeType.MovedBeforePhotographing, "Mark and photograph the item before collecting it.");
                    if (m_PPE != null && !m_PPE.GlovesClean && m_PPE.GlovesLastHandled != item)
                        return (MistakeType.CrossContamination, "Change your gloves before handling a new item.");
                    return Ok;

                case ProcedureAction.PackageItem:
                    if (!item.Collected) return (MistakeType.StepOutOfOrder, "Collect the item before packaging it.");
                    return packaging == item.CorrectPackaging ? Ok : (MistakeType.WrongPackaging, WrongPackagingReason(item));

                case ProcedureAction.SealPackage:
                    return item.PackagedIn != PackagingType.None ? Ok : (MistakeType.StepOutOfOrder, "Package the item before sealing.");

                case ProcedureAction.SubmitCase:
                    return AllComplete() ? Ok : (MistakeType.SubmittedIncomplete, "Some evidence has not been found, or is not packaged and sealed yet.");
            }
            return Ok;
        }

        static (MistakeType, string) Ok => (MistakeType.None, null);

        static bool NeedsItem(ProcedureAction action) =>
            action != ProcedureAction.SignEntryLog &&
            action != ProcedureAction.PutOnGloves &&
            action != ProcedureAction.PutOnMask &&
            action != ProcedureAction.PutOnOvershoes &&
            action != ProcedureAction.ChangeGloves &&
            action != ProcedureAction.SubmitCase;

        static string WrongPackagingReason(EvidenceItem item) =>
            item.Type == EvidenceType.Biological
                ? "Biological evidence must go in a paper bag, not plastic."
                : $"The {item.DisplayName} should be packaged in a {Pretty(item.CorrectPackaging)}.";

        public static string Pretty(PackagingType p) =>
            p == PackagingType.PaperBag ? "paper bag" :
            p == PackagingType.PlasticBag ? "plastic bag" :
            p == PackagingType.RigidBox ? "rigid box" : "container";

        void Apply(ProcedureAction action, EvidenceItem item, PackagingType packaging)
        {
            switch (action)
            {
                case ProcedureAction.SignEntryLog: LogSigned = true; break;
                case ProcedureAction.PutOnGloves:
                case ProcedureAction.PutOnMask:
                case ProcedureAction.PutOnOvershoes: if (m_PPE != null) m_PPE.PutOn(action); break;
                case ProcedureAction.ChangeGloves: if (m_PPE != null) m_PPE.ChangeGloves(); break;
                case ProcedureAction.DiscoverItem: item.Discovered = true; break;
                case ProcedureAction.PlaceMarker: item.Marked = true; break;
                case ProcedureAction.PhotographOverall: item.PhotoOverall = true; break;
                case ProcedureAction.PhotographMidRange: item.PhotoMidRange = true; break;
                case ProcedureAction.PhotographCloseUp: item.PhotoCloseUp = true; break;
                case ProcedureAction.DevelopPrint: item.PrintDeveloped = true; break;
                case ProcedureAction.PhotographDevelopedPrint: item.DevelopedPrintPhotographed = true; break;
                case ProcedureAction.LiftPrint:
                case ProcedureAction.CollectItem:
                    item.Collected = true;
                    if (m_PPE != null) m_PPE.MarkHandled(item);
                    break;
                case ProcedureAction.PackageItem: item.PackagedIn = packaging; break;
                case ProcedureAction.SealPackage: item.Sealed = true; break;
                case ProcedureAction.SubmitCase:
                    Submitted = true;
                    m_EndTime = Time.time;
                    EventLog.Summarise(this, true);
                    EventLog.Save();
                    onCaseSubmitted.Invoke();
                    break;
            }
        }

        void ApplyMistakeConsequence(MistakeType mistake, EvidenceItem item)
        {
            if (item == null)
                return;

            switch (mistake)
            {
                case MistakeType.TouchedWithoutGloves:
                case MistakeType.CrossContamination: item.Contaminated = true; break;
                case MistakeType.MovedBeforePhotographing: item.PositionUndocumented = true; break;
                case MistakeType.WrongPackaging: item.IntegrityCompromised = true; break;
                case MistakeType.OverPowdered: item.PrintQuality = Mathf.Min(item.PrintQuality, 0.4f); break;
            }
        }

        public bool AllComplete()
        {
            foreach (var e in m_Evidence)
                if (e == null || !e.Complete)
                    return false;
            return true;
        }

        // ----- Training hints -----

        /// <summary>The next step the player should take, for the Training HUD.</summary>
        public string GetHint()
        {
            if (!Started) return "Choose Training or Assessment mode on the panel.";
            if (Submitted) return "Case submitted.";
            if (!LogSigned) return "Sign the scene entry log on the table by the cordon.";
            if (m_PPE != null && !m_PPE.FullyEquipped) return "Put on gloves, mask and overshoes at the PPE station.";

            if (m_PPE != null && m_PPE.GlovesLastHandled != null && m_PPE.GlovesLastHandled.PackagedIn != PackagingType.None)
            {
                foreach (var e in m_Evidence)
                    if (e != null && e.Discovered && !e.Complete && NeedsHandling(e))
                        return "Change your gloves at the glove bin before handling the next item.";
            }

            foreach (var e in m_Evidence)
                if (e != null && e.Discovered && !e.Complete)
                    return NextStep(e);

            foreach (var e in m_Evidence)
                if (e != null && !e.Discovered)
                    return "Search the apartment for evidence. Some traces only show under the ALS torch.";

            return "All evidence is documented and sealed. Select the case tablet to submit.";
        }

        static bool NeedsHandling(EvidenceItem e) => !e.DocumentOnly && e.Documented && !e.Collected;

        static string NextStep(EvidenceItem e)
        {
            string n = e.DisplayName;
            if (!e.Marked) return $"Place a numbered marker next to the {n}.";
            if (!e.PhotoOverall) return $"Photograph the {n}: overall view (more than 1.5 m away).";
            if (!e.PhotoMidRange) return $"Photograph the {n}: mid-range view (0.6 to 1.5 m).";
            if (!e.PhotoCloseUp) return $"Photograph the {n}: close-up (under 0.6 m) with the scale ruler beside it.";
            if (e.DocumentOnly) return $"The {n} is fully documented.";

            switch (e.Type)
            {
                case EvidenceType.LatentPrint:
                    if (!e.PrintDeveloped) return $"Load the brush in the powder jar, then brush the {n} lightly.";
                    if (!e.DevelopedPrintPhotographed) return $"Photograph the developed print close up with the scale ruler.";
                    if (!e.Collected) return "Hold the lifting tape on the print and pull the trigger to lift it.";
                    if (e.PackagedIn == PackagingType.None) return "Touch the tape to a backing card, then put the card in the correct evidence bag.";
                    break;
                case EvidenceType.Fibre:
                    if (!e.Collected) return $"Pick up the {n} with the tweezers (pull the trigger at the fibre).";
                    if (e.PackagedIn == PackagingType.None) return "Put the tweezers with the fibre into the correct evidence bag.";
                    break;
                case EvidenceType.Biological:
                    if (!e.Collected) return $"Swab the {n} (hold the swab on it and pull the trigger).";
                    if (e.PackagedIn == PackagingType.None) return "Put the swab in the correct evidence bag.";
                    break;
                default:
                    if (!e.Collected) return $"Pick up the {n}.";
                    if (e.PackagedIn == PackagingType.None) return $"Put the {n} in the correct evidence packaging.";
                    break;
            }
            if (!e.Sealed) return $"Select the package for the {n} to seal and sign it.";
            return $"The {n} is complete.";
        }
    }
}
