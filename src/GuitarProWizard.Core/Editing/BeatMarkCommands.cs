using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What the commands that set one Guitar Pro mark of a whole beat on a guitar or bass track share (golpe, rasgueado, wah pedal, barre line): the beat of each selected
/// note takes the mark, so a chord takes it together. A drum beat and a beat of a track without strings are skipped and named, a beat that has the mark already is left.
/// One undo step (<see cref="NoteEffectCommand"/>).
/// </summary>
public abstract class StringedBeatCommand(IReadOnlyList<SelectedItem> items) : NoteEffectCommand(items)
{
    protected abstract bool HasMark(Beat beat);

    protected abstract void SetMark(Beat beat);

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion || !staff.IsStringed)
        {
            return EffectPlan.Skip;
        }

        return HasMark(beat) ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override void Write(Beat beat, IReadOnlyList<Note> notes) => SetMark(beat);
}

/// <summary>Golpe (a tap of the guitar's body with the thumb or a finger) on the beat of the selected notes, or none to take it off.</summary>
public sealed class GolpeCommand(IReadOnlyList<SelectedItem> items, GolpeType type) : StringedBeatCommand(items)
{
    public override string Description => type == GolpeType.None ? "Remove golpe" : "Add golpe";

    protected override string NothingChangesSentence => type == GolpeType.None ? "The selected notes have no golpe." : "The selected notes have this golpe already.";

    protected override bool HasMark(Beat beat) => beat.Golpe == type;

    protected override void SetMark(Beat beat) => beat.Golpe = type;
}

/// <summary>A rasgueado pattern (a strummed run of right-hand fingers) on the beat of the selected notes, or none to take it off.</summary>
public sealed class RasgueadoCommand(IReadOnlyList<SelectedItem> items, Rasgueado pattern) : StringedBeatCommand(items)
{
    public override string Description => pattern == Rasgueado.None ? "Remove rasgueado" : "Add rasgueado";

    protected override string NothingChangesSentence => pattern == Rasgueado.None ? "The selected notes have no rasgueado." : "The selected notes have this rasgueado already.";

    protected override bool HasMark(Beat beat) => beat.Rasgueado == pattern;

    protected override void SetMark(Beat beat) => beat.Rasgueado = pattern;
}

/// <summary>The wah pedal, open or closed, on the beat of the selected notes, or none to take it off.</summary>
public sealed class WahPedalCommand(IReadOnlyList<SelectedItem> items, WahPedal pedal) : StringedBeatCommand(items)
{
    public override string Description => pedal == WahPedal.None ? "Remove wah-wah" : "Add wah-wah";

    protected override string NothingChangesSentence => pedal == WahPedal.None ? "The selected notes have no wah-wah." : "The selected notes have this wah-wah already.";

    protected override bool HasMark(Beat beat) => beat.WahPedal == pedal;

    protected override void SetMark(Beat beat) => beat.WahPedal = pedal;
}

/// <summary>A full or half barre line with its fret on the beat of the selected notes, or none to take it off.</summary>
public sealed class BarreCommand(IReadOnlyList<SelectedItem> items, BarreShape shape, int fret) : StringedBeatCommand(items)
{
    public const int HighestFret = 24;

    /// <summary>The fret alphaTab keeps on a beat that has no barre line.</summary>
    private const int NoBarreFret = -1;

    public override string Description => shape == BarreShape.None ? "Remove barre line" : "Add barre line";

    protected override string NothingChangesSentence => shape == BarreShape.None ? "The selected notes have no barre line." : "The selected notes have this barre line already.";

    protected override string SettingsProblem => shape == BarreShape.None || fret is >= 1 and <= HighestFret ? "" : $"The barre fret is 1 to {HighestFret}.";

    protected override bool HasMark(Beat beat) => beat.BarreShape == shape && (shape == BarreShape.None || beat.BarreFret == fret);

    protected override void SetMark(Beat beat)
    {
        beat.BarreShape = shape;
        beat.BarreFret = shape == BarreShape.None ? NoBarreFret : fret;
    }
}

/// <summary>The circled string number drawn by a note (on a tab it names the string), on the selected notes or off.</summary>
public sealed class StringNumberCommand(IReadOnlyList<SelectedItem> items, bool isOn = true) : NoteMarkCommand(items, NoteFlag.StringNumber, isOn)
{
    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes) =>
        beat.Voice.Bar.Staff.IsStringed && !beat.Voice.Bar.Staff.IsPercussion ? base.Plan(beat, notes) : EffectPlan.Skip;

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) => SkipRules.PitchReasonFor(beat, chosen: notes);
}
