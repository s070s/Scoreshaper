// The peak picking follows beat_this (CPJKU/beat_this, MIT licence, commit b95c8ab0): model/postprocessor.py, Postprocessor "minimal"
// (postp_minimal, _postp_minimal_item and deduplicate_peaks): the largest logit within 3 frames either side (7 frames, 70 ms) that is
// above 0 (probability over 0.5), neighbouring peaks averaged, each downbeat moved to the nearest beat.
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// The tempo and bars found: the beats with the tempo and its half and double, the bar length (4/4, 3/4 or 6/8), whether the add-on is unsure of
/// the tempo, whether the bars were not all alike, and where the first bar starts (the first downbeat; null when no downbeat was found).
/// </summary>
public sealed record TempoFinding(BeatResult Tempos, int TimeSignatureBeats, int TimeSignatureUnit, bool Unsure, bool TimeSignatureMixed, double? FirstBarStartSeconds, int CommonBarBeats = 4, double? BarsShiftSeconds = null);

/// <summary>
/// beat_this is the main tempo finder: its beats give the tempo (60 / the median gap, as the research did) and its downbeats the bar length.
/// The librosa-style <see cref="BeatTracker"/> is the second opinion (a difference of more than 4 % makes the tempo unsure) and the fallback
/// (also unsure) when beat_this finds no beat; with no beat at all the tempo is 120 and unknown. A tempo outside 40 to 300 is written as its half or double
/// that lies inside (the screen still offers Half and Double).
/// </summary>
public static class BeatThisTempo
{
    public const double LowestBpm = 40;
    public const double HighestBpm = 300;
    public const double UnknownBpm = 120;

    /// <summary>The finders disagree when their tempos differ by more than this share of beat_this's tempo.</summary>
    public const double DisagreementShare = 0.04;

    /// <summary>A bar length other than 4 beats is used only when at least this share of the bars have it.</summary>
    public const double SteadyBarShare = 0.75;

    // So many bars in a row off the bar lines are no stray strong beat: the lines that will be written have moved.
    private const int ShiftedBarsInARow = 4;

    private const int PeakRadius = 3; // frames: 70 ms either side at 50 frames a second
    private const int MostRangeSteps = 8; // halvings or doublings, far more than any tempo needs
    private const int ThreeBeatBar = 3;
    private const int FourBeatBar = 4;
    private const int SixBeatBar = 6;
    private const int QuarterUnit = 4;
    private const int EighthUnit = 8;

    /// <summary>The beat and downbeat times in seconds from the model's logits.</summary>
    public static (double[] Beats, double[] Downbeats) PickPeaks(BeatThisFrames frames)
    {
        ArgumentNullException.ThrowIfNull(frames);

        double[] beats = [.. Deduplicate(PeakFrames(frames.Beat)).Select(BeatThisInput.FrameToSeconds)];
        double[] downbeats = [.. Deduplicate(PeakFrames(frames.Downbeat)).Select(BeatThisInput.FrameToSeconds)];
        if (beats.Length > 0)
        {
            // A downbeat is a beat: move each to the nearest one (the first when two are as near), and keep each place once.
            downbeats = [.. downbeats.Select(downbeat => beats.MinBy(beat => Math.Abs(beat - downbeat))).Distinct().Order()];
        }

        return (beats, downbeats);
    }

    /// <summary>The tempo and bars for what beat_this found, checked against the stage 1 tracker's result for the same sound.</summary>
    public static TempoFinding Find(BeatThisFrames frames, BeatResult stageOne)
    {
        (double[] beats, double[] downbeats) = PickPeaks(frames);
        return Find(beats, downbeats, stageOne);
    }

    /// <summary>The same from beat and downbeat times in seconds.</summary>
    public static TempoFinding Find(double[] beats, double[] downbeats, BeatResult stageOne)
    {
        ArgumentNullException.ThrowIfNull(beats);
        ArgumentNullException.ThrowIfNull(downbeats);
        ArgumentNullException.ThrowIfNull(stageOne);

        bool beatThisFound = beats.Length >= 2;
        BeatResult first = beatThisFound ? BeatTracker.Describe(beats, 0) : stageOne;
        // The older tracker can guess a tempo with no beat behind it; such a tempo is unknown.
        bool noBeat = !beatThisFound && stageOne.Found.BeatSeconds.Count < 2;
        if (noBeat || !(first.Found.BeatsPerMinute > 0))
        {
            return Unknown();
        }

        bool disagree = beatThisFound && stageOne.Found.BeatSeconds.Count >= 2 && stageOne.Found.BeatsPerMinute > 0
            && Math.Abs(first.Found.BeatsPerMinute - stageOne.Found.BeatsPerMinute) > DisagreementShare * first.Found.BeatsPerMinute;
        BeatResult inRange = InRange(first);
        bool moved = !ReferenceEquals(inRange, first);
        if (!beatThisFound || moved)
        {
            // Bars are counted in beat_this's beats: with another beat list (or one thinned to fit the range) they say nothing.
            return new TempoFinding(inRange, FourBeatBar, QuarterUnit, Unsure: disagree || moved || !beatThisFound, TimeSignatureMixed: false, FirstBarStartSeconds: null);
        }

        (int beatsInBar, int unit, bool mixed, double? firstBar, int commonBarBeats, double? barsShift) = FindTimeSignature(beats, downbeats);
        return new TempoFinding(inRange, beatsInBar, unit, disagree, mixed, firstBar, commonBarBeats, barsShift);
    }

    private static TempoFinding Unknown() =>
        new(new BeatResult(new TempoChoice(UnknownBpm, []), new TempoChoice(UnknownBpm / 2, []), new TempoChoice(UnknownBpm * 2, [])),
            FourBeatBar, QuarterUnit, Unsure: true, TimeSignatureMixed: false, FirstBarStartSeconds: null);

    // The tempo inside 40 to 300: halved (every other beat) while too fast, doubled (a beat between each two) while too slow.
    private static BeatResult InRange(BeatResult result)
    {
        BeatResult current = result;
        for (int step = 0; step < MostRangeSteps; step++)
        {
            double tempo = current.Found.BeatsPerMinute;
            if (tempo > HighestBpm)
            {
                current = BeatTracker.Describe([.. current.Half.BeatSeconds], current.Half.BeatsPerMinute);
            }
            else if (tempo < LowestBpm)
            {
                current = BeatTracker.Describe([.. current.Double.BeatSeconds], current.Double.BeatsPerMinute);
            }
            else
            {
                break;
            }
        }

        return current;
    }

    // The bar length is the number of beats from one downbeat to the next. 3 or 6 beats a bar (3/4, 6/8) are used when at least 75 % of the bars
    // have them, else 4/4; one strong beat too many spoils two bars, so then the places of the strong beats are looked at too.
    // Mixed: another of the three bar lengths also shows up (the app says so).
    private static (int BeatsInBar, int Unit, bool Mixed, double? FirstBar, int CommonBarBeats, double? BarsShift) FindTimeSignature(double[] beats, double[] downbeats)
    {
        double? firstBar = downbeats.Length > 0 ? downbeats[0] : null;
        // A missed beat would shorten a bar and move every later place, so holes are filled first.
        double[] filled = BeatHoles.Fill(beats);
        int[] downbeatIndexes = [.. downbeats.Select(downbeat => Array.IndexOf(filled, filled.MinBy(beat => Math.Abs(beat - downbeat))))];
        int[] barLengths = [.. downbeatIndexes.Zip(downbeatIndexes.Skip(1), (start, next) => next - start)];
        if (barLengths.Length == 0)
        {
            return (FourBeatBar, QuarterUnit, false, firstBar, FourBeatBar, null);
        }

        int CountOf(int length) => barLengths.Count(barLength => barLength == length);
        double Share(int length) => (double)CountOf(length) / barLengths.Length;
        int chosen = Share(ThreeBeatBar) >= SteadyBarShare ? ThreeBeatBar
            : Share(SixBeatBar) >= SteadyBarShare ? SixBeatBar
            : FourBeatBar;
        var (place, share) = SharedPlace(downbeatIndexes, ThreeBeatBar);
        if (chosen == FourBeatBar && share >= SteadyBarShare && share > SharedPlace(downbeatIndexes, FourBeatBar).Share)
        {
            chosen = CountOf(SixBeatBar) * 2 > barLengths.Length ? SixBeatBar : ThreeBeatBar;
            place = SharedPlace(downbeatIndexes, chosen).Place;
            firstBar = filled[downbeatIndexes.First(index => index % chosen == place)];
        }

        bool mixed = new[] { ThreeBeatBar, FourBeatBar, SixBeatBar }.Any(length => length != chosen && CountOf(length) > 0);
        int commonBarBeats = barLengths.GroupBy(barLength => barLength).MaxBy(group => group.Count())!.Key;
        int firstLine = Array.IndexOf(filled, filled.MinBy(beat => Math.Abs(beat - firstBar!.Value)));
        double? barsShift = ShiftedBarsStart(filled, downbeatIndexes, chosen, firstLine);
        return (chosen, chosen == SixBeatBar ? EighthUnit : QuarterUnit, mixed, firstBar, commonBarBeats, barsShift);
    }

    // The first of the strong beats that begin several whole bars in a row away from the bar lines counted from firstLine.
    private static double? ShiftedBarsStart(double[] beats, int[] downbeatIndexes, int beatsInBar, int firstLine)
    {
        int barsInARow = 0;
        for (int bar = 0; bar + 1 < downbeatIndexes.Length; bar++)
        {
            bool isWholeBar = downbeatIndexes[bar + 1] - downbeatIndexes[bar] == beatsInBar;
            bool isOffTheLines = (downbeatIndexes[bar] - firstLine) % beatsInBar != 0;
            barsInARow = isWholeBar && isOffTheLines ? barsInARow + 1 : 0;
            if (barsInARow == ShiftedBarsInARow)
            {
                return beats[downbeatIndexes[bar - ShiftedBarsInARow + 1]];
            }
        }

        return null;
    }

    // The place in a bar of this length that most strong beats have, and the share of the strong beats on it.
    private static (int Place, double Share) SharedPlace(int[] downbeatIndexes, int beatsInBar)
    {
        var largest = downbeatIndexes.GroupBy(index => index % beatsInBar).MaxBy(group => group.Count())!;
        return (largest.Key, (double)largest.Count() / downbeatIndexes.Length);
    }

    // The frames whose logit is above 0 and is the largest within 3 frames either side (torch's max_pool1d(7, 1, 3) pads with minus infinity).
    private static List<int> PeakFrames(float[] logits)
    {
        var peaks = new List<int>();
        for (int frame = 0; frame < logits.Length; frame++)
        {
            if (logits[frame] <= 0)
            {
                continue;
            }

            int from = Math.Max(0, frame - PeakRadius);
            int to = Math.Min(logits.Length - 1, frame + PeakRadius);
            bool isLargest = true;
            for (int other = from; other <= to && isLargest; other++)
            {
                isLargest = logits[other] <= logits[frame];
            }

            if (isLargest)
            {
                peaks.Add(frame);
            }
        }

        return peaks;
    }

    // deduplicate_peaks(width=1): a run of peaks each at most 1 frame from the running mean of the run becomes that mean.
    private static List<double> Deduplicate(List<int> peaks)
    {
        var result = new List<double>();
        if (peaks.Count == 0)
        {
            return result;
        }

        double mean = peaks[0];
        int count = 1;
        foreach (int peak in peaks.Skip(1))
        {
            if (peak - mean <= 1)
            {
                count++;
                mean += (peak - mean) / count;
            }
            else
            {
                result.Add(mean);
                mean = peak;
                count = 1;
            }
        }

        result.Add(mean);
        return result;
    }
}
