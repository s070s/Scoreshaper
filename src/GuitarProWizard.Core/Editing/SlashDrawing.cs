using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A beat drawn as a slash (Bar, Make slashes) keeps its notes, and alphaTab draws much of what hangs on them over and beside the slash: signs, brackets, bends,
/// fingering and dots at the heights of the hidden notes. It also cannot draw a slash on a tab without a staff. For the drawing only the notes are changed; the
/// caller puts everything back, so nothing is saved or played differently.
/// </summary>
public static class SlashDrawing
{
    // The pitches alphaTab writes on the middle line of each clef (B4, D3, C4 and A3).
    private const int TrebleMiddleLine = 71;
    private const int BassMiddleLine = 50;
    private const int AltoMiddleLine = 60;
    private const int TenorMiddleLine = 57;
    private const int SemitonesPerOctave = 12;

    /// <summary>True for a staff with the tab and no standard notation.</summary>
    internal static bool ShowsOnlyTab(Staff staff) => staff.ShowTablature && !staff.ShowStandardNotation;

    /// <summary>Makes the slashed beats of the bars ready to be drawn; returns what to give back to <see cref="Restore"/>.</summary>
    public static List<Action> Hide(IEnumerable<Bar> bars)
    {
        var putBack = new List<Action>();
        var slashed = bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Where(beat => beat.Slashed).ToList();
        foreach (var beat in slashed)
        {
            // alphaTab cannot draw the stem of a slash on a tab without a staff: the tab shows its numbers instead.
            if (ShowsOnlyTab(beat.Voice.Bar.Staff))
            {
                beat.Slashed = false;
                putBack.Add(() => beat.Slashed = true);
                continue;
            }

            HideWhatHangsOnTheNotes(beat, putBack);
        }

        return putBack;
    }

    /// <summary>Puts every beat and note back as it was before <see cref="Hide"/>.</summary>
    public static void Restore(List<Action> putBack)
    {
        for (int index = putBack.Count - 1; index >= 0; index--)
        {
            putBack[index]();
        }
    }

    private static void HideWhatHangsOnTheNotes(Beat beat, List<Action> putBack)
    {
        var notes = beat.Notes.ToList();
        notes.ForEach(note => HideSigns(note, putBack));
        if (beat.Dots > 0 && notes.Count > 0)
        {
            LeaveOneDot(beat, notes, putBack);
        }

        // On a staff with a tab, a tied note would get its number there; the tab draws a slash instead.
        if (beat.Voice.Bar.Staff.ShowTablature)
        {
            foreach (var note in notes.Where(note => note.IsTieDestination))
            {
                note.IsTieDestination = false;
                putBack.Add(() => note.IsTieDestination = true);
            }
        }
    }

    private static void HideSigns(Note note, List<Action> putBack)
    {
        var before = (note.AccidentalMode, note.IsGhost, note.HarmonicType, note.BendType, note.LeftHandFinger, note.RightHandFinger);
        note.AccidentalMode = NoteAccidentalMode.ForceNone;
        note.IsGhost = false;
        if (note.HarmonicType != HarmonicType.Natural)
        {
            note.HarmonicType = HarmonicType.None;
        }

        note.BendType = BendType.None;
        note.LeftHandFinger = Fingers.Unknown;
        note.RightHandFinger = Fingers.Unknown;
        putBack.Add(() => (note.AccidentalMode, note.IsGhost, note.HarmonicType, note.BendType, note.LeftHandFinger, note.RightHandFinger) = before);
    }

    /// <summary>
    /// alphaTab gives every shown note its own dot at the note's height. One note is left, moved to the middle line beside the slash. A note tied into the next
    /// bar stays where it is: alphaTab reads its height there and fails when it was not placed.
    /// </summary>
    private static void LeaveOneDot(Beat beat, List<Note> notes, List<Action> putBack)
    {
        var tiedOn = notes.Where(IsTiedIntoNextBar).ToList();
        var shown = tiedOn.Count > 0 ? tiedOn : notes.Take(1).ToList();
        foreach (var note in notes.Except(shown).Where(note => note.IsVisible))
        {
            note.IsVisible = false;
            putBack.Add(() => note.IsVisible = true);
        }

        if (tiedOn.Count == 0 && !beat.Voice.Bar.Staff.IsPercussion)
        {
            MoveToMiddleLine(shown[0], putBack);
        }
    }

    private static bool IsTiedIntoNextBar(Note note) =>
        note.TieDestination is { } next && next.Beat.Voice.Bar.Index != note.Beat.Voice.Bar.Index;

    private static void MoveToMiddleLine(Note note, List<Action> putBack)
    {
        int middleLine = note.Beat.Voice.Bar.Clef switch
        {
            Clef.F4 => BassMiddleLine,
            Clef.C3 => AltoMiddleLine,
            Clef.C4 => TenorMiddleLine,
            _ => TrebleMiddleLine,
        };
        double distance = middleLine - note.DisplayValue;
        var before = (note.Fret, note.Octave, note.Tone);
        if (note.IsStringed)
        {
            note.Fret += distance;
        }
        else
        {
            double value = (note.Octave * SemitonesPerOctave) + note.Tone + distance;
            note.Octave = Math.Floor(value / SemitonesPerOctave);
            note.Tone = value - (note.Octave * SemitonesPerOctave);
        }

        putBack.Add(() => (note.Fret, note.Octave, note.Tone) = before);
    }
}
