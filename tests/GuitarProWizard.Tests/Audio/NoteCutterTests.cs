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
    private static readonly int[] PlayedBars = [0, 1, 3, 4];
    private static readonly int[] RestBars = [2, 5];
    private const double GapSeconds = 0.3;
    private const double GlideSeconds = 0.4;
    private const int SemitonesPerOctave = 12;
    private const double Tiny = 2.2250738585072014e-308;

    // A guitar sound is searched between E2 and E6.
    private static readonly PitchRange TestRange = new(LowestMidi: 40, HighestMidi: 88);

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

    [Theory]
    [InlineData(0)]
    [InlineData(0.003)]
    [InlineData(0.006)]
    [InlineData(0.009)]
    [InlineData(0.011)]
    public void NotesAfterRests_AreEachFoundOnce(double shiftSeconds)
    {
        int[] pitches = [52, 57, 62];
        float[] samples = Join(Silence(GapSeconds + shiftSeconds), Pluck(pitches[0], ToneSeconds, -12), Silence(GapSeconds),
            Pluck(pitches[1], ToneSeconds, -12), Silence(GapSeconds), Pluck(pitches[2], ToneSeconds, -12), Silence(GapSeconds));

        IReadOnlyList<FoundNote> found = NoteCutter.Transcribe(samples, SampleRate, TestRange);

        output.WriteLine(string.Join("; ", found.Select(note => $"{note.Pitch} {note.StartSeconds:F3}-{note.EndSeconds:F3}")));
        Assert.Equal(pitches, found.Select(note => note.Pitch));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.01)]
    [InlineData(0.02)]
    [InlineData(0.04)]
    public void ANoteAtTheStartOfTheFile_IsOneNote_AndStartsCloseToItsTime(double startSeconds)
    {
        float[] samples = Join(Silence(startSeconds), Pluck(52, ToneSeconds, -12), Silence(GapSeconds));

        IReadOnlyList<FoundNote> found = NoteCutter.Transcribe(samples, SampleRate, TestRange);

        output.WriteLine(string.Join("; ", found.Select(note => $"{note.Pitch} {note.StartSeconds:F3}-{note.EndSeconds:F3}")));
        FoundNote only = Assert.Single(found);
        Assert.InRange(only.StartSeconds, startSeconds - 0.04, startSeconds + 0.04);
    }

    [Fact]
    public void TheSamePitchStruckAgainWithoutARest_StaysTwoNotes()
    {
        float[] samples = Join(Silence(GapSeconds), Pluck(52, 0.1, -12), Pluck(52, ToneSeconds, -12), Silence(GapSeconds));

        IReadOnlyList<FoundNote> found = NoteCutter.Transcribe(samples, SampleRate, TestRange);

        output.WriteLine(string.Join("; ", found.Select(note => $"{note.Pitch} {note.StartSeconds:F3}-{note.EndSeconds:F3}")));
        Assert.Equal([52, 52], found.Select(note => note.Pitch));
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

    [Theory]
    [InlineData(57, 5, 0.06)]
    [InlineData(57, 5, 0.1)]
    [InlineData(57, 5, 0.15)]
    [InlineData(57, -5, 0.1)]
    [InlineData(57, 7, 0.1)]
    [InlineData(57, -7, 0.15)]
    [InlineData(57.3, -5, 0.1)]
    [InlineData(57.3, 7, 0.06)]
    [InlineData(56.7, 5, 0.15)]
    [InlineData(56.7, -7, 0.1)]
    public void TheNoteAfterAQuickSlide_IsMarked(double first, int halfSteps, double slideSeconds)
    {
        float[] slide = Tone(slideSeconds, time => first + (halfSteps * time / slideSeconds));
        float[] samples = Join(
            Silence(GapSeconds), Tone(ToneSeconds, _ => first), slide, Tone(ToneSeconds, _ => first + halfSteps), Silence(GapSeconds));

        IReadOnlyList<FoundNote> found = NoteCutter.Transcribe(samples, SampleRate, TestRange);

        output.WriteLine(string.Join("; ", found.Select(note => $"{note.Pitch} {note.StartSeconds:F3}-{note.EndSeconds:F3} bend {note.AfterBend}")));
        Assert.True(found[^1].AfterBend);
    }

    [Theory]
    [InlineData(57, 1, 0)]
    [InlineData(57, -3, 0)]
    [InlineData(57.3, 4, 0)]
    [InlineData(57, 5, 0)]
    [InlineData(57.3, 2, 0)]
    [InlineData(56.7, 2, 0)]
    [InlineData(57, 2, 0.45)]
    public void APlainNoteAfterAPlainNote_IsNotMarked(double first, int halfSteps, double vibrato)
    {
        float[] played = Tone(ToneSeconds, time => first + (vibrato * Math.Sin(2 * Math.PI * 5 * time)));
        float[] samples = Join(Silence(GapSeconds), played, Tone(ToneSeconds, _ => first + halfSteps), Silence(GapSeconds));

        IReadOnlyList<FoundNote> found = NoteCutter.Transcribe(samples, SampleRate, TestRange);

        Assert.False(found[^1].AfterBend);
    }

    [Fact]
    public void Silence_GivesNoNotes()
    {
        Assert.Empty(NoteCutter.Transcribe(Silence(2), SampleRate, TestRange));
    }

    // The add-on searches this range for every instrument, so hiss could give notes down to its lowest one.
    private static readonly PitchRange JobRange = new(LowestMidi: 28, HighestMidi: 96);

    private static float[] Hiss(double seconds, double decibels, int seed)
    {
        var random = new Random(seed);
        double rootMeanSquare = Math.Pow(10, decibels / 20);
        // Even noise between -peak and peak has a root mean square of peak / sqrt(3).
        double peak = rootMeanSquare * Math.Sqrt(3);
        return [.. Enumerable.Range(0, (int)(seconds * SampleRate)).Select(_ => (float)(peak * ((2 * random.NextDouble()) - 1)))];
    }

    // A plucked note: a tone with two overtones that dies away, its loudness at the start as a root mean square in decibels.
    private static float[] Pluck(int midi, double seconds, double decibels)
    {
        double peak = Math.Pow(10, decibels / 20) * Math.Sqrt(2);
        double hertz = PitchRange.MidiToHertz(midi);
        return [.. Enumerable.Range(0, (int)(seconds * SampleRate)).Select(index =>
        {
            double time = (double)index / SampleRate;
            double phase = 2 * Math.PI * hertz * time;
            double wave = Math.Sin(phase) + (0.5 * Math.Sin(2 * phase)) + (0.25 * Math.Sin(3 * phase));
            return (float)(peak * wave * Math.Exp(-time / seconds));
        })];
    }

    // Soft hiss under the whole sound, and a tenth of a second of loud noise (a knock) one second before or after the music.
    private static float[] WithHissAndKnock(float[] music, double noteDecibels, bool knockBefore, bool knockAfter)
    {
        float[] knock = Hiss(0.1, noteDecibels, seed: 5);
        float[] second = Silence(1);
        float[] sound = Join(knockBefore ? Join(knock, second) : second, music, knockAfter ? Join(second, knock) : second);
        float[] hiss = Hiss((double)sound.Length / SampleRate, 20 * Math.Log10(0.0003), seed: 6);
        return [.. sound.Select((sample, index) => sample + hiss[index])];
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void SoftRepeatedNotes_AreAllFound_AlsoWithAKnockBesideThem(bool knockBefore, bool knockAfter)
    {
        int[] line = [40, 40, 40, 40, 43, 43, 45, 45];
        int[] played = [.. line, .. line, .. line];
        float[] music = Join([.. played.Select(midi => Pluck(midi, 0.2, -30))]);

        IReadOnlyList<FoundNote> notes = NoteCutter.Transcribe(WithHissAndKnock(music, -30, knockBefore, knockAfter), SampleRate, JobRange);

        Assert.Equal(played, notes.Select(note => note.Pitch));
    }

    // Notes struck again while the one before still sounds: each start is only a small jump, 6 dB up.
    private static float[] StruckAgain(int[] played, double noteSeconds, double decibels)
    {
        const double dropDecibels = 6;
        const double attackSeconds = 0.01;
        double peak = Math.Pow(10, decibels / 20) * Math.Sqrt(2);
        var samples = new List<float>();
        double phase = 0;
        double level = 0;
        foreach (int midi in played)
        {
            double levelBefore = level;
            for (int index = 0; index < (int)(noteSeconds * SampleRate); index++)
            {
                double time = (double)index / SampleRate;
                double target = peak * Math.Pow(10, -dropDecibels * (time / noteSeconds) / 20);
                level = time < attackSeconds ? levelBefore + ((target - levelBefore) * time / attackSeconds) : target;
                phase += 2 * Math.PI * PitchRange.MidiToHertz(midi) / SampleRate;
                samples.Add((float)(level * (Math.Sin(phase) + (0.5 * Math.Sin(2 * phase)) + (0.25 * Math.Sin(3 * phase)))));
            }
        }

        return [.. samples];
    }

    [Fact]
    public void AKnockAfterTheMusic_DoesNotMeltNotesStruckAgainIntoLongOnes()
    {
        int[] line = [40, 40, 40, 40, 43, 43, 45, 45];
        float[] music = StruckAgain([.. line, .. line, .. line], noteSeconds: 0.2, decibels: -30);

        IReadOnlyList<FoundNote> notes = NoteCutter.Transcribe(WithHissAndKnock(music, -20, knockBefore: false, knockAfter: true), SampleRate, JobRange);

        // Of the 24 notes 20 are found; when the knock was the measure for every start it was 9.
        Assert.True(notes.Count >= 18, $"{notes.Count} notes");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LongNotesInHiss_StayWhole_WithAndWithoutAKnock(bool knock)
    {
        float[] music = Join(Pluck(40, 2.5, -30), Pluck(43, 2.5, -30), Pluck(45, 2.5, -30));

        IReadOnlyList<FoundNote> notes = NoteCutter.Transcribe(WithHissAndKnock(music, -30, knockBefore: false, knockAfter: knock), SampleRate, JobRange);

        Assert.Equal([40, 43, 45], notes.Select(note => note.Pitch));
    }

    [Theory]
    [InlineData(-66)]
    [InlineData(-46)]
    public void Hiss_GivesNoNotes(double decibels)
    {
        Assert.Empty(NoteCutter.Transcribe(Hiss(8, decibels, seed: 1), SampleRate, JobRange));
    }

    [Theory]
    [InlineData(-20, -66)]
    [InlineData(-36, -46)]
    public void PluckedNotesWithRestsInHiss_KeepEveryNote_AndGetNoNoteFromThePauses(double noteDecibels, double hissDecibels)
    {
        // A guitar line in eighths at 100 BPM, four bars of it with a bar of rest in the middle.
        const double eighth = 0.3;
        int[] line = [40, 47, 52, 55, 57, 55, 52, 47];
        float[] bar = Join([.. line.Select(midi => Pluck(midi, eighth, noteDecibels))]);
        float[] rest = Silence(line.Length * eighth);
        float[] music = Join(bar, bar, rest, bar, bar, rest);
        float[] hiss = Hiss((double)music.Length / SampleRate, hissDecibels, seed: 2);
        float[] samples = [.. music.Select((sample, index) => sample + hiss[index])];

        var notes = MergeSamePitchNeighbours(NoteCutter.Transcribe(samples, SampleRate, JobRange));

        output.WriteLine(string.Join("; ", notes.Select(note => $"{note.Pitch} {note.StartSeconds:F2}")));
        // Not the whole list: 10 dB above the hiss the low E can be heard as F for a moment, inside the playing.
        double barSeconds = line.Length * eighth;
        var played = PlayedBars.SelectMany(number => line.Select((pitch, index) => (Pitch: pitch, Start: (number * barSeconds) + (index * eighth))));
        Assert.All(played, one => Assert.Contains(notes, note => note.Pitch == one.Pitch && Math.Abs(note.StartSeconds - one.Start) < eighth / 2));
        Assert.DoesNotContain(notes, note => IsInABarOfRest(note.StartSeconds, barSeconds, eighth / 4));
        // The lowest note decides the tuning.
        Assert.Equal(line.Min(), notes.Min(note => note.Pitch));
    }

    /// <summary>The third and the sixth bar are rests; the margin allows a start that is heard a little off its time.</summary>
    private static bool IsInABarOfRest(double seconds, double barSeconds, double margin) =>
        RestBars.Any(number => seconds > (number * barSeconds) + margin && seconds < ((number + 1) * barSeconds) - margin);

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
        // 16 frames of pitch 60 (an onset inside it, past its own start, splits it), then 62 straight after (a jump, no glide); the second
        // track climbs from 60 to 62 in steps of 0.1 semitone instead (a glide).
        double[] jumpMidi = Enumerable.Repeat(60.0, 16).Concat(Enumerable.Repeat(62.0, 10)).ToArray();
        double[] glideMidi = Enumerable.Repeat(60.0, 16).Concat(Enumerable.Range(1, 19).Select(step => 60 + (0.1 * step))).Concat(Enumerable.Repeat(62.0, 10)).ToArray();
        PitchTrack jumpTrack = VoicedTrack(jumpMidi);

        IReadOnlyList<FoundNote> jump = NoteCutter.Cut(jumpTrack, [8]);
        IReadOnlyList<FoundNote> glide = NoteCutter.Cut(VoicedTrack(glideMidi), [8]);

        Assert.Equal([60, 60, 62], jump.Select(note => note.Pitch));
        Assert.Equal([false, false, false], jump.Select(note => note.AfterBend));
        Assert.Equal(jumpTrack.FrameToSeconds(8), jump[1].StartSeconds);
        Assert.Equal([60, 60, 61, 62], glide.Select(note => note.Pitch));
        Assert.Equal([false, false, true, true], glide.Select(note => note.AfterBend));
    }

    [Fact]
    public void Cut_AnAttackHeardAsAnotherPitch_DoesNotKeepTheNoteFromItsOwnOnset()
    {
        // One frame of another pitch at the start of the file, then the note, whose onset is the first possible one.
        PitchTrack track = VoicedTrack([51.0, .. Enumerable.Repeat(52.0, 20)]);

        FoundNote only = Assert.Single(NoteCutter.Cut(track, [6]));

        Assert.Equal(52, only.Pitch);
        Assert.Equal(track.FrameToSeconds(3), only.StartSeconds);
    }

    private static PitchTrack VoicedTrack(double[] midi) =>
        new(midi.Select(note => 440 * Math.Pow(2, (note - 69) / SemitonesPerOctave)).ToArray(), Enumerable.Repeat(true, midi.Length).ToArray(), Enumerable.Repeat(1.0, midi.Length).ToArray(), NoteCutter.HopLength, SampleRate);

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
