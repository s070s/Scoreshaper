using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// A gradual tempo change: one tempo for each bar from the first bar on, from the start tempo to the end tempo (the last bar gets the end tempo exactly, and nothing
/// says "a tempo" after it, so the music goes on at the end tempo). The words "rit." (slowing down) or "accel." (speeding up) are written above the first bar, as the
/// text of that bar's first beat in the active track, unless the beat has a text of the musician's own. Every tempo is set by <see cref="TempoCommand"/>, and tempo marks
/// inside the bars of the ramp are taken out; later bars that only write the tempo of before the ramp again lose those marks (<see cref="TempoRepeats"/>); one undo step.
/// </summary>
public sealed class TempoRampCommand(int trackIndex, int firstBar, int barCount, int startTempo, int endTempo, bool slowsDown) : IEditCommand
{
    public const int FewestBars = 2;
    public const int MostBars = 64;
    public const string SlowDownText = "rit.";
    public const string SpeedUpText = "accel.";

    private readonly List<TempoCommand> steps = [];
    private Beat? textBeat;
    private string? oldText;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => slowsDown ? "Tempo ramp: rit." : "Tempo ramp: accel.";

    /// <summary>The tempo of each bar of the ramp: the start tempo, steps of equal size, the end tempo, each rounded to a whole number.</summary>
    public static IReadOnlyList<int> TemposOf(int barCount, int startTempo, int endTempo) =>
        [.. Enumerable.Range(0, barCount).Select(index => (int)Math.Round(startTempo + (endTempo - startTempo) * (double)index / (barCount - 1)))];

    /// <summary>"" when the ramp can be made, else the plain sentence that says why not.</summary>
    public static string Check(Score score, int firstBar, int barCount, int startTempo, int endTempo, bool slowsDown)
    {
        int lowest = (int)TempoCommand.LowestTempo;
        int highest = (int)TempoCommand.HighestTempo;
        if (startTempo < lowest || startTempo > highest || endTempo < lowest || endTempo > highest)
        {
            return $"A tempo goes from {lowest} to {highest} beats per minute.";
        }

        if (barCount < FewestBars || barCount > MostBars)
        {
            return $"A ramp is {FewestBars} to {MostBars} bars long.";
        }

        if (firstBar < 0 || firstBar + barCount > score.MasterBars.Count)
        {
            return $"The ramp does not fit: it needs bars {firstBar + 1} to {firstBar + barCount}, and the song ends at bar {score.MasterBars.Count}.";
        }

        if (startTempo == endTempo)
        {
            return "The start and the end tempo are the same: there is nothing to ramp.";
        }

        if (slowsDown && endTempo > startTempo)
        {
            return "Slow down needs an end tempo below the start tempo.";
        }

        return !slowsDown && endTempo < startTempo ? "Speed up needs an end tempo above the start tempo." : "";
    }

    public EditResult Apply(Score score)
    {
        string problem = TrackLayout.CheckTrack(score, trackIndex);
        problem = problem.Length > 0 ? problem : Check(score, firstBar, barCount, startTempo, endTempo, slowsDown);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        steps.Clear();
        var tempos = TemposOf(barCount, startTempo, endTempo);
        int insideMarks = 0;
        int lastBar = firstBar + barCount - 1;
        double tempoBefore = RollPlayLine.TempoAtStartOf(score, firstBar);
        string repeats = TempoRepeats.Reach(score, lastBar, tempoBefore, endTempo).Sentence;
        for (int index = 0; index < barCount; index++)
        {
            double? repeatedTempo = firstBar + index == lastBar ? tempoBefore : null;
            var step = new TempoCommand(firstBar + index, tempos[index], keepsWord: index == 0, repeatedTempo: repeatedTempo);
            var result = step.Apply(score);
            if (!result.Success)
            {
                steps.AsEnumerable().Reverse().ToList().ForEach(done => done.Undo(score));
                steps.Clear();
                return result;
            }

            steps.Add(step);
            // The step's undo puts back every mark the bar had, so the marks taken out here come back with it.
            insideMarks += TakeOutInsideMarks(score.MasterBars[firstBar + index]);
        }

        bool isWritten = WriteText(score);
        var done = EditResult.Done([.. Enumerable.Range(firstBar, barCount)]);
        string left = isWritten ? "" : $"Your text above bar {firstBar + 1} stays, so {WordOf(slowsDown)} is not written.";
        string message = string.Join(" ", new[] { insideMarks == 0 ? "" : TakenOutSentence(insideMarks), repeats, left }.Where(part => part.Length > 0));
        return message.Length == 0 ? done : done with { Message = message };
    }

    public void Undo(Score score)
    {
        steps.AsEnumerable().Reverse().ToList().ForEach(step => step.Undo(score));
        if (textBeat is not null)
        {
            textBeat.Text = oldText;
        }
    }

    /// <summary>A tempo inside a bar would jump back out of the ramp.</summary>
    private static int TakeOutInsideMarks(MasterBar masterBar)
    {
        var inside = masterBar.TempoAutomations.Where(mark => mark.RatioPosition > 0).ToList();
        inside.ForEach(mark => masterBar.TempoAutomations.Remove(mark));
        return inside.Count;
    }

    private static string TakenOutSentence(int count) => count == 1
        ? "1 tempo change inside these bars was taken out."
        : $"{count} tempo changes inside these bars were taken out.";

    internal static string WordOf(bool slowsDown) => slowsDown ? SlowDownText : SpeedUpText;

    /// <summary>True when the word can go above the bar: a text the musician wrote on that beat is theirs and stays.</summary>
    internal static bool IsWordPlaceFree(Score score, int trackIndex, int firstBar)
    {
        string? text = SoundPlace.HeardBeat(score.Tracks[trackIndex].Staves[0].Bars[firstBar])?.Text;
        return string.IsNullOrEmpty(text) || text == SlowDownText || text == SpeedUpText;
    }

    /// <summary>Writes the word above the first bar; false when the musician's own text stands there.</summary>
    private bool WriteText(Score score)
    {
        textBeat = SoundPlace.HeardBeat(score.Tracks[trackIndex].Staves[0].Bars[firstBar]);
        oldText = textBeat?.Text;
        if (!IsWordPlaceFree(score, trackIndex, firstBar))
        {
            return false;
        }

        if (textBeat is not null)
        {
            textBeat.Text = WordOf(slowsDown);
        }

        return true;
    }
}

/// <summary>The settings and the run of the Tempo ramp window (Tools menu): start and end tempo, how many bars from the cursor's bar, and slowing down or speeding up.</summary>
public static class TempoRampTool
{
    internal const string StartKey = "start";
    internal const string EndKey = "end";
    internal const string BarsKey = "bars";
    internal const string DirectionKey = "direction";
    internal const string SlowDown = "Slow down (rit.)";
    internal const string SpeedUp = "Speed up (accel.)";

    private const int DefaultStart = 120;
    private const int DefaultEnd = 80;
    private const int DefaultBars = 4;

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(StartKey, "Start tempo", DefaultStart, (int)TempoCommand.LowestTempo, (int)TempoCommand.HighestTempo)
            .Explained("The tempo of the first bar of the ramp, in beats per minute."),
        ToolField.Number(EndKey, "End tempo", DefaultEnd, (int)TempoCommand.LowestTempo, (int)TempoCommand.HighestTempo)
            .Explained("The tempo of the last bar of the ramp. The music goes on at this tempo after it, until the next tempo change."),
        ToolField.Number(BarsKey, "Bars", DefaultBars, TempoRampCommand.FewestBars, TempoRampCommand.MostBars)
            .Explained("How many bars the ramp takes, counted from the cursor's bar. Each bar gets one tempo."),
        ToolField.Choice(DirectionKey, "Direction", SlowDown, [SlowDown, SpeedUp]).WithKeys(["slow-down", "speed-up"])
            .Explained("Slow down writes rit. above the first bar, Speed up writes accel. The end tempo must be below or above the start tempo to match."),
    ];

    /// <summary>The tempos and the direction come from the song each time, so only the number of bars is remembered.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [StartKey, EndKey, DirectionKey];

    /// <summary>The window opens with the tempo of the cursor's bar, slowing down to two thirds of it.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        double tempo = TempoTool.TempoAtCursorBar(screen);
        return [(StartKey, WholeTempo(tempo)), (EndKey, WholeTempo(tempo * 2 / 3)), (DirectionKey, SlowDown)];
    }

    private static string WholeTempo(double tempo)
    {
        int rounded = (int)Math.Round(tempo, MidpointRounding.AwayFromZero);
        return Math.Clamp(rounded, (int)TempoCommand.LowestTempo, (int)TempoCommand.HighestTempo).ToString(CultureInfo.InvariantCulture);
    }

    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(CommandFor(screen, values));

    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var settings = SettingsOf(screen, values);
        string problem = TempoRampCommand.Check(screen.Score, settings.FirstBar, settings.Bars, settings.Start, settings.End, settings.SlowsDown);
        if (problem.Length > 0)
        {
            return problem;
        }

        string word = TempoRampCommand.WordOf(settings.SlowsDown);
        string wordEnd = TempoRampCommand.IsWordPlaceFree(screen.Score, screen.ActiveTrack, settings.FirstBar)
            ? $"{word} is written above bar {settings.FirstBar + 1}."
            : $"your text above bar {settings.FirstBar + 1} stays, so {word} is not written.";
        string ramp = string.Create(CultureInfo.InvariantCulture,
            $"Bars {settings.FirstBar + 1} to {settings.FirstBar + settings.Bars} go from {settings.Start} to {settings.End} beats per minute, one tempo for each bar; {wordEnd}");
        double tempoBefore = RollPlayLine.TempoAtStartOf(screen.Score, settings.FirstBar);
        string repeats = TempoRepeats.Reach(screen.Score, settings.FirstBar + settings.Bars - 1, tempoBefore, settings.End).Sentence;
        return repeats.Length == 0 ? ramp : $"{ramp} {repeats}";
    }

    private static TempoRampCommand CommandFor(EditorScreen screen, ToolValues values)
    {
        var settings = SettingsOf(screen, values);
        return new TempoRampCommand(screen.ActiveTrack, settings.FirstBar, settings.Bars, settings.Start, settings.End, settings.SlowsDown);
    }

    private static (int FirstBar, int Bars, int Start, int End, bool SlowsDown) SettingsOf(EditorScreen screen, ToolValues values) =>
        (TempoTool.BarOf(screen), values.Int(BarsKey), values.Int(StartKey), values.Int(EndKey), values.Text(DirectionKey) == SlowDown);
}
