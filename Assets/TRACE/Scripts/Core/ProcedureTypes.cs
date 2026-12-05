namespace Trace.Core
{
    /// <summary>How strictly the procedure is enforced.</summary>
    public enum SimulationMode
    {
        /// <summary>Guided: wrong actions are blocked and explained.</summary>
        Training,
        /// <summary>Unguided: wrong actions are allowed but recorded as mistakes.</summary>
        Assessment
    }

    /// <summary>Kinds of evidence, which decide how an item is recovered and packaged.</summary>
    public enum EvidenceType
    {
        LatentPrint,
        Fibre,
        Biological,
        Object
    }

    /// <summary>Packaging options available at the scene.</summary>
    public enum PackagingType
    {
        None,
        PaperBag,
        PlasticBag,
        RigidBox
    }

    /// <summary>Every documented action the player can perform (see proposal Section 5).</summary>
    public enum ProcedureAction
    {
        SignEntryLog,
        PutOnGloves,
        PutOnMask,
        PutOnOvershoes,
        DiscoverItem,
        HandleItem,
        PlaceMarker,
        PhotographOverall,
        PhotographMidRange,
        PhotographCloseUp,
        DevelopPrint,
        PhotographDevelopedPrint,
        LiftPrint,
        CollectItem,
        PackageItem,
        SealPackage,
        ChangeGloves,
        SubmitCase
    }

    /// <summary>Procedural mistakes (see proposal Section 7).</summary>
    public enum MistakeType
    {
        None,
        EnteredWithoutSigningLog,
        TouchedWithoutGloves,
        MovedBeforePhotographing,
        CloseUpWithoutPriorPhotos,
        OverPowdered,
        LiftedBeforePhotographing,
        WrongPackaging,
        CrossContamination,
        UnsealedPackage,
        StepOutOfOrder,
        SubmittedIncomplete,
        NoScaleInPhoto
    }
}
