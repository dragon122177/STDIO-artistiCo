namespace VCVH.Core.Services;

/// <summary>
/// Pure classification for cards the app treats as over-frame (live 704×1024)
/// but whose user.db / of_card_asset records are missing or incomplete.
/// </summary>
public static class OverFrameOrphanDetector
{
    public enum FixKind
    {
        None,
        /// <summary>Live OF already in gate; only sync <c>is_overframe</c> (official or unsynced).</summary>
        DbFlagFromGate,
        /// <summary>Live OF already gated; backfill VCVH apply memory only.</summary>
        VCVHMemoryOnly,
        /// <summary>Live OF missing from gate (and usually DB); persist like EnableGateOnly / Apply.</summary>
        GateAndVCVHDb,
        /// <summary>Live OF in gate but incomplete VCVH record — set VCVH flags without gate rewrite.</summary>
        VCVHDbInGate
    }

    /// <summary>
    /// True when the UI would treat the live texture as an over-frame canvas
    /// (704×1024), independent of the user.db flag.
    /// </summary>
    public static bool IsRenderedAsOverframe(int liveWidth, int liveHeight) =>
        liveWidth == Assets.OverFrameConstants.Width &&
        liveHeight == Assets.OverFrameConstants.Height;

    /// <summary>
    /// Decide whether a live OF-sized card needs user.db and/or gate repair.
    /// </summary>
    /// <param name="liveIsOverframeSize">Live Texture2D is 704×1024.</param>
    /// <param name="dbIsOverframe"><c>user.card_state.is_overframe</c>.</param>
    /// <param name="dbVCVHOverframe"><c>user.card_state.floowan_overframe</c>.</param>
    /// <param name="inGate">Art id present in live <c>of_card_asset</c>.</param>
    /// <param name="hasVCVHEvidence">
    /// Applied OF backup, editable <c>of_edit_layer</c>, or similar VCVH-only signal.
    /// Used so official Konami OF rows are not marked <c>floowan_overframe</c>.
    /// </param>
    public static FixKind Classify(
        bool liveIsOverframeSize,
        bool dbIsOverframe,
        bool dbVCVHOverframe,
        bool inGate,
        bool hasVCVHEvidence)
    {
        if (!liveIsOverframeSize)
            return FixKind.None;

        if (!inGate)
            return FixKind.GateAndVCVHDb;

        if (!dbIsOverframe)
        {
            return hasVCVHEvidence
                ? FixKind.VCVHDbInGate
                : FixKind.DbFlagFromGate;
        }

        if (!dbVCVHOverframe && hasVCVHEvidence)
            return FixKind.VCVHMemoryOnly;

        return FixKind.None;
    }
}
