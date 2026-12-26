using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Sets one harmonic kind on the selected notes, or takes the harmonics off (the Harmonic dialog; the roll's harmonic tools set the same marks).
/// Taking a harmonic off leaves the note on its fret. Setting one moves the note to the fret of its string that rings the pitch it sounds now as the harmonic, as the
/// roll does; when no fret does, the harmonic is set on the fret where the note is, as in Guitar Pro, and it sounds higher. A natural harmonic goes to the 12th, 7th,
/// 5th or 4th fret; every other kind is touched <paramref name="touchFret"/> frets above the fretted note (12 is the octave of a pinch, semi and feedback harmonic).
/// A beat that has no place (a drum hit, no strings, a tied note, a fret where nothing rings) is skipped and named. One undo step.
/// </summary>
public sealed class HarmonicCommand(IReadOnlyList<SelectedItem> items, HarmonicType kind, int touchFret = HarmonicCommand.OctaveTouch) : NoteEffectCommand(items)
{
    public const int OctaveTouch = 12;

    public override string Description => kind == HarmonicType.None ? "Remove harmonic" : $"Set {KindWords} harmonic";

    protected override string NothingChangesSentence => kind == HarmonicType.None ? "The selected notes have no harmonic." : $"The selected notes have this {KindWords} harmonic already.";

    private string KindWords => kind == HarmonicType.Tap ? "tapped" : kind.ToString().ToLowerInvariant();

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        if (WhyNot(beat, notes) is not null)
        {
            return EffectPlan.Skip;
        }

        return notes.All(note => PlaceOf(note) is { } place && place.Fret == note.Fret && place.Type == note.HarmonicType && place.Value == note.HarmonicValue)
            ? EffectPlan.Already
            : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) => WhyNot(beat, notes) ?? SkipReason.NoHarmonicPlace;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        foreach (var note in notes)
        {
            var place = PlaceOf(note)!.Value;
            note.Fret = place.Fret;
            note.HarmonicType = place.Type;
            note.HarmonicValue = place.Value;
        }
    }

    /// <summary>Why the beat cannot take the harmonic: a drum hit, no strings, a tied note, or no place; null when it can.</summary>
    private SkipReason? WhyNot(Beat beat, IReadOnlyList<Note> notes)
    {
        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion)
        {
            return SkipReason.Drum;
        }

        if (!staff.IsStringed)
        {
            return SkipReason.NoStrings;
        }

        // A tied note holds the fret of the note before it, so changing one piece would break the tie.
        if (!notes.All(ChordWriting.IsRemovable))
        {
            return SkipReason.Tied;
        }

        return notes.All(note => PlaceOf(note) is not null) ? null : SkipReason.NoHarmonicPlace;
    }

    /// <summary>The note without its harmonic: it stays on its fret (the roll's harmonic tools share this).</summary>
    internal static (int Fret, HarmonicType Type, double Value) TakenOff(Note note) => ((int)note.Fret, HarmonicType.None, 0);

    /// <summary>The fret, kind and touch value of the harmonic asked for, at the pitch the note sounds now where possible; null when there is no such place.</summary>
    private (int Fret, HarmonicType Type, double Value)? PlaceOf(Note note)
    {
        if (kind == HarmonicType.None)
        {
            return TakenOff(note);
        }

        // How far above the open string the note sounds now, whatever its fret and harmonic.
        int reach = (int)note.Fret + (int)(note.RealValue - note.RealValueWithoutHarmonic);
        var place = SoundingPlace(kind, reach, IsTouchChosen ? touchFret : OctaveTouch);
        return place is { } found && StaffPitch.FretFits(note.Beat.Voice.Bar.Staff, found.Fret) ? (found.Fret, kind, found.Value) : KeepFret(note);
    }

    /// <summary>
    /// The fret and value of a harmonic of this kind that sounds <paramref name="reach"/> semitones above the open string; a natural one has a place of its
    /// own, every other kind is touched <paramref name="touch"/> frets above the fretted note. Null when there is none; the fret may be off the neck.
    /// </summary>
    internal static (int Fret, double Value)? SoundingPlace(HarmonicType type, int reach, double touch)
    {
        if (type == HarmonicType.Natural)
        {
            return HarmonicPitches.TryNaturalNode(reach, out int node) ? (node, node) : null;
        }

        int above = HarmonicPitches.Above(touch);
        return above == 0 ? null : (reach - above, touch);
    }

    /// <summary>
    /// Where no fret rings the current pitch as the harmonic, the note keeps its fret and the harmonic is set on it, as Guitar Pro does (a natural harmonic on fret 5,
    /// an artificial or pinch harmonic touched 12 frets above fret 5); null when that harmonic would ring nothing.
    /// </summary>
    private (int Fret, HarmonicType Type, double Value)? KeepFret(Note note)
    {
        double value = kind == HarmonicType.Natural ? note.Fret : IsTouchChosen ? touchFret : OctaveTouch;
        return HarmonicPitches.Rings(value) ? ((int)note.Fret, kind, value) : null;
    }

    /// <summary>Only an artificial and a tapped harmonic take the touch point from the dialog; the others ring an octave up.</summary>
    private bool IsTouchChosen => kind is HarmonicType.Artificial or HarmonicType.Tap;
}
