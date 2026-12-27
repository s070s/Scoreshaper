using AlphaTab.Model;
using GuitarProWizard.Core.Tracks;

namespace GuitarProWizard.Core.Building;

/// <summary>
/// alphaTab numbers every new bar, voice, beat and note from counters that all threads share, so one song can hold a number twice.
/// The Guitar Pro file links these by number, so one of the two would stand at both places.
/// </summary>
public static class UniqueIds
{
    /// <summary>Numbers the song anew when a number is there twice; else changes nothing, so kept numbers stay.</summary>
    public static void Ensure(Score score)
    {
        if (HasDouble(score))
        {
            TrackListEditor.RenumberIds(score);
        }
    }

    /// <summary>True when two notes of the song have one number: then the numbers do not say which note was made first.</summary>
    public static bool HasDoubleNoteNumber(Score score) => IsRepeated(ScoreFacts.AllNotes(score).Select(note => note.Id));

    private static bool HasDouble(Score score)
    {
        var bars = ScoreFacts.AllBars(score).ToList();
        var voices = bars.SelectMany(bar => bar.Voices).ToList();
        var beats = voices.SelectMany(voice => voice.Beats).ToList();
        return IsRepeated(bars.Select(bar => bar.Id))
            || IsRepeated(voices.Select(voice => voice.Id))
            || IsRepeated(beats.Select(beat => beat.Id))
            || IsRepeated(beats.SelectMany(beat => beat.Notes).Select(note => note.Id));
    }

    private static bool IsRepeated(IEnumerable<double> ids)
    {
        var seen = new HashSet<double>();
        return !ids.All(seen.Add);
    }
}
