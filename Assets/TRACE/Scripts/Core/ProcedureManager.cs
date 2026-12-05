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

        [SerializeField] SimulationMode m_Mode = SimulationMode.Training;
        [SerializeField] PlayerPPE m_PPE;
        [SerializeField] List<EvidenceItem> m_Evidence = new List<EvidenceItem>();

        [Serializable] public class ActionEvent : UnityEvent<ProcedureAction, EvidenceItem> { }
        [Serializable] public class MistakeEvent : UnityEvent<MistakeType, string> { }

        [Tooltip("Raised when an action is accepted as correct.")]
        public ActionEvent onCorrectAction = new ActionEvent();
        [Tooltip("Raised with the mistake and a short explanation for feedback UI and audio.")]
        public MistakeEvent onMistake = new MistakeEvent();
        public UnityEvent onCaseSubmitted = new UnityEvent();

        public SimulationMode Mode => m_Mode;
        public bool LogSigned { get; private set; }
        public IReadOnlyList<EvidenceItem> Evidence => m_Evidence;
        public ProcedureLogger EventLog { get; private set; }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            EventLog = GetComponent<ProcedureLogger>();
            EventLog.BeginSession(m_Mode);
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        /// <summary>
        /// Try to perform an action. Returns true if the action takes effect.
        /// Training mode returns false for a broken rule; Assessment mode still returns true.
        /// </summary>
        public bool TryAction(ProcedureAction action, EvidenceItem item = null, PackagingType packaging = PackagingType.None)
        {
            var (mistake, reason) = Check(action, item, packaging);

            if (mistake != MistakeType.None)
            {
                EventLog.Record(action, item, mistake, reason);
                onMistake.Invoke(mistake, reason);
                if (m_Mode == SimulationMode.Training)
                    return false;
                ApplyMistakeConsequence(mistake, item);
            }

            Apply(action, item, packaging);
            if (mistake == MistakeType.None)
            {
                EventLog.Record(action, item, MistakeType.None);
                onCorrectAction.Invoke(action, item);
            }
            return true;
        }

        /// <summary>Called by EvidenceItem when the player grabs it.</summary>
        public void ReportHandled(EvidenceItem item)
        {
            if (m_PPE != null && !m_PPE.HasGloves)
                Flag(MistakeType.TouchedWithoutGloves, item, "Evidence was touched without gloves.");
            else if (m_PPE != null && !m_PPE.GlovesClean && m_PPE.GlovesLastHandled != item)
                Flag(MistakeType.CrossContamination, item, "Gloves were not changed after handling another item.");

            if (!item.Documented && !item.Collected)
                Flag(MistakeType.MovedBeforePhotographing, item, "The item was moved before it was marked and photographed.");

            if (m_PPE != null)
                m_PPE.MarkHandled(item);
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
                    return Ok;

                case ProcedureAction.PutOnGloves:
                case ProcedureAction.PutOnMask:
                case ProcedureAction.PutOnOvershoes:
                    return LogSigned ? Ok : (MistakeType.EnteredWithoutSigningLog, "Sign the scene entry log first.");

                case ProcedureAction.DiscoverItem:
                    return ppeOn ? Ok : (MistakeType.TouchedWithoutGloves, "Put on gloves, mask and overshoes before entering the scene.");

                case ProcedureAction.PlaceMarker:
                    return item.Discovered ? Ok : (MistakeType.StepOutOfOrder, "This item has not been found yet.");

                case ProcedureAction.PhotographOverall:
                    return item.Marked ? Ok : (MistakeType.StepOutOfOrder, "Place a numbered marker before photographing.");

                case ProcedureAction.PhotographMidRange:
                    return item.PhotoOverall ? Ok : (MistakeType.StepOutOfOrder, "Take the overall photograph first.");

                case ProcedureAction.PhotographCloseUp:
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
                    return AllFoundItemsSealed() ? Ok : (MistakeType.SubmittedIncomplete, "Some evidence is not packaged and sealed, or has not been found.");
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
                : $"This item should be packaged in a {item.CorrectPackaging}.";

        void Apply(ProcedureAction action, EvidenceItem item, PackagingType packaging)
        {
            switch (action)
            {
                case ProcedureAction.SignEntryLog: LogSigned = true; break;
                case ProcedureAction.PutOnGloves:
                case ProcedureAction.PutOnMask:
                case ProcedureAction.PutOnOvershoes: m_PPE?.PutOn(action); break;
                case ProcedureAction.ChangeGloves: m_PPE?.ChangeGloves(); break;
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
                    m_PPE?.MarkHandled(item);
                    break;
                case ProcedureAction.PackageItem: item.PackagedIn = packaging; break;
                case ProcedureAction.SealPackage: item.Sealed = true; break;
                case ProcedureAction.SubmitCase:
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

        /// <summary>Record a mistake that does not come from TryAction (e.g. grabbing, over-powdering).</summary>
        public void Flag(MistakeType mistake, EvidenceItem item, string reason, ProcedureAction action = ProcedureAction.HandleItem)
        {
            EventLog.Record(action, item, mistake, reason);
            onMistake.Invoke(mistake, reason);
            ApplyMistakeConsequence(mistake, item);
        }

        bool AllFoundItemsSealed()
        {
            foreach (var e in m_Evidence)
                if (e == null || !e.Sealed)
                    return false;
            return true;
        }
    }
}
