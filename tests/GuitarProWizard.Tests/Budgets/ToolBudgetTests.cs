using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Budgets;

/// <summary>
/// Budget (owner 2026-12-11): every Editor score tool, run on the whole 1000-bar song, and its Undo and Redo, take under 1 s. Repeat selected is accepted at
/// about 1.2 s (SS-PERF-TOOLSRUN), so its ceiling is 1.5 s. The tools run the way <see cref="ToolRunner"/> runs them (the dialog answers with the tool's default
/// settings); nothing is drawn. The tools that have an outside effect or are view commands are left out, as in the Benchmarks <c>baseline</c> command (BaselineTools).
/// </summary>
[Collection(BudgetCollection.Name)]
[Trait("Category", "Budget")]
public sealed class ToolBudgetTests(ITestOutputHelper output)
{
    private const double BudgetMilliseconds = 1000;

    // Accepted misses, each with its own ceiling: Repeat selected runs 1.2 s (real alphaTab work, accepted in SS-PERF-TOOLSRUN).
    private static readonly Dictionary<string, double> AcceptedCeilings = new()
    {
        ["repeat-selected"] = 1500,
    };
    private const string WarmUpBar = ":8 0.6 2.6 3.5 0.4 2.4 3.3 0.2 2.2";
    private const int WarmUpBars = 8;

    // The same tools BaselineTools.OutsideEffects leaves out: a file, a dialog, sound, live input or a clipboard is part of their run.
    private static readonly HashSet<string> OutsideEffects =
    [
        "export-selection-midi", "merge-midi", "open-song-in-roll", "new-part", "copy-paste-curve", "copy-lane-values", "paste-lane-values", "record-while-playing",
        "play-from-bar", "hear-stamp-chord", "stop-all-sound", "tap-tempo", "computer-keyboard-piano", "computer-keyboard-entry", RepeatLastTool.Id,
    ];

    [BudgetFact]
    public void EveryScoreTool_AndItsUndoAndRedo_TakeUnderOneSecondOnTheThousandBarSong() => Measure(withRoll: false);

    /// <summary>With the piano roll's keeper set, as in the window once the roll showed: every change also runs through it.</summary>
    [BudgetFact]
    public void EveryScoreTool_WithThePianoRollInStep_TakesUnderOneSecondOnTheThousandBarSong() => Measure(withRoll: true);

    /// <summary>The length keys and Tie are no registered tools, and a new time signature lays the whole song out again.</summary>
    [BudgetFact]
    public void TheLengthKeys_TheTie_AndANewTimeSignature_TakeUnderOneSecondOnTheThousandBarSong()
    {
        BudgetSupport.UseNormalPriority();
        using var screen = new EditorScreen(new EditorSong(BudgetSupport.ThousandBarScore(), "", SongPlace.New, [], []));
        screen.Selection.SelectSong(screen.Score);
        var positions = screen.Selection.Items.Select(item => item.Position).Distinct().ToList();
        var misses = new List<string>();

        TimeCommand(screen, new DotCommand(positions, 1), misses);
        TimeCommand(screen, new ScaleLengthsCommand(positions, false), misses);
        TimeCommand(screen, new TimeSignatureCommand(0, 3, 4), misses);
        var split = new SplitCommand(positions);
        TimeCommand(screen, split, misses);
        // Each second half can be tied to its first half: the drums do not tie, and a rest has nothing to hold.
        Assert.True(screen.Apply(split).Success);
        var secondHalves = split.ChangedPositions.Where(position => position.Beat % 2 == 1 && IsTieable(screen.Score, position)).ToList();
        TimeCommand(screen, new TieCommand(secondHalves), misses);

        Assert.True(misses.Count == 0, "Over the budget: " + string.Join("; ", misses));
    }

    private static bool IsTieable(Score score, BeatPosition position)
    {
        var staff = score.Tracks[position.Track].Staves[position.Staff];
        var beat = staff.Bars[position.Bar].Voices[position.Voice].Beats[position.Beat];
        return beat.Notes.Count > 0 && staff.IsStringed && !staff.IsPercussion;
    }

    /// <summary>Runs, undoes and redoes the command, then undoes it again so the next one finds the song as it was.</summary>
    private void TimeCommand(EditorScreen screen, IEditCommand command, List<string> misses)
    {
        EditResult result = EditResult.Refused("not run");
        double run = BudgetSupport.Milliseconds(() => result = screen.Apply(command));
        Assert.True(result.Success, $"{command.Description}: {result.Message}");
        double undo = BudgetSupport.Milliseconds(() => Assert.True(screen.Undo().Success));
        double redo = BudgetSupport.Milliseconds(() => Assert.True(screen.Redo().Success));
        Assert.True(screen.Undo().Success);
        string line = $"{command.Description}: run {run:0} ms, undo {undo:0} ms, redo {redo:0} ms";
        output.WriteLine(line);
        if (Math.Max(run, Math.Max(undo, redo)) >= BudgetMilliseconds)
        {
            misses.Add(line);
        }
    }

    private void Measure(bool withRoll)
    {
        BudgetSupport.UseNormalPriority();
        using var folder = new TempFolder("budget-tools");
        var rangeStore = TrackRanges.Store;
        TrackRanges.Store = new TrackRangeStore(folder.Path);
        PerfLog.Configure(false, folder.Path);
        try
        {
            RunAllTools(new ToolSettingsStore(folder.Path), withRoll);
        }
        finally
        {
            TrackRanges.Store = rangeStore;
        }
    }

    private void RunAllTools(ToolSettingsStore store, bool withRoll)
    {
        using var screen = new EditorScreen(new EditorSong(BudgetSupport.ThousandBarScore(), "", SongPlace.New, [], []));
        using var sync = withRoll ? new RollSync(screen) : null;
        screen.RollSync = sync;
        var runner = new ToolRunner(store, request => request.Values);
        var misses = new List<string>();
        int measured = 0;
        foreach (var tool in EditorTools.Registry.All.Where(tool => !tool.NoTrial && !OutsideEffects.Contains(tool.Id)))
        {
            WarmUp(tool, store);
            screen.Selection.SelectSong(screen.Score);
            int stepsBefore = screen.History.UndoSteps;
            EditResult result = EditResult.Refused("not run");
            double run = BudgetSupport.Milliseconds(() => result = runner.Run(tool, screen));
            double undo = 0;
            double redo = 0;
            if (result.Success && screen.History.UndoSteps > stepsBefore)
            {
                undo = BudgetSupport.Milliseconds(() => Assert.True(screen.Undo().Success, $"{tool.Id}: undo failed"));
                redo = BudgetSupport.Milliseconds(() => Assert.True(screen.Redo().Success, $"{tool.Id}: redo failed"));
                Assert.True(screen.Undo().Success, $"{tool.Id}: undo after redo failed");
            }

            measured++;
            double ceiling = AcceptedCeilings.GetValueOrDefault(tool.Id, BudgetMilliseconds);
            output.WriteLine($"{tool.Id}: {(result.Success ? "ran" : "refused")}, run {run:0} ms, undo {undo:0} ms, redo {redo:0} ms (ceiling {ceiling:0})");
            if (Math.Max(run, Math.Max(undo, redo)) >= ceiling)
            {
                misses.Add($"{tool.Id} run {run:0} undo {undo:0} redo {redo:0} ms (ceiling {ceiling:0})");
            }
        }

        Assert.True(measured >= 30, $"Only {measured} tools were measured; the tool list changed.");
        Assert.True(misses.Count == 0, "Over the budget: " + string.Join("; ", misses));
    }

    /// <summary>The tool runs once on a small song first (not timed), so the timed run does not include the one-off start-up of the code it uses.</summary>
    private static void WarmUp(EditorTool tool, ToolSettingsStore store)
    {
        string alphaTex = "\\title \"Warm up\" . \\track \"Guitar\" " + string.Join(" | ", Enumerable.Repeat(WarmUpBar, WarmUpBars));
        using var small = new EditorScreen(new EditorSong(ScoreReader.ImportAlphaTex(alphaTex), "", SongPlace.New, [], []));
        small.Selection.SelectSong(small.Score);
        try
        {
            new ToolRunner(store, request => request.Values).Run(tool, small);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Only the warm-up failed; the timed run reports what the tool does on the real song.
            _ = error;
        }
    }
}
