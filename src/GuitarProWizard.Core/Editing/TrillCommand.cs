using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>Where a trill's second note lies.</summary>
public enum TrillSecond
{
    /// <summary>The next note up in the scale.</summary>
    StepUp,

    /// <summary>The next note down in the scale.</summary>
    StepDown,

    /// <summary>One semitone up.</summary>
    SemitoneUp,

    /// <summary>One semitone down.</summary>
    SemitoneDown,

    /// <summary>A chosen fret on the note's own string.</summary>
    Fret,
}

/// <summary>
/// What a trill sets: where the second note lies (<paramref name="Scale"/> is used by the scale steps, <paramref name="Fret"/> by the chosen fret) and
/// how fast the two notes alternate (a note length: sixteenth, thirty-second or sixty-fourth).
/// </summary>
public sealed record TrillSettings(TrillSecond Second, Duration Speed, ScaleChoice Scale = default, int Fret = 0);

/// <summary>
/// Turns the selected notes into trills: Guitar Pro's trill mark with a second note on the note's own string and a speed, saved with the song; the MIDI
/// file plays the two notes one after the other for the whole length of the note. A beat where a second note has no playable fret (below 0 or above the
/// highest fret), or where a note is tied, a harmonic or on a track without strings, is skipped and named.
/// </summary>
public sealed class TrillCommand(IReadOnlyList<SelectedItem> items, TrillSettings settings) : NoteEffectCommand(items)
{
    public override string Description => "To Trill";

    protected override string NothingChangesSentence => "The selected notes are trills like this already.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        bool isPlayable = notes.All(note => MovePlanner.CheckMovable(note).Length == 0 && SecondFret(note) is not null);
        if (!isPlayable)
        {
            return EffectPlan.Skip;
        }

        return notes.All(IsTrillAlready) ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var note in notes)
        {
            note.TrillValue = TrillValueOf(note);
            note.TrillSpeed = settings.Speed;
        }
    }

    /// <summary>The fret of the second note on the note's string; null when it is the note itself or no fret can play it.</summary>
    private int? SecondFret(Note note)
    {
        int fret = settings.Second == TrillSecond.Fret ? settings.Fret : (int)note.Fret + Semitones(note);
        bool fits = StaffPitch.FretFits(note.Beat.Voice.Bar.Staff, fret) && fret != (int)note.Fret;
        return fits ? fret : null;
    }

    /// <summary>How far the second note lies from the note, in semitones (a scale step is one or two).</summary>
    private int Semitones(Note note)
    {
        int pitch = (int)note.RealValueWithoutHarmonic;
        return settings.Second switch
        {
            TrillSecond.StepUp => DiatonicStep.Step(pitch, settings.Scale, 1, OutsideDirection.Up) - pitch,
            TrillSecond.StepDown => DiatonicStep.Step(pitch, settings.Scale, -1, OutsideDirection.Down) - pitch,
            TrillSecond.SemitoneUp => 1,
            _ => -1,
        };
    }

    /// <summary>alphaTab stores the second note as a pitch: the open string (with the capo) plus its fret.</summary>
    private double TrillValueOf(Note note) => note.StringTuning + SecondFret(note)!.Value;

    private bool IsTrillAlready(Note note) => note.IsTrill && note.TrillValue == TrillValueOf(note) && note.TrillSpeed == settings.Speed;
}
