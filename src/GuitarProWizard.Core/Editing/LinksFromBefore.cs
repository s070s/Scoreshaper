using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// alphaTab 1.8.4 throws (a NullReferenceException in TieGlyph) when the first drawn bar ends a tie, hammer-on, pull-off, slide or slur whose start
/// is in a bar that is not drawn. Those links are hidden for the drawing only: the song is never changed, and a link inside the window is drawn as usual.
/// </summary>
internal static class LinksFromBefore
{
    /// <summary>Hides the links into the bars from before <paramref name="firstBar"/> (or from notes that are gone). Returns what to run to put them back.</summary>
    public static List<Action> Hide(IEnumerable<Bar> bars, int firstBar)
    {
        var putBack = new List<Action>();
        var beats = bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).ToList();
        foreach (var beat in beats)
        {
            HideBeatArc(beat, firstBar, putBack);
            foreach (var note in beat.Notes)
            {
                HideNoteLinks(note, firstBar, putBack);
            }
        }

        foreach (var beat in beats.Where(beat => beat.Index == 0 && beat.Voice.Bar.Index == firstBar))
        {
            HideLegatoSlur(beat, putBack);
        }

        return putBack;
    }

    private static bool IsNotDrawn(Note? start, int firstBar) =>
        start is null || start.Beat.Voice.Bar.Index < firstBar || !NoteLinks.IsInSong(start);

    private static void HideNoteLinks(Note note, int firstBar, List<Action> putBack)
    {
        if (note.IsTieDestination && IsNotDrawn(note.TieOrigin, firstBar))
        {
            note.IsTieDestination = false;
            putBack.Add(() => note.IsTieDestination = true);
        }

        if (note.EffectSlurOrigin is { } arcStart && IsNotDrawn(arcStart, firstBar))
        {
            note.EffectSlurOrigin = null;
            putBack.Add(() => note.EffectSlurOrigin = arcStart);
        }

        if (note.IsSlurDestination && IsNotDrawn(note.SlurOrigin, firstBar))
        {
            note.IsSlurDestination = false;
            putBack.Add(() => note.IsSlurDestination = true);
        }
    }

    private static void HideBeatArc(Beat beat, int firstBar, List<Action> putBack)
    {
        if (beat.EffectSlurOrigin is { } start && (start.Voice.Bar.Index < firstBar || !NoteLinks.IsInSong(start)))
        {
            beat.EffectSlurOrigin = null;
            putBack.Add(() => beat.EffectSlurOrigin = start);
        }
    }

    /// <summary>A legato slur that comes in from the bar before is cut at the bar line: the beat before stops being its start for the drawing.</summary>
    private static void HideLegatoSlur(Beat firstBeat, List<Action> putBack)
    {
        if (firstBeat.PreviousBeat is { IsLegatoOrigin: true } before)
        {
            before.IsLegatoOrigin = false;
            putBack.Add(() => before.IsLegatoOrigin = true);
        }
    }
}
