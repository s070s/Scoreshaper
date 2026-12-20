using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Tests.Playback;

/// <summary>
/// The time maths of a backing audio file (SS-ED4-AUDIO-SYNC): where in the file each output frame comes from, with the offset, the count-in, the loop's time range and a played range,
/// and that the audio and the first note are heard within 20 ms of each other. The tests use a rate of 1000 frames a second, so one frame is one millisecond; nothing needs a sound device.
/// </summary>
public sealed class BackingAudioCursorTests
{
    private const int Rate = 1000;
    private const double SyncToleranceMilliseconds = 20;

    private static BackingAudioCursor Cursor(
        long fileFrames, double offsetSeconds = 0, double start = 0, double countIn = 0, (double Start, double End)? loop = null, double? until = null, double engineDelay = 0, double latency = PlaybackEngine.LeadMilliseconds) =>
        new(Rate, fileFrames, offsetSeconds, start, BackingAudioTiming.FirstFrameMilliseconds(start, countIn, engineDelay, latency), loop, until);

    /// <summary>The stretches the cursor hands out until at least <paramref name="frames"/> output frames are covered, as (first file frame or -1, frame count).</summary>
    private static List<(long FileFrame, int Frames)> Stretches(BackingAudioCursor cursor, int frames, int bufferFrames = 4096)
    {
        var stretches = new List<(long, int)>();
        for (int covered = 0; covered < frames;)
        {
            var stretch = cursor.Next(Math.Min(bufferFrames, frames - covered));
            Assert.InRange(stretch.Frames, 1, bufferFrames);
            stretches.Add(stretch);
            covered += stretch.Frames;
        }

        return stretches;
    }

    /// <summary>For every output frame, the file frame it carries (-1 for silence).</summary>
    private static long[] Frames(BackingAudioCursor cursor, int frames, int bufferFrames = 4096)
    {
        var output = new List<long>();
        foreach (var (fileFrame, count) in Stretches(cursor, frames, bufferFrames))
        {
            output.AddRange(Enumerable.Range(0, count).Select(index => fileFrame < 0 ? BackingAudioCursor.Silence : fileFrame + index));
        }

        return [.. output.Take(frames)];
    }

    [Fact]
    public void FirstFrame_IsEarlierByTheCountIn_AndByWhatTheSoundIsSlowerThanTheAudio()
    {
        Assert.Equal(0, BackingAudioTiming.FirstFrameMilliseconds(0, 0, 0, PlaybackEngine.LeadMilliseconds));
        Assert.Equal(-2000, BackingAudioTiming.FirstFrameMilliseconds(0, 2000, 0, PlaybackEngine.LeadMilliseconds));
        Assert.Equal(4000 - 30, BackingAudioTiming.FirstFrameMilliseconds(4000, 0, 40, 20));
        Assert.Equal(4000 + 20, BackingAudioTiming.FirstFrameMilliseconds(4000, 0, 0, 30));
        Assert.Equal(0, BackingAudioTiming.StartCutMilliseconds(40, 20));
        Assert.Equal(20, BackingAudioTiming.StartCutMilliseconds(0, 30));
    }

    [Fact]
    public void FileSeconds_IsTheSongTimeLessTheOffset()
    {
        Assert.Equal(0.5, BackingAudioTiming.FileSecondsAt(2000, 1.5), 6);
        Assert.Equal(4.0, BackingAudioTiming.FileSecondsAt(2000, -2), 6);
    }

    [Fact]
    public void CountIn_IsSilent_ThenTheFileStartsAtTheFirstNote()
    {
        long[] output = Frames(Cursor(fileFrames: 10_000, start: 0, countIn: 2000), 2600);

        Assert.All(output.Take(2000), frame => Assert.Equal(BackingAudioCursor.Silence, frame));
        Assert.Equal(0, output[2000]);
        Assert.Equal(599, output[2599]);
    }

    [Fact]
    public void PlayingFromTheMiddle_StartsTheFileAtThatSongTime_AfterTheCountIn()
    {
        long[] output = Frames(Cursor(fileFrames: 20_000, start: 4000, countIn: 1000), 1500);

        Assert.All(output.Take(1000), frame => Assert.Equal(BackingAudioCursor.Silence, frame));
        Assert.Equal(4000, output[1000]);
        Assert.Equal(4499, output[1499]);
    }

    [Fact]
    public void PositiveOffset_WaitsBeforeTheFileBegins()
    {
        long[] output = Frames(Cursor(fileFrames: 10_000, offsetSeconds: 1.5), 2000);

        Assert.All(output.Take(1500), frame => Assert.Equal(BackingAudioCursor.Silence, frame));
        Assert.Equal(0, output[1500]);
    }

    [Fact]
    public void NegativeOffset_LeavesOutTheStartOfTheFile()
    {
        long[] output = Frames(Cursor(fileFrames: 10_000, offsetSeconds: -2), 100);

        Assert.Equal(2000, output[0]);
        Assert.Equal(2099, output[99]);
    }

    [Fact]
    public void AfterTheEndOfTheFile_ThereIsOnlySilence()
    {
        long[] output = Frames(Cursor(fileFrames: 1000), 5000);

        Assert.Equal(999, output[999]);
        Assert.All(output.Skip(1000), frame => Assert.Equal(BackingAudioCursor.Silence, frame));
    }

    [Fact]
    public void ThePlayedRange_EndsWithSilence()
    {
        long[] output = Frames(Cursor(fileFrames: 10_000, until: 2000), 6000);

        Assert.Equal(1999, output[1999]);
        Assert.All(output.Skip(2000), frame => Assert.Equal(BackingAudioCursor.Silence, frame));
    }

    [Fact]
    public void Loop_GoesRoundTheTimeRange_AndTheCountInComesOnlyBeforeTheFirstPass()
    {
        // Playing starts at the loop's start, with a count-in of 500 ms: silence once, then the loop 1000..3000 over and over.
        var cursor = Cursor(fileFrames: 20_000, start: 1000, countIn: 500, loop: (1000, 3000));
        long[] output = Frames(cursor, 500 + 2000 + 2000 + 300);

        Assert.All(output.Take(500), frame => Assert.Equal(BackingAudioCursor.Silence, frame));
        Assert.Equal(1000, output[500]);
        Assert.Equal(2999, output[2499]);
        Assert.Equal(1000, output[2500]);
        Assert.Equal(2999, output[4499]);
        Assert.Equal(1000, output[4500]);
        Assert.Equal(1299, output[4799]);
    }

    [Fact]
    public void Loop_StartedInItsMiddle_FinishesThePassThenGoesBackToTheLoopStart()
    {
        long[] output = Frames(Cursor(fileFrames: 20_000, start: 2500, loop: (1000, 3000)), 1500);

        Assert.Equal(2500, output[0]);
        Assert.Equal(2999, output[499]);
        Assert.Equal(1000, output[500]);
        Assert.Equal(1999, output[1499]);
    }

    [Fact]
    public void Loop_KeepsWhatWentOverTheEnd_WhenTheBufferIsLargerThanTheRest()
    {
        // Buffers that do not divide the loop: the loop's frames still follow one another with no gap and no repeat.
        long[] output = Frames(Cursor(fileFrames: 20_000, start: 1000, loop: (1000, 1700)), 3000, bufferFrames: 512);

        for (int frame = 0; frame < output.Length; frame++)
        {
            Assert.Equal(1000 + (frame % 700), output[frame]);
        }
    }

    [Fact]
    public void ALoopShorterThanTheEngineLoops_IsPlayedOnce()
    {
        long[] output = Frames(Cursor(fileFrames: 20_000, start: 1000, loop: (1000, 1030)), 200);

        Assert.Equal(Enumerable.Range(1000, 200).Select(frame => (long)frame), output);
    }

    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(0, 20, 0)]
    [InlineData(0, 30, 0)]
    [InlineData(40, 20, 0)]
    [InlineData(40, 30, 2000)]
    [InlineData(80, 10, 2000)]
    [InlineData(80, 30, 0)]
    public void TheAudioAndTheFirstNote_AreHeardWithin20Milliseconds(double engineDelay, double latency, double countIn)
    {
        const double start = 6000;
        var cursor = Cursor(fileFrames: 40_000, start: start, countIn: countIn, engineDelay: engineDelay, latency: latency);

        // The song time of the first note's frame, or of the first frame there is when the audio's own delay cut the start off (it is later, by StartCutMilliseconds).
        double firstFrame = BackingAudioTiming.FirstFrameMilliseconds(start, countIn, engineDelay, latency);
        double wanted = Math.Max(start, firstFrame);
        Assert.InRange(wanted - start, 0, SyncToleranceMilliseconds);

        // The output frame that carries that file frame, and when it is heard: the output's delay after the audio started.
        long outputFrame = 0;
        long? found = null;
        while (found is null && outputFrame < 20_000)
        {
            var (fileFrame, count) = cursor.Next(256);
            if (fileFrame >= 0 && (long)wanted >= fileFrame && (long)wanted < fileFrame + count)
            {
                found = outputFrame + ((long)wanted - fileFrame);
            }

            outputFrame += count;
        }

        // The notes are sent a lead after the clock is set, the count-in later still, and heard their own delay after that.
        double noteHeard = PlaybackEngine.LeadMilliseconds + countIn + engineDelay + (wanted - start);
        Assert.NotNull(found);
        double audioHeard = latency + found!.Value;
        Assert.InRange(Math.Abs(audioHeard - noteHeard), 0, SyncToleranceMilliseconds);
    }

    [Fact]
    public void WhenTheAudioIsTheSlowerOutput_ItsFirstFewMillisecondsAreCut_AtMostTheToleranceHere()
    {
        // No count-in, playing from the very start with an audio delay 30 ms above the sound's: the audio's first 20 ms cannot be heard, and the first note is not delayed.
        var cursor = Cursor(fileFrames: 10_000, start: 0, countIn: 0, engineDelay: 0, latency: 30);

        var (fileFrame, _) = cursor.Next(100);

        Assert.Equal(20L, fileFrame);
        Assert.Equal(20, BackingAudioTiming.StartCutMilliseconds(0, 30));
        Assert.True(fileFrame <= SyncToleranceMilliseconds);
    }

    [Fact]
    public void AnEmptyAsk_GivesNothing()
    {
        var (fileFrame, frames) = Cursor(1000).Next(0);

        Assert.Equal(BackingAudioCursor.Silence, fileFrame);
        Assert.Equal(0, frames);
    }
}
