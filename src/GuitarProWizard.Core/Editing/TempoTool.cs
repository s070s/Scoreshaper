using System.Globalization;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Tempo window (Bar menu, right-click menu and Ctrl+M): the tempo of the cursor's bar, or "Same as the bar before" to take it off.</summary>
public static class TempoTool
{
    /// <summary>The group of the three tempo tools (Tempo, Tempo ramp, Tempo changes) in the Tools menus.</summary>
    public const string Group = SongInformationTool.Group;

    internal const string TempoKey = "tempo";
    internal const string SameKey = "same";

    private const int DefaultTempo = 120;

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(TempoKey, "Tempo", DefaultTempo, (int)TempoCommand.LowestTempo, (int)TempoCommand.HighestTempo)
            .Explained("Beats per minute (quarter notes), 20 to 400, from the start of the bar until the next tempo change.") with { ShownWhen = values => !values.Flag(SameKey) },
        ToolField.Toggle(SameKey, "Same as the bar before", false)
            .Explained("Takes the tempo off this bar, so it plays the tempo of the bar before. The first bar always has a tempo."),
    ];

    /// <summary>The window opens with the tempo the bar plays at now, never with what was typed last.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [TempoKey, SameKey];

    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen) =>
        [(TempoKey, Math.Clamp((int)Math.Round(RollPlayLine.TempoAt(screen.Score, BarOf(screen))), (int)TempoCommand.LowestTempo, (int)TempoCommand.HighestTempo).ToString(CultureInfo.InvariantCulture))];

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        int bar = BarOf(screen);
        return screen.Apply(values.Flag(SameKey) ? TempoCommand.Remove(bar) : new TempoCommand(bar, values.Int(TempoKey)));
    }

    public static string Preview(EditorScreen screen, ToolValues values)
    {
        int bar = BarOf(screen);
        if (!values.Flag(SameKey))
        {
            return $"Bar {bar + 1}: {values.Int(TempoKey)} beats per minute until the next tempo change.";
        }

        if (bar == 0)
        {
            return "The first bar needs a tempo: untick Same as the bar before and type one.";
        }

        return $"Bar {bar + 1}: the tempo of the bar before, {Math.Round(RollPlayLine.TempoAt(screen.Score, bar - 1))} beats per minute.";
    }

    /// <summary>The cursor's bar, or the last bar when the cursor is at the end of the song.</summary>
    internal static int BarOf(EditorScreen screen) => Math.Min(screen.Cursor.Bar, screen.Score.MasterBars.Count - 1);
}
