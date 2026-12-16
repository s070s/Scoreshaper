using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A beat drawn as a slash (Bar, Make slashes) keeps its notes, and alphaTab still draws the sharp or flat of its hidden note over the slash. For the drawing only the
/// sign of those notes is switched off; the caller puts every note back, so nothing is saved or played differently.
/// </summary>
public static class SlashedBeatSigns
{
    /// <summary>Switches the sign off on the notes of slashed beats in the bars; returns what to give back to <see cref="Restore"/>.</summary>
    public static List<(Note Note, NoteAccidentalMode Mode)> Hide(IEnumerable<Bar> bars)
    {
        var hidden = bars
            .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Where(beat => beat.Slashed).SelectMany(beat => beat.Notes)
            .Select(note => (note, note.AccidentalMode))
            .ToList();
        hidden.ForEach(item => item.note.AccidentalMode = NoteAccidentalMode.ForceNone);
        return hidden;
    }

    /// <summary>Gives every note the sign choice it had before <see cref="Hide"/>.</summary>
    public static void Restore(List<(Note Note, NoteAccidentalMode Mode)> hidden) => hidden.ForEach(item => item.Note.AccidentalMode = item.Mode);
}
