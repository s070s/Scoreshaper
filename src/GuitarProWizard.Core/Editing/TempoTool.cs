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

        // A change inside the bar ends the new tempo there, so no later bar can follow it.
        bool hasChangeInside = TempoCommand.HasChangeInside(screen.Score.MasterBars[bar]);
        double? oldTempo = hasChangeInside ? null : RollPlayLine.TempoAtStartOf(screen.Score, bar);
        string message = hasChangeInside
            ? $"The tempo still changes inside bar {bar + 1}."
            : TempoRepeats.Reach(screen.Score, bar, oldTempo!.Value, tempo).Sentence;
        var result = screen.Apply(new TempoCommand(bar, tempo, repeatedTempo: oldTempo));
        return result.Success && message.Length > 0 ? result with { Message = message } : result;
    }

    /// <summary>A song can play a tempo that cannot be typed (7 or 600). Taken over unchanged it stays as it is; the command refuses any other such number.</summary>
    private static bool IsOddTempoLeftAlone(Score score, int bar, double typed)
    {
        bool isOutsideTheLimits = typed < TempoCommand.LowestTempo || typed > TempoCommand.HighestTempo;
        return isOutsideTheLimits && TextOf(typed) == TextOf(RollPlayLine.TempoAtStartOf(score, bar));
    }

    /// <summary>A tempo as the side panel writes it.</summary>
    internal static string TextOf(double tempo) => tempo.ToString(EditorSidePanel.TempoFormat, CultureInfo.InvariantCulture);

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
            return EditorSidePanel.TryReadTempo(values.Text(TempoKey), out double tempo) ? PreviewOfTempo(screen.Score, bar, tempo) : EditorSidePanel.NoTempo;
        }

        if (bar == 0)
        {
            return "The first bar needs a tempo: untick Same as the bar before and type one.";
        }

        return $"Bar {bar + 1}: the tempo of the bar before, {TextOf(RollPlayLine.TempoAt(screen.Score, bar - 1))} beats per minute.";
    }

    private static string PreviewOfTempo(Score score, int bar, double tempo)
    {
        var reach = TempoCommand.HasChangeInside(score.MasterBars[bar])
            ? TempoReach.Unsaid
            : TempoRepeats.Reach(score, bar, RollPlayLine.TempoAtStartOf(score, bar), tempo);
        string until = reach.Until.Length > 0 ? reach.Until : "until the next tempo change";
        string sentence = $"Bar {bar + 1}: {TextOf(tempo)} beats per minute {until}.";
        return reach.Followed.Length > 0 ? $"{sentence} {reach.Followed}" : sentence;
    }

    /// <summary>The cursor's bar, or the last bar when the cursor is at the end of the song.</summary>
    internal static int BarOf(EditorScreen screen) => screen.Cursor.BarInSong;
}

/// <summary>
/// How far a new tempo reaches: <paramref name="Until"/> names the later bar that sets the old tempo again ("" when none does) and
/// <paramref name="Followed"/> says which bars lose their repeated mark ("" when none does).
/// </summary>
internal sealed record TempoReach(string Until, string Followed)
{
    public static readonly TempoReach Unsaid = new("", "");

    /// <summary>Both in full sentences, for the message after the change.</summary>
    public string Sentence => string.Join(" ", new[] { Followed, Until.Length > 0 ? $"The new tempo lasts {Until}." : "" }.Where(part => part.Length > 0));
}

/// <summary>
/// Many songs write the same tempo again in every bar, so a new tempo would last one bar. The Tempo window and the Tempo ramp take these marks off, when
/// there are at least two, up to the first bar with another tempo, a word of its own at the mark, a repeat start, an ending, or a Segno or Coda.
/// </summary>
internal static class TempoRepeats
{
    private const int FewestToTakeOff = 2;

    private static readonly Direction[] Signs = [Direction.TargetSegno, Direction.TargetSegnoSegno, Direction.TargetCoda, Direction.TargetDoubleCoda];

    public static bool IsAtStart(Automation mark) => mark.RatioPosition <= 0;

    /// <summary>The later bars whose mark only writes the old tempo again and goes; none when the tempo stays or only one bar does so.</summary>
    public static List<int> Followed(Score score, int barIndex, double oldTempo, double newTempo)
    {
        var repeating = new List<int>();
        for (int index = barIndex + 1; index < score.MasterBars.Count && !Stops(score.MasterBars[index], oldTempo); index++)
        {
            if (score.MasterBars[index].TempoAutomations.Any(IsAtStart))
            {
                repeating.Add(index);
            }
        }

        return newTempo != oldTempo && repeating.Count >= FewestToTakeOff ? repeating : [];
    }

    public static TempoReach Reach(Score score, int barIndex, double oldTempo, double newTempo)
    {
        if (newTempo == oldTempo)
        {
            return TempoReach.Unsaid;
        }

        var followed = Followed(score, barIndex, oldTempo, newTempo);
        string old = TempoTool.TextOf(oldTempo);
        string until = SetsAgain(score, barIndex, oldTempo, followed) is { } bar ? $"until bar {bar + 1}, which sets {old} again" : "";
        string follow = followed.Count > 0 ? $"Bars {followed[0] + 1} to {followed[^1] + 1} only repeat {old}. They will follow bar {barIndex + 1}." : "";
        return new TempoReach(until, follow);
    }

    /// <summary>For a change of one bar only (the Details box, the tapped tempo): where the old tempo returns, or "". Ask before the change.</summary>
    public static string ComeBackSentence(Score score, int barIndex, double newTempo)
    {
        double oldTempo = RollPlayLine.TempoAtStartOf(score, barIndex);
        if (newTempo == oldTempo || TempoCommand.HasChangeInside(score.MasterBars[barIndex]))
        {
            return "";
        }

        return SetsAgain(score, barIndex, oldTempo, []) is { } bar ? $"The old tempo, {TempoTool.TextOf(oldTempo)}, comes back in bar {bar + 1}." : "";
    }

    /// <summary>The next later bar that keeps a tempo of its own, when that tempo is the old one.</summary>
    private static int? SetsAgain(Score score, int barIndex, double oldTempo, List<int> followed)
    {
        var next = score.MasterBars.Skip(barIndex + 1).FirstOrDefault(masterBar => masterBar.TempoAutomations.Count > 0 && !followed.Contains((int)masterBar.Index));
        return next is not null && next.TempoAutomations.MinBy(mark => mark.RatioPosition)!.Value == oldTempo ? (int)next.Index : null;
    }

    private static bool Stops(MasterBar masterBar, double oldTempo) =>
        masterBar.IsRepeatStart
        || masterBar.AlternateEndings != 0
        || Signs.Any(sign => masterBar.Directions?.Has(sign) == true)
        || masterBar.TempoAutomations.Any(mark => mark.Value != oldTempo || mark.IsLinear || (IsAtStart(mark) && !string.IsNullOrEmpty(mark.Text)));
}
