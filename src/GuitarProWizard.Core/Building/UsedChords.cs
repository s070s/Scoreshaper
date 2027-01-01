using AlphaTab.Collections;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// A chord name on a beat is only a link into the chord list of its staff, and deleting the name or the bar leaves the entry in the
/// list. This is the one place that says which entries a beat still uses.
/// </summary>
public static class UsedChords
{
    /// <summary>The ids of the chords that a beat of the staff names.</summary>
    public static HashSet<string> Of(Staff staff) =>
        staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
            .Select(beat => beat.ChordId).Where(chordId => !string.IsNullOrEmpty(chordId)).OfType<string>().ToHashSet();

    /// <summary>
    /// Runs the write with only the used entries in each chord list, in their old order. The old lists are put back afterwards, so
    /// Undo still finds its entries. A list is replaced, never changed, so a backup that reads it at the same time keeps it whole.
    /// </summary>
    public static byte[] WriteWithoutTheRest(Score score, Func<byte[]> write)
    {
        var before = score.Tracks.SelectMany(track => track.Staves).Select(staff => (Staff: staff, staff.Chords)).ToList();
        try
        {
            foreach (var (staff, chords) in before)
            {
                if (chords is not null)
                {
                    staff.Chords = OnlyThose(chords, Of(staff));
                }
            }

            return write();
        }
        finally
        {
            before.ForEach(entry => entry.Staff.Chords = entry.Chords);
        }
    }

    // The same list when every entry is used, so such a song is written as it always was.
    private static IMap<string, Chord> OnlyThose(IMap<string, Chord> chords, HashSet<string> used)
    {
        var ids = chords.Keys().ToList();
        if (ids.All(used.Contains))
        {
            return chords;
        }

        var kept = new Map<string, Chord>();
        foreach (string chordId in ids.Where(used.Contains))
        {
            kept.Set(chordId, chords.Get(chordId)!);
        }

        return kept;
    }
}
