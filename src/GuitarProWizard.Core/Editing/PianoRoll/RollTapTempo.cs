namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// Tap tempo (FR-M23): each tap is a time in milliseconds; the tempo is worked out from the gaps between the last few taps. A pause longer than
/// <see cref="ForgetAfterMilliseconds"/> starts a new count. The clock is given by the caller, so the rule is the same in a test and in the app.
/// </summary>
public sealed class RollTapTempo
{
    public const double ForgetAfterMilliseconds = 3000;

    /// <summary>The shortest wait before the tapped tempo is set.</summary>
    public const double LeastSettleMilliseconds = 1200;

    private const double BeatsOfSilenceToSettle = 1.5;

    private const int MostTaps = 8;
    private const double MillisecondsPerMinute = 60000;
    private const int Decimals = 1;
    private const int QuarterTicks = 960;

    private readonly List<double> taps = [];

    private int firstBeatTicks = QuarterTicks;

    public int TapCount => taps.Count;

    /// <summary>The bar of the first tap of this count, where the tapped tempo goes: a playing song moves the cursor on while you tap.</summary>
    public int FirstBar { get; private set; }

    /// <summary>
    /// A tap at the time, with the bar the cursor is in and the length of one beat of that bar; returns the tempo in quarter notes per minute, or null for the
    /// first tap of a count (one tap has no gap). The bar and the beat of the first tap count. The tempo stays inside what a bar may have.
    /// </summary>
    public double? Tap(double nowMilliseconds, int bar = 0, int beatTicks = QuarterTicks)
    {
        bool isNewCount = taps.Count > 0 && (nowMilliseconds - taps[^1] > ForgetAfterMilliseconds || nowMilliseconds <= taps[^1]);
        if (isNewCount)
        {
            taps.Clear();
        }

        if (taps.Count == 0)
        {
            FirstBar = bar;
            firstBeatTicks = beatTicks;
        }

        taps.Add(nowMilliseconds);
        if (taps.Count > MostTaps)
        {
            taps.RemoveAt(0);
        }

        if (taps.Count < 2)
        {
            return null;
        }

        double averageGap = (taps[^1] - taps[0]) / (taps.Count - 1);
        double tempo = Math.Round(MillisecondsPerMinute / averageGap * firstBeatTicks / QuarterTicks, Decimals);
        return Math.Clamp(tempo, TempoCommand.LowestTempo, TempoCommand.HighestTempo);
    }

    /// <summary>The words shown while the taps go on; a tapped beat that is not a quarter is named, so nobody has to guess what a tap stood for.</summary>
    public string NoticeOf(double tempo)
    {
        if (firstBeatTicks == QuarterTicks)
        {
            return $"Tap tempo: {tempo} BPM. Stop tapping to set it.";
        }

        double beats = Math.Round(tempo * QuarterTicks / firstBeatTicks, Decimals);
        return $"Tap tempo: {beats} {BeatName(firstBeatTicks)} a minute ({tempo} BPM). Stop tapping to set it.";
    }

    private static string BeatName(int ticks) => ticks switch
    {
        3840 => "whole notes",
        2880 => "dotted half notes",
        1920 => "half notes",
        1440 => "dotted quarters",
        720 => "dotted eighth notes",
        480 => "eighth notes",
        240 => "sixteenth notes",
        _ => "beats",
    };

    /// <summary>
    /// How long to wait after the last tap before the tapping counts as over: a gap clearly longer than the beat just tapped (1.5 beats), at least
    /// <see cref="LeastSettleMilliseconds"/> and at most <see cref="ForgetAfterMilliseconds"/>, so a slow tempo is not set between two taps.
    /// </summary>
    public double SettleAfterMilliseconds => taps.Count < 2
        ? LeastSettleMilliseconds
        : Math.Clamp((taps[^1] - taps[0]) / (taps.Count - 1) * BeatsOfSilenceToSettle, LeastSettleMilliseconds, ForgetAfterMilliseconds);

    public void Reset() => taps.Clear();
}
