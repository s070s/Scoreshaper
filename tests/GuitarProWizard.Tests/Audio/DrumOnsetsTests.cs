using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU-DRUMS: the band onset drum finder, on bursts made in code (a thump, a mid noise burst, a high noise burst).</summary>
public sealed class DrumOnsetsTests
{
    private const int SampleRate = AudioFile.SampleRate;
    private const int KickPitch = 36;
    private const int SnarePitch = 38;
    private const int HihatPitch = 42;
    private const double LeadSeconds = 0.5;
    private const double TailSeconds = 0.7;
    private const double AttackSeconds = 0.003; // a soft start, so the burst is not a broadband click of its own

    // One hop plus two hops for the 2048-sample (93 ms) window, which sees a burst a little before and after its start.
    private const double StartToleranceSeconds = 3.0 * DrumOnsets.HopLength / SampleRate;

    // A decaying burst of sine waves with random phases: one wave for the thump, a comb of waves (a noise-like sound that
    // stays inside the band by construction) for the snare and the hi-hat.
    private static float[] Burst(double lowHertz, double highHertz, double stepHertz, double decaySeconds)
    {
        var random = new Random(7);
        double[] hertz = [.. Enumerable.Range(0, (int)((highHertz - lowHertz) / stepHertz) + 1).Select(step => lowHertz + (step * stepHertz))];
        double[] phases = [.. hertz.Select(_ => random.NextDouble() * 2 * Math.PI)];
        float[] samples = new float[(int)(6 * decaySeconds * SampleRate)];
        for (int index = 0; index < samples.Length; index++)
        {
            double seconds = (double)index / SampleRate;
            double sum = 0;
            for (int wave = 0; wave < hertz.Length; wave++)
            {
                sum += Math.Sin((2 * Math.PI * hertz[wave] * seconds) + phases[wave]);
            }

            double attack = Math.Min(1, seconds / AttackSeconds);
            samples[index] = (float)(0.8 * attack * Math.Exp(-seconds / decaySeconds) * sum / hertz.Length);
        }

        return samples;
    }

    private static float[] Kick() => Burst(60, 60, 1, 0.08);

    private static float[] Snare() => Burst(200, 2000, 50, 0.05);

    private static float[] Hihat() => Burst(6500, 10500, 100, 0.03);

    private static float[] InSilence(float[] burst) => [.. new float[(int)(LeadSeconds * SampleRate)], .. burst, .. new float[(int)(TailSeconds * SampleRate)]];

    [Theory]
    [InlineData(KickPitch)]
    [InlineData(SnarePitch)]
    [InlineData(HihatPitch)]
    public void Transcribe_EachBurstIsFoundAsItsOwnPieceAtItsStart(int pitch)
    {
        float[] burst = pitch switch
        {
            KickPitch => Kick(),
            SnarePitch => Snare(),
            _ => Hihat(),
        };

        IReadOnlyList<FoundNote> hits = DrumOnsets.Transcribe(InSilence(burst), SampleRate);

        Assert.True(HasHit(hits, pitch, LeadSeconds), $"No hit of pitch {pitch} near {LeadSeconds} s: {string.Join(", ", hits.Select(hit => $"{hit.Pitch}@{hit.StartSeconds:F3}"))}");
    }

    // Each band is scaled to its own loudest point (80 dB range), so a band with no real sound still reports the leakage of a
    // burst in another band as a faint hit. The test therefore looks for the right piece, not for the absence of the others.
    private static bool HasHit(IReadOnlyList<FoundNote> hits, int pitch, double seconds) =>
        hits.Any(hit => hit.Pitch == pitch && Math.Abs(hit.StartSeconds - seconds) <= StartToleranceSeconds);

    // Bursts half a second apart, the first one so long after the start of the file, with even noise 35 dB below full level or none.
    private static float[] Loop(float[] burst, double firstSeconds, bool withNoise)
    {
        float[] samples = new float[(int)((firstSeconds + 4) * SampleRate)];
        for (int beat = 0; beat < 8; beat++)
        {
            burst.CopyTo(samples, (int)((firstSeconds + (beat * 0.5)) * SampleRate));
        }

        var random = new Random(11);
        double peak = withNoise ? Math.Pow(10, -35 / 20.0) * Math.Sqrt(3) : 0;
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] += (float)(peak * ((2 * random.NextDouble()) - 1));
        }

        return samples;
    }

    [Theory]
    [InlineData(KickPitch, 0, false)]
    [InlineData(SnarePitch, 0, false)]
    [InlineData(HihatPitch, 0, false)]
    [InlineData(KickPitch, 0.02, false)]
    [InlineData(SnarePitch, 0.02, false)]
    [InlineData(HihatPitch, 0.02, false)]
    [InlineData(KickPitch, 0, true)]
    [InlineData(SnarePitch, 0, true)]
    [InlineData(HihatPitch, 0, true)]
    [InlineData(KickPitch, 0.4, true)]
    [InlineData(SnarePitch, 0.4, true)]
    [InlineData(HihatPitch, 0.4, true)]
    public void Transcribe_EveryBurstOfALoopIsFound_AlsoRightAtTheStartOfTheFile(int pitch, double firstSeconds, bool withNoise)
    {
        float[] burst = pitch switch
        {
            KickPitch => Kick(),
            SnarePitch => Snare(),
            _ => Hihat(),
        };

        IReadOnlyList<FoundNote> hits = DrumOnsets.Transcribe(Loop(burst, firstSeconds, withNoise), SampleRate);

        Assert.All(Enumerable.Range(0, 8), beat => Assert.True(HasHit(hits, pitch, firstSeconds + (beat * 0.5)), $"no hit for burst {beat}"));
        Assert.DoesNotContain(hits, hit => hit.Pitch == pitch && hit.StartSeconds < firstSeconds - StartToleranceSeconds);
    }

    [Fact]
    public void Transcribe_DigitalSilence_HasNoHit()
    {
        Assert.Empty(DrumOnsets.Transcribe(new float[2 * SampleRate], SampleRate));
    }

    [Fact]
    public void Transcribe_ThreePiecesInARowAreFoundInOrder()
    {
        const double gapSeconds = 0.3;
        float[] gap = new float[(int)(gapSeconds * SampleRate)];
        float[] samples = [.. new float[(int)(LeadSeconds * SampleRate)], .. Kick(), .. gap, .. Snare(), .. gap, .. Hihat(), .. gap];

        IReadOnlyList<FoundNote> hits = DrumOnsets.Transcribe(samples, SampleRate);

        double snareStart = LeadSeconds + (Kick().Length / (double)SampleRate) + gapSeconds;
        double hihatStart = snareStart + (Snare().Length / (double)SampleRate) + gapSeconds;
        Assert.True(HasHit(hits, KickPitch, LeadSeconds));
        Assert.True(HasHit(hits, SnarePitch, snareStart));
        Assert.True(HasHit(hits, HihatPitch, hihatStart));
    }

    // A file with a low rate holds nothing as high as a hi-hat; after the conversion only the filter's leftovers are up there.
    [Theory]
    [InlineData(8000)]
    [InlineData(11025)]
    public void Transcribe_KicksAndSnaresFromALowSampleRate_GiveNoHihat(int fileRate)
    {
        float[] gap = new float[(int)(0.3 * SampleRate)];
        float[] original = [.. gap, .. Kick(), .. gap, .. Snare(), .. gap, .. Kick(), .. gap, .. Snare(), .. gap];
        float[] recorded = Resampler.Resample(original, SampleRate, fileRate);

        IReadOnlyList<FoundNote> hits = DrumOnsets.Transcribe(Resampler.Resample(recorded, fileRate, SampleRate), SampleRate);

        Assert.Contains(hits, hit => hit.Pitch == KickPitch);
        Assert.Contains(hits, hit => hit.Pitch == SnarePitch);
        Assert.DoesNotContain(hits, hit => hit.Pitch == HihatPitch);
    }

    [Theory]
    [InlineData(8000, true, "recorded at 8 kHz, so hi-hats cannot be found")]
    [InlineData(11025, true, "recorded at 11 kHz, so hi-hats cannot be found")]
    [InlineData(8000, false, "recorded at 8 kHz, so high notes may be missing")]
    [InlineData(16000, true, "recorded at 16 kHz, so high notes may be missing")]
    public void LowSampleRate_SaysForDrumsThatHihatsCannotBeFound(int fileRate, bool isDrums, string sentence)
    {
        Assert.Equal(sentence, AudioFailures.LowSampleRate(fileRate, isDrums));
    }

    [Fact]
    public void Transcribe_SilenceGivesNoHits()
    {
        Assert.Empty(DrumOnsets.Transcribe(new float[2 * SampleRate], SampleRate));
    }
}
