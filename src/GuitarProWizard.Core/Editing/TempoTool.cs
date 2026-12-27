using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>The settings and the run of the Tempo window (Bar menu, right-click menu and Ctrl+M): the tempo of the cursor's bar, or "Same as the bar before" to take it off.</summary>
public static class TempoTool
{
    /// <summary>The group of the three tempo tools (Tempo, Tempo ramp, Tempo changes) in the Tools menus.</summary>
    public const string Group = SongInformationTool.Group;

    internal const string TempoKey = "tempo";
    internal const string SameKey = "same";

    private const string DefaultTempo = "120";

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Text(TempoKey, "Tempo", DefaultTempo, text => EditorSidePanel.TryReadTempo(text, out _) ? "" : EditorSidePanel.NoTempo)
            .Explained("Beats per minute (quarter notes), 20 to 400, from the start of the bar until the next tempo change.") with { ShownWhen = values => !values.Flag(SameKey) },
        ToolField.Toggle(SameKey, "Same as the bar before", false)
            .Explained("Takes the tempo off this bar, so it plays the tempo of the bar before. The first bar always has a tempo."),
    ];

    /// <summary>The window opens with the tempo the bar plays at now, never with what was typed last.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [TempoKey, SameKey];

    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen) => [(TempoKey, TextOf(TempoAtCursorBar(screen)))];

    /// <summary>The tempo the cursor's bar starts with, as it is heard: what the tempo windows open with.</summary>
    internal static double TempoAtCursorBar(EditorScreen screen) => RollPlayLine.TempoAtStartOf(screen.Score, BarOf(screen));

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        int bar = BarOf(screen);
        if (values.Flag(SameKey))
        {
            return screen.Apply(TempoCommand.Remove(bar));
        }

        if (!EditorSidePanel.TryReadTempo(values.Text(TempoKey), out double tempo))
        {
            return EditResult.Refused(EditorSidePanel.NoTempo);
        }

        bool isLeftAsShown = IsShownInGradualChange(screen.Score, bar, tempo) || IsOddTempoLeftAlone(screen.Score, bar, tempo);
        if (isLeftAsShown)
        {
            return EditResult.Done([]);
        }

        if (TempoAlready.IsThere(screen.Score, bar, tempo))
        {
            return TempoAlready.Refusal(bar);
        }

        var result = screen.Apply(new TempoCommand(bar, tempo));
        bool stillChanges = result.Success && TempoCommand.HasChangeInside(screen.Score.MasterBars[bar]);
        return stillChanges ? result with { Message = $"The tempo still changes inside bar {bar + 1}." } : result;
    }

    /// <summary>A song can play a tempo that cannot be typed (7 or 600). Taken over unchanged it stays as it is; the command refuses any other such number.</summary>
    private static bool IsOddTempoLeftAlone(Score score, int bar, double typed)
    {
        bool isOutsideTheLimits = typed < TempoCommand.LowestTempo || typed > TempoCommand.HighestTempo;
        return isOutsideTheLimits && TextOf(typed) == TextOf(RollPlayLine.TempoAtStartOf(score, bar));
    }

    /// <summary>A tempo as the side panel writes it.</summary>
    private static string TextOf(double tempo) => tempo.ToString(EditorSidePanel.TempoFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Inside a gradual change the number shown for the bar is worked out, not written. Taking it over unchanged writes no mark, which would cut the
    /// gradual change in two.
    /// </summary>
    internal static bool IsShownInGradualChange(Score score, int bar, double typed)
    {
        var tempos = new TempoCurve(score);
        double start = tempos.BarStart(bar);
        return tempos.IsGradualAt(start) && TextOf(tempos.At(start)) == TextOf(typed);
    }

    public static string Preview(EditorScreen screen, ToolValues values)
    {
        int bar = BarOf(screen);
        if (!values.Flag(SameKey))
        {
            return EditorSidePanel.TryReadTempo(values.Text(TempoKey), out double tempo)
                ? $"Bar {bar + 1}: {TextOf(tempo)} beats per minute until the next tempo change."
                : EditorSidePanel.NoTempo;
        }

        if (bar == 0)
        {
            return "The first bar needs a tempo: untick Same as the bar before and type one.";
        }

        return $"Bar {bar + 1}: the tempo of the bar before, {TextOf(RollPlayLine.TempoAt(screen.Score, bar - 1))} beats per minute.";
    }

    /// <summary>The cursor's bar, or the last bar when the cursor is at the end of the song.</summary>
    internal static int BarOf(EditorScreen screen) => screen.Cursor.BarInSong;
}
