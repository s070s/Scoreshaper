using System.Diagnostics;
using System.Text.Json;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Benchmarks;

/// <summary>
/// Scenario 2 of the baseline: every score tool of <see cref="EditorTools"/> on the 1000-bar song with the whole song selected, run the way
/// <see cref="ToolRunner"/> runs a tool (the dialog answers with the tool's default settings), then Undo and Redo of it. Nothing is drawn: the
/// screen has no window, so these are the Core times of the edit itself.
/// Each tool runs in a child process of its own (<see cref="ChildCommand"/>) on a freshly opened song, so results do not stack, one tool
/// that never finishes is stopped at <see cref="TimeLimit"/> instead of slowing every tool after it, and one that crashes only costs its own row.
/// </summary>
public static class BaselineTools
{
    public const double BudgetMilliseconds = 1000;
    public const string Refused = "refused";
    public const string TimedOutNote = "stopped after";
    public const string ChildCommand = "baseline-tool";

    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(90);
    private static readonly JsonSerializerOptions RowJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private const string ViewToolReason = "a view, loop, setting or help command of the piano roll window; it needs the roll (EditorScreen.RollView) and changes nothing in the song";
    private const int ErrorTextLength = 300;

    // The tool runs once on this small song first (not measured), so the timed run does not include the one-off start-up of the code it uses.
    private const string WarmUpBar = ":8 0.6 2.6 3.5 0.4 2.4 3.3 0.2 2.2";
    private const int WarmUpBars = 8;

    // Tools whose run has an outside effect (a file, a dialog, sound, live input, a clipboard) or no work of its own; the rest of the NoTrial tools are view commands.
    private static readonly Dictionary<string, string> OutsideEffects = new()
    {
        ["export-selection-midi"] = "writes a MIDI file",
        ["merge-midi"] = "opens a file dialog and reads a MIDI file",
        ["open-song-in-roll"] = "opens a file dialog and another song",
        ["new-part"] = "writes a new song file",
        ["copy-paste-curve"] = "uses the roll's curve clipboard",
        ["copy-lane-values"] = "fills the roll's lane clipboard",
        ["paste-lane-values"] = "needs the roll's lane clipboard to be filled first",
        ["record-while-playing"] = "starts playback and recording from a MIDI keyboard",
        ["play-from-bar"] = "starts playback",
        ["hear-stamp-chord"] = "plays a chord on the sound output",
        ["stop-all-sound"] = "sends to the sound output",
        ["tap-tempo"] = "needs live taps",
        ["computer-keyboard-piano"] = "plays notes live from the computer keyboard",
        ["computer-keyboard-entry"] = "enters notes live from the computer keyboard",
        [RepeatLastTool.Id] = "repeats the last tool and has no work of its own; every tool is measured on its own row",
    };

    /// <summary>Runs every tool; returns the summary rows (run, undo, redo over all tools) and one detail row per tool.</summary>
    public static (List<BaselineRow> Summary, List<BaselineToolRow> Detail) Run(string songPath, string settingsFolder)
    {
        var detail = new List<BaselineToolRow>();
        foreach (var tool in EditorTools.Registry.All)
        {
            var row = OutsideEffects.TryGetValue(tool.Id, out string? reason) || tool.NoTrial
                ? new BaselineToolRow(tool.Id, tool.Label, null, null, null, null, BaselineRow.Skipped, reason ?? ViewToolReason)
                : RunInChildProcess(tool, songPath, settingsFolder);
            detail.Add(row);
            Console.WriteLine($"  {row.ToolId}: {row.Verdict}, run {row.RunMilliseconds:0.0} ms, undo {row.UndoMilliseconds:0.0} ms, redo {row.RedoMilliseconds:0.0} ms");
        }

        return (Summarise(detail), detail);
    }

    /// <summary>The child's side: measures one tool and prints its row as one line of JSON.</summary>
    public static int RunChild(string songPath, string toolId, string settingsFolder)
    {
        BaselineCommand.UseScratchSettings(settingsFolder);
        var tool = EditorTools.Registry.ForId(toolId);
        if (tool is null)
        {
            Console.Error.WriteLine($"There is no tool {toolId}.");
            return 1;
        }

        var store = new ToolSettingsStore(settingsFolder);
        WarmUp(tool, store);
        Console.WriteLine(JsonSerializer.Serialize(MeasureTool(tool, songPath, store), RowJson));
        return 0;
    }

    private static BaselineToolRow RunInChildProcess(EditorTool tool, string songPath, string settingsFolder)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string argument in new[] { ChildCommand, songPath, tool.Id, settingsFolder })
        {
            start.ArgumentList.Add(argument);
        }

        using var child = Process.Start(start)!;
        var output = child.StandardOutput.ReadToEndAsync();
        var errors = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(TimeLimit))
        {
            child.Kill(entireProcessTree: true);
            child.WaitForExit();
            return Row(tool, BaselineRow.Miss, $"{TimedOutNote} {TimeLimit.TotalSeconds:0} s (opening the song, run, undo and redo together)");
        }

        string lastLine = output.GetAwaiter().GetResult().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault() ?? "";
        if (child.ExitCode == 0 && JsonSerializer.Deserialize<BaselineToolRow>(lastLine, RowJson) is { } row)
        {
            return row;
        }

        string errorText = errors.GetAwaiter().GetResult().Trim();
        return Row(tool, BaselineRow.Failed, $"the measuring process ended with exit code {child.ExitCode}: {errorText[..Math.Min(errorText.Length, ErrorTextLength)]}");
    }

    private static void WarmUp(EditorTool tool, ToolSettingsStore store)
    {
        try
        {
            string alphaTex = "\\title \"Warm up\" . \\track \"Guitar\" " + string.Join(" | ", Enumerable.Repeat(WarmUpBar, WarmUpBars));
            var song = new EditorSong(ScoreReader.ImportAlphaTex(alphaTex), "", SongPlace.New, [], []);
            using var screen = new EditorScreen(song);
            screen.Selection.SelectSong(screen.Score);
            new ToolRunner(store, request => request.Values).Run(tool, screen);
            screen.Undo();
            screen.Redo();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // Only the warm-up failed; the measured run below reports what the tool does on the real song.
            Console.Error.WriteLine($"warm-up: {error.GetType().Name}: {error.Message}");
        }
    }

    private static BaselineToolRow MeasureTool(EditorTool tool, string songPath, ToolSettingsStore store)
    {
        try
        {
            var opened = EditorSongs.Open(songPath, Path.GetDirectoryName(songPath) ?? "", "");
            if (opened.Song is not { } song)
            {
                return Row(tool, BaselineRow.Failed, opened.Message);
            }

            using var screen = new EditorScreen(song);
            screen.Selection.SelectSong(screen.Score);
            var runner = new ToolRunner(store, request => request.Values);
            GC.Collect();
            return Measured(tool, screen, runner);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // One tool that throws must not end the baseline; the row says what it threw.
            return Row(tool, BaselineRow.Failed, $"{error.GetType().Name}: {error.Message}");
        }
    }

    private static BaselineToolRow Measured(EditorTool tool, EditorScreen screen, ToolRunner runner)
    {
        int stepsBefore = screen.History.UndoSteps;
        EditResult result = EditResult.Refused("");
        var run = Measure.Once(() => result = runner.Run(tool, screen));
        if (!result.Success)
        {
            return Row(tool, Refused, result.Message) with { RunMilliseconds = BaselineRow.Rounded(run.Milliseconds) };
        }

        if (screen.History.UndoSteps == stepsBefore)
        {
            return new BaselineToolRow(tool.Id, tool.Label, BaselineRow.Rounded(run.Milliseconds), null, null, BaselineRow.Rounded(run.AllocatedMegabytes),
                Verdict(run.Milliseconds, null, null), "no undo step: it changes the selection or a setting, not the song");
        }

        EditResult undone = EditResult.Refused("");
        var undo = Measure.Once(() => undone = screen.Undo());
        EditResult redone = EditResult.Refused("");
        var redo = Measure.Once(() => redone = screen.Redo());
        string note = undone.Success && redone.Success ? result.Message : $"undo: {undone.Message} redo: {redone.Message}";
        string verdict = undone.Success && redone.Success ? Verdict(run.Milliseconds, undo.Milliseconds, redo.Milliseconds) : BaselineRow.Failed;
        return new BaselineToolRow(tool.Id, tool.Label, BaselineRow.Rounded(run.Milliseconds), BaselineRow.Rounded(undo.Milliseconds), BaselineRow.Rounded(redo.Milliseconds),
            BaselineRow.Rounded(run.AllocatedMegabytes), verdict, note);
    }

    private static string Verdict(double run, double? undo, double? redo) =>
        run <= BudgetMilliseconds && (undo ?? 0) <= BudgetMilliseconds && (redo ?? 0) <= BudgetMilliseconds ? BaselineRow.Pass : BaselineRow.Miss;

    private static BaselineToolRow Row(EditorTool tool, string verdict, string note) => new(tool.Id, tool.Label, null, null, null, null, verdict, note);

    /// <summary>One row each for run, undo and redo over the tools that ran, judged on the slowest tool because the budget is 1000 ms for each; a tool that was stopped is a miss.</summary>
    private static List<BaselineRow> Summarise(List<BaselineToolRow> detail)
    {
        var ran = detail.Where(tool => tool.RunMilliseconds is not null && tool.Verdict is BaselineRow.Pass or BaselineRow.Miss).ToList();
        int timedOut = detail.Count(tool => tool.Note.StartsWith(TimedOutNote, StringComparison.Ordinal));
        string counts = $"{ran.Count} tools measured, {timedOut} stopped at the time limit (not in the times, each a miss), {detail.Count(tool => tool.Verdict == Refused)} refused, "
            + $"{detail.Count(tool => tool.Verdict == BaselineRow.Failed)} failed, {detail.Count(tool => tool.Verdict == BaselineRow.Skipped)} skipped (per tool below)";
        return
        [
            Summary("Score tools: run on the whole 1000-bar song", ran, tool => tool.RunMilliseconds, counts, stoppedCount: timedOut, hasAllocation: true),
            Summary("Score tools: undo", ran, tool => tool.UndoMilliseconds, counts),
            Summary("Score tools: redo", ran, tool => tool.RedoMilliseconds, counts),
        ];
    }

    private static BaselineRow Summary(string scenario, List<BaselineToolRow> ran, Func<BaselineToolRow, double?> pick, string counts, int stoppedCount = 0, bool hasAllocation = false)
    {
        var timed = ran.Where(tool => pick(tool) is not null).ToList();
        if (timed.Count == 0)
        {
            return BaselineRow.NotMeasured(scenario, BaselineRow.Failed, "no tool could be measured", BudgetMilliseconds);
        }

        var slowest = timed.MaxBy(tool => pick(tool))!;
        double? allocated = hasAllocation ? timed.Average(tool => tool.AllocatedMegabytes ?? 0) : null;
        string note = $"{counts}; slowest measured {slowest.ToolId} {pick(slowest):0.0} ms; judged on the slowest tool";
        var row = BaselineRow.FromSamples(scenario, timed.Select(tool => pick(tool)!.Value).ToList(), allocated, BudgetMilliseconds, note, judgeOnMax: true);
        // A tool that was stopped has no time, but its run was far over the budget: the run row is a miss. Undo and redo of it were never reached.
        return stoppedCount > 0 ? row with { Verdict = BaselineRow.Miss } : row;
    }
}
