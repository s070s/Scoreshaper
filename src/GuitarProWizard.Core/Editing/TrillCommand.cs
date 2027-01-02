using AlphaTab.Model;
using GuitarProWizard.Core.Maps;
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
public sealed record TrillSettings(TrillSecond Second, Duration Speed, NoteScales? Scales = null, int Fret = 0);

/// <summary>
/// Turns the selected notes into trills: Guitar Pro's trill mark with a second note on the note's own string and a speed, saved with the song; the MIDI
/// file plays the two notes one after the other for the whole length of the note. A beat where a second note has no playable fret (below 0 or above the
/// highest fret), or where a note is a harmonic or on a track without strings, is skipped and named. A held note is one note: every part of its tie
/// gets the same second note and speed.
/// </summary>
public sealed class TrillCommand(IReadOnlyList<SelectedItem> items, TrillSettings settings) : NoteEffectCommand(items)
{
    public override string Description => "To trill";

    protected override string NothingChangesSentence => "The selected notes are trills like this already.";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        bool isPlayable = beat.Voice.Bar.Staff.IsStringed && notes.All(note => StaffPitch.IsPlain(note) && SecondFret(SkipRules.FirstOfTie(note)) is not null);
        if (!isPlayable)
        {
            return EffectPlan.Skip;
        }

        bool isDone = notes.All(note => SkipRules.TieOf(note).All(part => IsTrillAlready(part, TrillValueOf(SkipRules.FirstOfTie(note)))));
        return isDone ? EffectPlan.Already : EffectPlan.Write;
    }

    /// <summary>A held note can be a trill, so the tie is never the reason.</summary>
    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes)
    {
        var reason = SkipRules.PitchReasonFor(beat, chosen: notes);
        if (reason != SkipReason.Tied)
        {
            return reason;
        }

        return notes.All(StaffPitch.IsPlain) ? SkipReason.NoPlayablePlace : SkipReason.Harmonic;
    }

    protected override IEnumerable<Beat> AlsoTouched(Beat beat, IReadOnlyList<Note> notes) => notes.SelectMany(SkipRules.TieOf).Select(part => part.Beat);

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var note in notes)
        {
            var tie = SkipRules.TieOf(note);
            double second = TrillValueOf(tie[0]);
            foreach (var part in tie)
            {
                part.TrillValue = second;
                part.TrillSpeed = settings.Speed;
            }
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
            TrillSecond.StepUp => DiatonicStep.Step(pitch, settings.Scales!.Of(note), 1, OutsideDirection.Up) - pitch,
            TrillSecond.StepDown => DiatonicStep.Step(pitch, settings.Scales!.Of(note), -1, OutsideDirection.Down) - pitch,
            TrillSecond.SemitoneUp => 1,
            _ => -1,
        };
    }

    /// <summary>alphaTab stores the second note as a pitch: the open string (with the capo) plus its fret.</summary>
    private double TrillValueOf(Note note) => note.StringTuning + SecondFret(note)!.Value;

    private bool IsTrillAlready(Note note, double second) => note.IsTrill && note.TrillValue == second && note.TrillSpeed == settings.Speed;
}
