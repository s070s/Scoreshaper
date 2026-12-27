using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Settings;

/// <summary>Which inversions a chord row offers: a chord has as many, the root included, as it has notes.</summary>
public static class ChordInversions
{
    public static int CountOf(string kind, string added) =>
        ChordQualities.Find(kind) is { } quality ? ChordTones.Offsets(new ChordSpec(0, quality) { Added = added }).Count : 0;
}
