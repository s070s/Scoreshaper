using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// A .gp3, .gp4 or .gp5 file gives a loudness to notes only, so alphaTab leaves every beat without notes at forte: a note typed on such a rest was suddenly
/// loud. Each gets the loudness of the last beat with notes before it in its voice, those before the first note that of the first note.
/// </summary>
internal static class OldRestLoudnessFixer
{
    public static void Fix(Score score)
    {
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            int voices = staff.Bars.Select(bar => bar.Voices.Count).DefaultIfEmpty().Max();
            for (int voice = 0; voice < voices; voice++)
            {
                FixVoice(staff, voice);
            }
        }
    }

    private static void FixVoice(Staff staff, int voice)
    {
        var beats = staff.Bars.Where(bar => voice < bar.Voices.Count).SelectMany(bar => bar.Voices[voice].Beats).ToList();
        var firstWithNotes = beats.Find(beat => beat.Notes.Count > 0);
        if (firstWithNotes is null)
        {
            return;
        }

        var loudness = firstWithNotes.Dynamics;
        foreach (var beat in beats)
        {
            if (beat.Notes.Count > 0)
            {
                loudness = beat.Dynamics;
            }
            else
            {
                beat.Dynamics = loudness;
            }
        }
    }
}
