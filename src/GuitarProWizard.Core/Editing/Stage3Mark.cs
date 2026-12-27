using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// One stage 3 mark that lives on a beat (a dynamic, hairpin, octave line, slur ...), declared once. A mark in <see cref="Stage3Marks.All"/> gets for free:
/// the apply and clear command (<see cref="Stage3MarkCommand"/>, one undo step, named in plain words), the copy with the notes (the beat copy that copy, paste
/// and undo make carries every beat setting), the hover tip on the sheet, and the Guitar Pro save check (<see cref="Stage2Marks"/>: a mark the file would lose
/// refuses the save; a mark with <see cref="RoundedWhat"/> only adds a part to the "What a Guitar Pro save keeps" warning).
/// <paramref name="Name"/> is the plain lower-case name ("octave line"). <paramref name="Read"/> gives the mark's value as text, or null when the beat has
/// none; the same text must come back from a reopened file. <paramref name="Write"/> sets a value <paramref name="Read"/> gave. <paramref name="Clear"/> takes the mark off.
/// <paramref name="RoundedWhat"/> is null when the file keeps the mark exactly, else the end of the warning part ("became a plain slur").
/// <paramref name="TipWords"/> gives the words the hover tip shows for a value of <paramref name="Read"/>; null when that text is shown as it is.
/// </summary>
public sealed record Stage3Mark(
    string Name,
    Func<Beat, string?> Read,
    Action<Beat, string> Write,
    Action<Beat> Clear,
    bool AppliesToDrums = true,
    string? RoundedWhat = null,
    Func<string, string>? TipWords = null);

/// <summary>The stage 3 marks the Editor knows. A later mark task adds its <see cref="Stage3Mark"/> to <see cref="All"/> and nothing else is needed for the shared rules.</summary>
public static class Stage3Marks
{
    /// <summary>Every registered mark; the order is the order of the hover tip.</summary>
    public static readonly IReadOnlyList<Stage3Mark> All = [LoudnessTools.Dynamic, LoudnessTools.Hairpin, SlurTool.Slur, FermataTool.Fermata, OctaveTools.Octave, AccidentalTool.Hidden, StemTool.Stem, BeamTool.Beam, SlashTool.Slash];

    /// <summary>The hover tip of a beat ("Octave line: 8va"), or "" when the beat has no stage 3 mark.</summary>
    public static string TipFor(Beat beat, IReadOnlyList<Stage3Mark>? marks = null)
    {
        var tips = (marks ?? All)
            .Select(mark => (Mark: mark, Value: mark.Read(beat)))
            .Where(entry => !string.IsNullOrEmpty(entry.Value))
            .Select(entry => $"{Capitalised(entry.Mark.Name)}: {entry.Mark.TipWords?.Invoke(entry.Value!) ?? entry.Value}");
        return string.Join("; ", tips);
    }

    internal static string Capitalised(string name) => $"{char.ToUpperInvariant(name[0])}{name[1..]}";
}

/// <summary>
/// Sets one <see cref="Stage3Mark"/> value on the beats of the selected notes, or takes the mark off (value null): one undo step for the whole selection,
/// beats that cannot take the mark skipped and named, a drum track refused when the mark does not apply to drums. The undo step is named "Add octave line" or
/// "Remove octave line". A mark that sits on a beat with no notes (a rest) is the job of the mark's own command.
/// </summary>
public sealed class Stage3MarkCommand(IReadOnlyList<SelectedItem> items, Stage3Mark mark, string? value) : NoteEffectCommand(items)
{
    public override string Description => $"{(value is null ? "Remove" : "Add")} {mark.Name}";

    protected override string NothingChangesSentence => value is null ? $"The selected notes have no {mark.Name}." : $"The selected notes have this {mark.Name} already.";

    protected override string RefusalFor(IReadOnlyCollection<Beat> beats) =>
        !mark.AppliesToDrums && beats.All(beat => beat.Voice.Bar.Staff.IsPercussion) ? $"{Stage3Marks.Capitalised(mark.Name)} does not apply to a drum track." : "";

    protected override EffectPlan Plan(Beat beat, IReadOnlyList<Note> notes)
    {
        if (!mark.AppliesToDrums && beat.Voice.Bar.Staff.IsPercussion)
        {
            return EffectPlan.Skip;
        }

        return mark.Read(beat) == value ? EffectPlan.Already : EffectPlan.Write;
    }

    protected override SkipReason SkipReasonFor(Beat beat, IReadOnlyList<Note> notes) => SkipReason.MarkNotOnDrums;

    protected override void Write(Beat beat, IReadOnlyList<Note> notes)
    {
        if (value is null)
        {
            mark.Clear(beat);
            return;
        }

        mark.Write(beat, value);
    }
}

/// <summary>The run of one menu line of a stage 3 mark: the selected notes get the value, or lose the mark when every one of them has that value already (the same line clears).</summary>
public static class Stage3MarkTool
{
    public static EditResult Run(EditorScreen screen, Stage3Mark mark, string value)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(screen.Score, screen.Selection.Items, notesByBeat);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        bool allHaveIt = notesByBeat.Keys.All(beat => mark.Read(beat) == value);
        return screen.Apply(new Stage3MarkCommand(screen.Selection.Items, mark, allHaveIt ? null : value));
    }
}
