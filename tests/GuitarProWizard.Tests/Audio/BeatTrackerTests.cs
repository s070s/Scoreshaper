using GuitarProWizard.AudioAddon;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU-BEATS: the librosa-style beat tracker, on click tracks made in code.</summary>
public sealed class BeatTrackerTests
{
    private const int SampleRate = AudioFile.SampleRate;
    private const double TrackSeconds = 20;
    private const double FirstClickSeconds = 0.5;
    private const double ClickSeconds = 0.02;
    private const double ClickHertz = 2000;
    private const double TempoTolerance = 0.04;
    private const double BeatToleranceSeconds = 0.1; // the onset strength peaks a frame or two after a click
    private const double MinimumBeatShare = 0.8;

    // A short decaying tone at every beat, silence between.
    private static float[] ClickTrack(double bpm)
    {
        float[] samples = new float[(int)(TrackSeconds * SampleRate)];
        foreach (double start in ClickTimes(bpm))
        {
            int first = (int)(start * SampleRate);
            for (int index = 0; index < (int)(ClickSeconds * SampleRate); index++)
            {
                double seconds = (double)index / SampleRate;
                samples[first + index] = (float)(0.8 * Math.Exp(-seconds / (ClickSeconds / 4)) * Math.Sin(2 * Math.PI * ClickHertz * seconds));
            }
        }

        return samples;
    }

    private static double[] ClickTimes(double bpm) =>
        [.. Enumerable.Range(0, (int)Math.Ceiling((TrackSeconds - ClickSeconds - FirstClickSeconds) * bpm / 60)).Select(beat => FirstClickSeconds + (beat * 60 / bpm))];

    [Theory]
    [InlineData(60)]
    [InlineData(100)]
    [InlineData(140)]
    public void Track_ClickTrack_GivesItsTempo(double bpm)
    {
        BeatResult result = BeatTracker.Track(ClickTrack(bpm), SampleRate);

        Assert.InRange(result.Found.BeatsPerMinute, bpm * (1 - TempoTolerance), bpm * (1 + TempoTolerance));
    }

    [Theory]
    [InlineData(60)]
    [InlineData(100)]
    [InlineData(140)]
    public void Track_ClickTrack_PutsBeatsOnTheClicks(double bpm)
    {
        double[] clicks = ClickTimes(bpm);

        BeatResult result = BeatTracker.Track(ClickTrack(bpm), SampleRate);

        Assert.All(result.Found.BeatSeconds, beat => Assert.InRange(clicks.Min(click => Math.Abs(click - beat)), 0, BeatToleranceSeconds));
        Assert.True(result.Found.BeatSeconds.Count >= MinimumBeatShare * clicks.Length);
    }

    [Fact]
    public void Describe_OffersExactlyHalfAndDoubleTempo()
    {
        double[] beats = [1, 2, 3, 4, 5];

        BeatResult result = BeatTracker.Describe(beats, 0);

        Assert.Equal(60, result.Found.BeatsPerMinute);
        Assert.Equal(30, result.Half.BeatsPerMinute);
        Assert.Equal(120, result.Double.BeatsPerMinute);
        Assert.Equal([1, 3, 5], result.Half.BeatSeconds);
        Assert.Equal([1, 1.5, 2, 2.5, 3, 3.5, 4, 4.5, 5], result.Double.BeatSeconds);
    }

    [Fact]
    public void Track_ClickTrack_HalfAndDoubleAreExactlyHalfAndDouble()
    {
        BeatResult result = BeatTracker.Track(ClickTrack(100), SampleRate);

        Assert.Equal(result.Found.BeatsPerMinute / 2, result.Half.BeatsPerMinute);
        Assert.Equal(result.Found.BeatsPerMinute * 2, result.Double.BeatsPerMinute);
    }

    [Fact]
    public void Track_Silence_FindsNoBeatsAndNoTempo()
    {
        BeatResult result = BeatTracker.Track(new float[SampleRate * 5], SampleRate);

        Assert.Empty(result.Found.BeatSeconds);
        Assert.Equal(0, result.Found.BeatsPerMinute);
        Assert.Empty(result.Half.BeatSeconds);
        Assert.Empty(result.Double.BeatSeconds);
    }

    // --- SS-AU2-BT-TEMPO: beat_this is the main finder, the stage 1 tracker the second opinion and the fallback ---

    [Theory]
    [InlineData(133)]
    [InlineData(147)]
    [InlineData(180)]
    public void ASteadyTempo_ReadWithTwoStepSizes_IsNotCalledUnsure(double bpm)
    {
        double[] Rounded(double step) => [.. EvenBeats(200, 60 / bpm).Select(beat => Math.Round(beat / step) * step)];

        BeatResult first = BeatTracker.Describe(Rounded(0.02), 0);
        BeatResult second = BeatTracker.Describe(Rounded(512.0 / 22050), 0);

        Assert.Equal(bpm, first.Found.BeatsPerMinute, 0.5);
        Assert.Equal(bpm, second.Found.BeatsPerMinute, 0.5);
        Assert.False(BeatThisTempo.Find(Rounded(0.02), [], second).Unsure);
    }

    private static double[] EvenBeats(int count, double gap, double first = 0.5) =>
        [.. Enumerable.Range(0, count).Select(index => first + (index * gap))];

    // The downbeats are the beats at these places.
    private static double[] DownbeatsAt(double[] beats, params int[] places) => [.. places.Select(place => beats[place])];

    private static int[] EveryNth(int count, int step, int first = 0) => [.. Enumerable.Range(0, count).Select(index => first + (index * step))];

    private static BeatResult StageOne(double bpm) => BeatTracker.Describe(EvenBeats(40, 60 / bpm), bpm);

    [Fact]
    public void PickPeaks_TakesTheLargestAbovezeroWithinThreeFrames_AveragesNeighboursAndMovesDownbeatsToBeats()
    {
        float[] beat = new float[200];
        float[] downbeat = new float[200];
        Array.Fill(beat, -5f);
        Array.Fill(downbeat, -5f);
        beat[10] = 2; // a peak
        beat[11] = 1; // not the largest within 3 frames
        beat[60] = 3; // two equal neighbours: both are peaks and become one at the mean
        beat[61] = 3;
        beat[100] = 0; // not above zero
        beat[150] = 0.5f;
        beat[154] = 0.7f; // four frames from 150: both are peaks
        downbeat[62] = 1; // moved to the nearest beat, 60.5
        downbeat[190] = 4; // 190 is far from every beat: moves to the nearest, the last (154)

        (double[] beats, double[] downbeats) = BeatThisTempo.PickPeaks(new BeatThisFrames(beat, downbeat));

        Assert.Equal([0.2, 1.21, 3.0, 3.08], beats.Select(seconds => Math.Round(seconds, 3)));
        Assert.Equal([1.21, 3.08], downbeats.Select(seconds => Math.Round(seconds, 3)));
    }

    [Fact]
    public void PickPeaks_WithNoPeaks_GivesNothing()
    {
        (double[] beats, double[] downbeats) = BeatThisTempo.PickPeaks(new BeatThisFrames(new float[100], new float[100]));

        Assert.Empty(beats);
        Assert.Empty(downbeats);
    }

    [Fact]
    public void Find_UsesBeatThisTempoAndBars_WhenTheTrackerAgrees()
    {
        double[] beats = EvenBeats(32, 0.5);

        TempoFinding found = BeatThisTempo.Find(beats, DownbeatsAt(beats, EveryNth(8, 4)), StageOne(119));

        Assert.Equal(120, found.Tempos.Found.BeatsPerMinute, precision: 6);
        Assert.Equal(60, found.Tempos.Half.BeatsPerMinute, precision: 6);
        Assert.Equal(240, found.Tempos.Double.BeatsPerMinute, precision: 6);
        Assert.Equal((4, 4, false, false), (found.TimeSignatureBeats, found.TimeSignatureUnit, found.Unsure, found.TimeSignatureMixed));
        Assert.Equal(0.5, found.FirstBarStartSeconds);
    }

    [Theory]
    [InlineData(100, true)] // 17 % apart
    [InlineData(60, true)] // half: still a disagreement, the Half choice is the way out
    [InlineData(126, true)] // 5 % apart
    [InlineData(124, false)] // 3.3 % apart
    [InlineData(118, false)]
    public void Find_FlagsUnsure_WhenTheTwoFindersDifferByMoreThanFourPercent(double stageOneBpm, bool expectedUnsure)
    {
        double[] beats = EvenBeats(32, 0.5);

        TempoFinding found = BeatThisTempo.Find(beats, [], StageOne(stageOneBpm));

        Assert.Equal(expectedUnsure, found.Unsure);
        Assert.Equal(120, found.Tempos.Found.BeatsPerMinute, precision: 6); // beat_this's tempo is used either way
    }

    [Fact]
    public void Find_WithoutStageOneBeats_IsNotUnsure()
    {
        double[] beats = EvenBeats(32, 0.5);

        TempoFinding found = BeatThisTempo.Find(beats, [], BeatResult.None);

        Assert.False(found.Unsure);
    }

    [Fact]
    public void Find_BeatThisFindsNoBeat_UsesTheStageOneTracker()
    {
        TempoFinding found = BeatThisTempo.Find([], [], StageOne(90));

        Assert.Equal(90, found.Tempos.Found.BeatsPerMinute, precision: 6);
        Assert.Equal(40, found.Tempos.Found.BeatSeconds.Count);
        Assert.True(found.Unsure);
        Assert.Equal((4, 4, null), (found.TimeSignatureBeats, found.TimeSignatureUnit, found.FirstBarStartSeconds));
    }

    [Fact]
    public void Find_BeatThisFindsNoBeatAndTheTrackerOnlyOne_IsUnknown()
    {
        TempoFinding found = BeatThisTempo.Find([], [], BeatTracker.Describe([0.5], 100));

        Assert.Equal((120.0, true), (found.Tempos.Found.BeatsPerMinute, found.Unsure));
        Assert.Empty(found.Tempos.Found.BeatSeconds);
    }

    [Fact]
    public void Find_NoBeatAtAll_Is120AndUnknown()
    {
        TempoFinding found = BeatThisTempo.Find([0.5], [], BeatResult.None);

        Assert.Equal(120, found.Tempos.Found.BeatsPerMinute);
        Assert.Empty(found.Tempos.Found.BeatSeconds);
        Assert.Equal(60, found.Tempos.Half.BeatsPerMinute);
        Assert.Equal(240, found.Tempos.Double.BeatsPerMinute);
        Assert.True(found.Unsure);
    }

    [Fact]
    public void Find_TooFast_IsWrittenAsItsHalf_AndStillOffersHalfAndDouble()
    {
        double[] beats = EvenBeats(60, 0.16); // 375 bpm

        TempoFinding found = BeatThisTempo.Find(beats, [], BeatResult.None);

        Assert.Equal(187.5, found.Tempos.Found.BeatsPerMinute, precision: 6);
        Assert.Equal(30, found.Tempos.Found.BeatSeconds.Count);
        Assert.Equal(93.75, found.Tempos.Half.BeatsPerMinute, precision: 6);
        Assert.Equal(375, found.Tempos.Double.BeatsPerMinute, precision: 6);
        Assert.True(found.Unsure);
    }

    [Fact]
    public void Find_TooSlow_IsWrittenAsItsDouble()
    {
        double[] beats = EvenBeats(20, 2.0); // 30 bpm

        TempoFinding found = BeatThisTempo.Find(beats, [], BeatResult.None);

        Assert.Equal(60, found.Tempos.Found.BeatsPerMinute, precision: 6);
        Assert.Equal(39, found.Tempos.Found.BeatSeconds.Count);
        Assert.True(found.Unsure);
    }

    [Theory]
    [InlineData(3, 3, 4)]
    [InlineData(6, 6, 8)]
    [InlineData(4, 4, 4)]
    public void Find_SteadyBarsOfThreeOrSixBeats_GiveThreeFourOrSixEight(int beatsInBar, int expectedBeats, int expectedUnit)
    {
        double[] beats = EvenBeats(60, 0.5);

        TempoFinding found = BeatThisTempo.Find(beats, DownbeatsAt(beats, EveryNth(60 / beatsInBar, beatsInBar)), StageOne(120));

        Assert.Equal((expectedBeats, expectedUnit, false), (found.TimeSignatureBeats, found.TimeSignatureUnit, found.TimeSignatureMixed));
    }

    [Fact]
    public void Find_LeavesFourFourOnlyWhenThreeQuartersOfTheBarsAgree()
    {
        double[] beats = EvenBeats(120, 0.5);
        // 12 bars of 3 beats then 4 bars of 4 beats: 12 of 16 = exactly 75 %.
        int[] places = [.. EveryNth(12, 3), .. new[] { 36, 40, 44, 48, 52 }];
        TempoFinding atLimit = BeatThisTempo.Find(beats, DownbeatsAt(beats, places), StageOne(120));

        // 11 bars of 3 beats then 5 of 4: 11 of 16 = 69 %.
        int[] fewer = [.. EveryNth(11, 3), .. new[] { 33, 37, 41, 45, 49, 53 }];
        TempoFinding below = BeatThisTempo.Find(beats, DownbeatsAt(beats, fewer), StageOne(120));

        Assert.Equal((3, 4, true), (atLimit.TimeSignatureBeats, atLimit.TimeSignatureUnit, atLimit.TimeSignatureMixed));
        // Too few bars of 3 by length, but 13 of the 17 strong beats share one place in bars of 3 beats.
        Assert.Equal((3, 4, true), (below.TimeSignatureBeats, below.TimeSignatureUnit, below.TimeSignatureMixed));
        Assert.Equal((3, 3), (atLimit.CommonBarBeats, below.CommonBarBeats));
    }

    [Fact]
    public void Find_StrongBeatsOnOnePlaceInThrees_GiveThreeFourAlthoughTheDistancesDoNot()
    {
        double[] beats = EvenBeats(30, 0.5);

        TempoFinding found = BeatThisTempo.Find(beats, DownbeatsAt(beats, [0, 3, 6, 7, 9, 12, 13, 15, 18, 21, 24, 27]), StageOne(120));

        Assert.Equal((3, 4, (double?)beats[0]), (found.TimeSignatureBeats, found.TimeSignatureUnit, found.FirstBarStartSeconds));
    }

    [Fact]
    public void Find_ThePlaceDecides_TheFirstBarStartsAtTheFirstStrongBeatOnThatPlace()
    {
        double[] beats = EvenBeats(30, 0.5);

        TempoFinding found = BeatThisTempo.Find(beats, DownbeatsAt(beats, [1, 3, 6, 7, 9, 12, 13, 15, 18, 21, 24, 27]), StageOne(120));

        Assert.Equal((3, (double?)beats[3]), (found.TimeSignatureBeats, found.FirstBarStartSeconds));
    }

    [Fact]
    public void Find_ThreeFourWithBeatsLeftOut_StaysThreeFour()
    {
        double[] all = EvenBeats(13, 0.5);
        double[] heard = [.. all.Where((_, index) => index != 4 && index != 7)];

        TempoFinding found = BeatThisTempo.Find(heard, DownbeatsAt(all, [0, 3, 6, 9, 12]), StageOne(120));

        Assert.Equal((3, 4), (found.TimeSignatureBeats, found.TimeSignatureUnit));
    }

    [Fact]
    public void Find_ThreeFourWithOneExtraBeatInTheMiddle_StaysThreeFour()
    {
        double[] beats = EvenBeats(31, 0.5);

        TempoFinding found = BeatThisTempo.Find(beats, DownbeatsAt(beats, [0, 3, 6, 9, 12, 16, 19, 22, 25, 28]), StageOne(120));

        Assert.Equal((3, 4), (found.TimeSignatureBeats, found.TimeSignatureUnit));
    }

    [Fact]
    public void Find_FourFourWithOneExtraStrongBeat_StaysFourFour()
    {
        double[] beats = EvenBeats(40, 0.5);

        TempoFinding found = BeatThisTempo.Find(beats, DownbeatsAt(beats, [0, 4, 8, 10, 12, 16, 20, 24, 28, 32, 36]), StageOne(120));

        Assert.Equal((4, 4), (found.TimeSignatureBeats, found.TimeSignatureUnit));
    }

    [Fact]
    public void Find_BarLengthsOutsideTheThreeAreNoSignature_AndNotMixed()
    {
        double[] beats = EvenBeats(60, 0.5);

        TempoFinding found = BeatThisTempo.Find(beats, DownbeatsAt(beats, EveryNth(12, 5)), StageOne(120));

        Assert.Equal((4, 4, false), (found.TimeSignatureBeats, found.TimeSignatureUnit, found.TimeSignatureMixed));
    }

    [Fact]
    public void Find_OneBarOfTwoBeats_ReportsTheFirstStrongBeatThatIsOffTheLines()
    {
        double[] beats = EvenBeats(72, 0.5);
        int[] places = [.. EveryNth(9, 4), .. EveryNth(9, 4, first: 34)];

        TempoFinding found = BeatThisTempo.Find(beats, DownbeatsAt(beats, places), StageOne(120));

        Assert.Equal((4, 4, false), (found.TimeSignatureBeats, found.TimeSignatureUnit, found.TimeSignatureMixed));
        Assert.Equal(beats[34], found.BarsShiftSeconds);
    }

    [Theory]
    [InlineData(new[] { 0, 4, 6, 8, 12, 16, 20, 24, 28, 32, 36 })] // one strong beat too many: two bars of two
    [InlineData(new[] { 0, 4, 8, 16, 20, 24, 28, 32, 36 })] // one strong beat missed
    [InlineData(new[] { 0, 5, 10, 15, 20, 25, 30, 35 })] // five beats in every bar
    public void Find_BarsThatDoNotStayOffTheLines_ReportNoShift(int[] places)
    {
        double[] beats = EvenBeats(40, 0.5);

        TempoFinding found = BeatThisTempo.Find(beats, DownbeatsAt(beats, places), StageOne(120));

        Assert.Null(found.BarsShiftSeconds);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(5)]
    public void Find_EverySeventhOrFifthBeatStrong_CountsThatBarLength(int length)
    {
        double[] beats = EvenBeats(60, 0.5);

        TempoFinding found = BeatThisTempo.Find(beats, DownbeatsAt(beats, EveryNth(60 / length, length)), StageOne(120));

        Assert.Equal((4, 4, false, length), (found.TimeSignatureBeats, found.TimeSignatureUnit, found.TimeSignatureMixed, found.CommonBarBeats));
    }

    [Fact]
    public void TheProgressLine_ShowsQuarterNotesInSixEight()
    {
        var tempo = new TempoFinding(StageOne(180), 6, 8, Unsure: false, TimeSignatureMixed: false, FirstBarStartSeconds: null);

        Assert.Equal("90 BPM, 6/8", AudioAddonJob.DescribeTempo(tempo));
    }

    [Fact]
    public void Find_TheFirstBarStartsAtTheFirstDownbeat()
    {
        double[] beats = EvenBeats(40, 0.5);

        TempoFinding found = BeatThisTempo.Find(beats, DownbeatsAt(beats, EveryNth(9, 4, first: 2)), StageOne(120));

        Assert.Equal(beats[2], found.FirstBarStartSeconds);
    }

    [Fact]
    public void Find_OneDownbeatOrNone_IsFourFour()
    {
        double[] beats = EvenBeats(40, 0.5);

        Assert.Equal((4, 4, null), Pick(BeatThisTempo.Find(beats, [], StageOne(120))));
        Assert.Equal((4, 4, beats[3]), Pick(BeatThisTempo.Find(beats, [beats[3]], StageOne(120))));

        static (int, int, double?) Pick(TempoFinding found) => (found.TimeSignatureBeats, found.TimeSignatureUnit, found.FirstBarStartSeconds);
    }
}
