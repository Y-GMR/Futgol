namespace Futgol.Engine.Entities
{
    using System;
    /// <summary>
    /// Extended Psychological & Mental State (Run-009).
    /// </summary>
    public struct MentalityState
    {
        public float DynamicPressureIndex;
        public float SmoothedProximity;
        public float MatchTension;
        public float CrumbleSeverity;
        public bool IsCrumbling;
        public bool IsPanicClearing;
    }

    /// <summary>
    /// Tactical roles assigned to attacking outfield players during corner kicks (Run-009).
    /// </summary>
    public enum SetPieceAttackingRole
    {
        None,
        NearPostRunner,
        FarPostTarget,
        PenaltySpotDisruptor,
        CutbackLurker,
        ShortCornerSupport,
        RestDefenseAnchor
    }

    /// <summary>
    /// Tactical roles assigned to defending outfield players during corner kicks (Run-009).
    /// </summary>
    public enum SetPieceDefendingRole
    {
        None,
        NearPostGuard,
        Central6YardAnchor,
        ManToManAerialMarker,
        EdgeOfBoxPatroller,
        CounterAttackOutlet
    }

    /// <summary>
    /// Crossing delivery typologies from flank channels (Run-009).
    /// </summary>
    public enum CrossTypology
    {
        None,
        DrivenLow,
        WhippedCurving,
        LoftedFarPost
    }
}
