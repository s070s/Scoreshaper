using GuitarProWizard.Core.Analysis;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Splitting;

/// <summary>
/// OWNER: module A. Spec 5.1 + 5.2. Entry point for splitting.
/// bars = source bar indexes left after "In the whole song" duplicate removal (increasing order).
/// Applies "Leave out empty bars" (analysis.EmptyInOutputTracks), the chosen method, then the shared rules
/// (min, max, snap, keep repeat blocks whole, shorter last part). Names each part after the section where
/// it starts, sets StartReason, PatternIds and PartNumber (1..n).
/// </summary>
public static class Splitter
{
    public static SplitResult Split(SongAnalysis analysis, IReadOnlyList<int> bars, SplitSettings settings) =>
        throw new NotImplementedException();
}
