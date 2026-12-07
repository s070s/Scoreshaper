using GuitarProWizard.AudioAddon;
using GuitarProWizard.Core.Audio;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Audio;

/// <summary>pYIN step 2 (SS-AU-PYIN-B): the Viterbi path and the cut into notes, on tones made in code.</summary>
public sealed class NoteCutterTests(ITestOutputHelper output)
{
    private const int SampleRate = AudioFile.SampleRate;
    private const double Amplitude = 0.5;
    private const double OneHopSeconds = (double)NoteCutter.HopLength / SampleRate;
    private const double ToneSeconds = 0.5;
    private const double GapSeconds = 0.3;
    private const double GlideSeconds = 0.4;
    private const int SemitonesPerOctave = 12;
    private const double Tiny = 2.2250738585072014e-308;

    // A guitar sound is searched between E2 and E6.
    private static readonly PitchRange TestRange = PitchRanges.Guitar;

    // Samples of a tone whose pitch (in MIDI notes, may be fractional) follows the function of the time; phase-continuous.
    private static float[] Tone(double seconds, Func<double, double> midiAtTime)
    {
        float[] samples = new float[(int)(seconds * SampleRate)];
        double phase = 0;
        for (int index = 0; index < samples.Length; index++)
        {
            double hertz = 440 * Math.Pow(2, (midiAtTime((double)index / SampleRate) - 69) / SemitonesPerOctave);
            phase += 2 * Math.PI * hertz / SampleRate;
            samples[index] = (float)(Amplitude * (Math.Sin(phase) + (0.5 * Math.Sin(2 * phase)) + (0.25 * Math.Sin(3 * phase))));
        }

        return samples;
    }

    private static float[] Steady(int midi, double seconds) => Tone(seconds, _ => midi);

    private static float[] Silence(double seconds) => new float[(int)(seconds * SampleRate)];

    private static float[] Join(params float[][] parts) => parts.SelectMany(part => part).ToArray();

    // pYIN frames are 2048 samples wide and centred, so a tone is already seen up to half a frame (46 ms) before it starts and
    // until half a frame after it ends; the onset split can also move a start one hop or two later. The edges are checked to that.
    private const double EdgeToleranceSeconds = (double)Pyin.FrameLength / 2 / SampleRate + (2 * OneHopSeconds);

    // Notes of the same pitch that touch (a note split off at an onset) are one tone: its first start, its last end.
    private static List<FoundNote> MergeSamePitchNeighbours(IReadOnlyList<FoundNote> notes)
    {
        var merged = new List<FoundNote>();
        foreach (FoundNote note in notes)
        {
            bool continues = merged.Count > 0 && merged[^1].Pitch == note.Pitch && merged[^1].EndSeconds == note.StartSeconds;
            if (continues)
            {
                merged[^1] = merged[^1] with { EndSeconds = note.EndSeconds };
                continue;
            }

            merged.Add(note);
        }

        return merged;
    }

    [Fact]
    public void ThreeNotesWithGaps_GiveThreeNotesNearTheirStartAndEnd()
    {
        int[] pitches = [57, 62, 66];
        float[] samples = Join(Silence(GapSeconds), Steady(pitches[0], ToneSeconds), Silence(GapSeconds), Steady(pitches[1], ToneSeconds), Silence(GapSeconds), Steady(pitches[2], ToneSeconds), Silence(GapSeconds));

        IReadOnlyList<FoundNote> found = NoteCutter.Transcribe(samples, SampleRate, TestRange);

        List<FoundNote> notes = MergeSamePitchNeighbours(found);
        output.WriteLine(string.Join("; ", found.Select(note => $"{note.Pitch} {note.StartSeconds:F3}-{note.EndSeconds:F3}")));
        Assert.Equal(pitches, notes.Select(note => note.Pitch));
        for (int index = 0; index < pitches.Length; index++)
        {
            double expectedStart = GapSeconds + (index * (ToneSeconds + GapSeconds));
            Assert.InRange(notes[index].StartSeconds, expectedStart - EdgeToleranceSeconds, expectedStart + EdgeToleranceSeconds);
            Assert.InRange(notes[index].EndSeconds, expectedStart + ToneSeconds - EdgeToleranceSeconds, expectedStart + ToneSeconds + EdgeToleranceSeconds);
            Assert.False(notes[index].AfterBend);
            Assert.Equal(notes[index].Pitch, notes[index].HeardAsPitch);
        }
    }

    [Fact]
    public void GlideBetweenTwoNotes_IsMarkedAfterBend()
    {
        // A whole tone up over 0.4 s, which pYIN follows (a fast glide makes it lose the pitch, and then it is no glide).
        float[] glide = Tone(GlideSeconds, time => 57 + (2 * time / GlideSeconds));
        float[] samples = Join(Silence(GapSeconds), Steady(57, ToneSeconds), glide, Steady(59, ToneSeconds), Silence(GapSeconds));

        IReadOnlyList<FoundNote> found = NoteCutter.Transcribe(samples, SampleRate, TestRange);

        List<FoundNote> notes = MergeSamePitchNeighbours(found);
        output.WriteLine(string.Join("; ", found.Select(note => $"{note.Pitch} {note.StartSeconds:F3}-{note.EndSeconds:F3} bend {note.AfterBend}")));
        Assert.Equal([57, 58, 59], notes.Select(note => note.Pitch));
        Assert.Equal([false, true, true], notes.Select(note => note.AfterBend));
        double lastEnd = GapSeconds + ToneSeconds + GlideSeconds + ToneSeconds;
        Assert.InRange(notes[^1].EndSeconds, lastEnd - EdgeToleranceSeconds, lastEnd + EdgeToleranceSeconds);
    }

    [Fact]
    public void Silence_GivesNoNotes()
    {
        Assert.Empty(NoteCutter.Transcribe(Silence(2), SampleRate, TestRange));
    }

    [Fact]
    public void ATrackShorterThanTheShortestNote_GivesNoNote()
    {
        float[] samples = Join(Silence(GapSeconds), Steady(57, NoteCutter.MinNoteSeconds / 2), Silence(GapSeconds));

        Assert.Empty(NoteCutter.Transcribe(samples, SampleRate, TestRange));
    }

    [Fact]
    public void CleanLegatoJump_IsNotMarkedAfterBend()
    {
        // Two tones joined with no gap and an instant change of pitch: a hammer-on or a clean step, no glide.
        float[] samples = Join(Silence(GapSeconds), Steady(57, ToneSeconds), Steady(59, ToneSeconds), Silence(GapSeconds));

        IReadOnlyList<FoundNote> found = NoteCutter.Transcribe(samples, SampleRate, TestRange);

        List<FoundNote> notes = MergeSamePitchNeighbours(found);
        output.WriteLine(string.Join("; ", found.Select(note => $"{note.Pitch} {note.StartSeconds:F3}-{note.EndSeconds:F3} bend {note.AfterBend}")));
        Assert.Equal([57, 59], notes.Select(note => note.Pitch));
        Assert.All(notes, note => Assert.False(note.AfterBend));
    }

    [Fact]
    public void Cut_SplitsAtOnsets_AndMarksOnlyAGradualChangeOfPitchAsGlide()
    {
        // 10 frames of pitch 60 (an onset in the middle splits it), then 62 straight after (a jump, no glide); the second
        // track climbs from 60 to 62 in steps of 0.1 semitone instead (a glide).
        double[] jumpMidi = Enumerable.Repeat(60.0, 10).Concat(Enumerable.Repeat(62.0, 10)).ToArray();
        double[] glideMidi = Enumerable.Repeat(60.0, 10).Concat(Enumerable.Range(1, 19).Select(step => 60 + (0.1 * step))).Concat(Enumerable.Repeat(62.0, 10)).ToArray();
        PitchTrack jumpTrack = VoicedTrack(jumpMidi);

        IReadOnlyList<FoundNote> jump = NoteCutter.Cut(jumpTrack, [5]);
        IReadOnlyList<FoundNote> glide = NoteCutter.Cut(VoicedTrack(glideMidi), [5]);

        Assert.Equal([60, 60, 62], jump.Select(note => note.Pitch));
        Assert.Equal([false, false, false], jump.Select(note => note.AfterBend));
        Assert.Equal(jumpTrack.FrameToSeconds(5), jump[1].StartSeconds);
        Assert.Equal([60, 60, 61, 62], glide.Select(note => note.Pitch));
        Assert.Equal([false, false, true, true], glide.Select(note => note.AfterBend));
    }

    private static PitchTrack VoicedTrack(double[] midi) =>
        new(midi.Select(note => 440 * Math.Pow(2, (note - 69) / SemitonesPerOctave)).ToArray(), Enumerable.Repeat(true, midi.Length).ToArray(), NoteCutter.HopLength, SampleRate);

    // The same search as PyinViterbi.Decode, written the way librosa does it: the full matrix of chances between all states
    // (local triangle window, kron with the kind-switch matrix), logarithms with tiny added, moves below the minimum skipped.
    private static int[] DenseDecode(double[][] logObservations, int binCount, int halfWidth, double switchProbability, double minProbability)
    {
        int width = (2 * halfWidth) + 1;
        double[] window = new double[width]; // scipy.signal.windows.triang for an odd width
        for (int index = 0; index < width; index++)
        {
            window[index] = 2.0 * (Math.Min(index, width - 1 - index) + 1) / (width + 1);
        }

        int stateCount = 2 * binCount;
        double[,] logChance = new double[stateCount, stateCount];
        for (int from = 0; from < stateCount; from++)
        {
            for (int to = 0; to < stateCount; to++)
            {
                int fromBin = from % binCount;
                int toBin = to % binCount;
                double rowSum = Enumerable.Range(0, binCount).Where(bin => Math.Abs(bin - fromBin) <= halfWidth).Sum(bin => window[halfWidth + bin - fromBin]);
                double local = Math.Abs(toBin - fromBin) <= halfWidth ? window[halfWidth + toBin - fromBin] / rowSum : 0;
                double kind = (from / binCount) == (to / binCount) ? 1 - switchProbability : switchProbability;
                double chance = kind * local;
                logChance[from, to] = chance >= minProbability ? Math.Log(chance + Tiny) : double.NegativeInfinity;
            }
        }

        double[] value = logObservations[0].Select(log => log + Math.Log((1.0 / stateCount) + Tiny)).ToArray();
        int[][] pointer = new int[logObservations.Length][];
        for (int frame = 1; frame < logObservations.Length; frame++)
        {
            double[] next = new double[stateCount];
            pointer[frame] = new int[stateCount];
            for (int to = 0; to < stateCount; to++)
            {
                double best = double.NegativeInfinity;
                for (int from = 0; from < stateCount; from++)
                {
                    double cost = value[from] + logChance[from, to];
                    if (cost > best)
                    {
                        best = cost;
                        pointer[frame][to] = from;
                    }
                }

                next[to] = logObservations[frame][to] + best;
            }

            value = next;
        }

        int[] states = new int[logObservations.Length];
        states[^1] = Array.IndexOf(value, value.Max());
        for (int frame = logObservations.Length - 2; frame >= 0; frame--)
        {
            states[frame] = pointer[frame + 1][states[frame + 1]];
        }

        return states;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void BandedViterbi_GivesTheSamePathAsTheDenseMatrix(int seed)
    {
        const int binCount = 14;
        const int halfWidth = 3;
        const int frameCount = 60;
        const double switchProbability = 0.01;
        const double minProbability = 2e-3; // cuts the far ends of the kind switch, as librosa 1.0.1's 1e-4 does at full size
        var random = new Random(seed);
        double[][] logObservations = new double[frameCount][];
        for (int frame = 0; frame < frameCount; frame++)
        {
            // A few candidate pitches with a random chance each; the rest of the voiced states and the unvoiced share what is left.
            double[] observation = new double[2 * binCount];
            Array.Fill(observation, Tiny, 0, binCount);
            double voiced = 0;
            for (int candidate = 0; candidate < 3; candidate++)
            {
                double chance = random.NextDouble() * 0.3;
                observation[random.Next(binCount)] = chance;
                voiced += chance;
            }

            Array.Fill(observation, (1 - Math.Min(voiced, 1)) / binCount, binCount, binCount);
            logObservations[frame] = observation.Select(chance => Math.Log(chance + Tiny)).ToArray();
        }

        int[] banded = PyinViterbi.Decode(logObservations, binCount, halfWidth, switchProbability, minProbability);
        int[] dense = DenseDecode(logObservations, binCount, halfWidth, switchProbability, minProbability);

        Assert.Equal(dense, banded);
    }
}
