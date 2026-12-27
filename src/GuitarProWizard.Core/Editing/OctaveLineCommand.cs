using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// An octave line (8va, 8vb, 15ma, 15mb; Regular takes it off) over the selected notes. Each voice of the selection gets its own line: every beat from its first to its last
/// selected note carries the line, over barlines too (a Guitar Pro file keeps it as that mark on each of its beats). The notes are drawn an octave (or two) lower under an
/// 8va or 15ma and higher under an 8vb or 15mb; the sound is not changed. One undo step.
/// </summary>
public sealed class OctaveLineCommand(IReadOnlyList<SelectedItem> items, Ottavia line) : IEditCommand
{
    public const string NothingSelectedSentence = "Select at least one note for an octave line.";

    private readonly List<(BeatPosition Position, Ottavia Before)> changed = [];
    private readonly FilledRestVoices restVoices = new();

    public string Description => line == Ottavia.Regular ? "Remove octave line" : "Add octave line";

    public EditResult Apply(Score score)
    {
        string problem = HairpinCommand.Ranges(score, items, out var ranges, NothingSelectedSentence, fewest: 1);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        // A held note is one note, so both of its parts carry the line or neither does.
        ranges = [.. ranges.Select(SlurCommand.OverHeldBeats)];
        if (line != Ottavia.Regular)
        {
            ranges = HairpinCommand.WithRestsInUnusedBars(ranges, restVoices);
        }

        changed.Clear();
        var beats = ranges.SelectMany(range => range).ToList();
        foreach (var beat in beats.Where(beat => beat.Ottava != line))
        {
            changed.Add((BeatPosition.Of(beat), beat.Ottava));
            beat.Ottava = line;
        }

        if (changed.Count == 0)
        {
            return EditResult.Refused(line == Ottavia.Regular ? "The selected notes have no octave line." : "The selected notes have this octave line already.");
        }

        return EditResult.Done([.. beats.Select(beat => (int)beat.Voice.Bar.Index).Distinct().Order()]);
    }

    public void Undo(Score score)
    {
        foreach (var (position, before) in changed)
        {
            Selection.Find(score, position)!.Ottava = before;
        }

        restVoices.Undo();
    }
}

/// <summary>The four octave line menu lines and the octave line as a mark the shared stage 3 rules know (hover tip, copy, Guitar Pro save check; the file keeps it exactly, probe EXP-007).</summary>
public static class OctaveTools
{
    public const string Group = AccidentalTool.Group;

    public static Stage3Mark Octave { get; } = new(
        "octave line",
        beat => beat.Ottava == Ottavia.Regular ? null : beat.Ottava.ToString(),
        (beat, value) => beat.Ottava = Enum.Parse<Ottavia>(value),
        beat => beat.Ottava = Ottavia.Regular,
        // alphaTab's names are "_8va", "_15mb" and so on.
        TipWords: value => value.TrimStart('_'));

    /// <summary>The line sets this octave line on the selected notes, or takes it off when every note of the line has it already (the toggle rule of the other marks).</summary>
    public static Func<EditorScreen, ToolValues, EditResult> Run(Ottavia line) => (screen, _) =>
    {
        string problem = HairpinCommand.Ranges(screen.Score, screen.Selection.Items, out var ranges, OctaveLineCommand.NothingSelectedSentence, fewest: 1);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        bool hasIt = ranges.SelectMany(SlurCommand.OverHeldBeats).Where(beat => !BarRebuild.IsUnused(beat.Voice)).All(beat => beat.Ottava == line);
        return screen.Apply(new OctaveLineCommand(screen.Selection.Items, hasIt ? Ottavia.Regular : line));
    };
}
