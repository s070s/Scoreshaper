// Follows the research's cqt_notes in research/audio/transcribe.py (method "second-cqt") with librosa 1.0.1 (ISC licence, see
// the librosa notice shipped with the add-on): constantq.cqt (see Cqt.cs), core.amplitude_to_db(ref=max, top_db=80),
// core.time_to_frames and onset.onset_detect (see OnsetDetector.cs).
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>
/// A plain signal-processing way to find notes, with no trained model: at each note start, the pitches whose constant-Q
/// energy jumps up and is loud enough. It serves the cross-check as an independent second opinion to pYIN.
/// </summary>
public static class SpectrumNotes
{
    public const int HopLength = 256;
    public const int LowestMidi = 28; // E1, the research's lowest bin
    public const int BinCount = 84;
    public const int BinsPerOctave = 12;

    private const double AmplitudeFloor = 1e-5; // amplitude_to_db's amin
    private const double TopDecibels = 80;
    private const double LoudDecibels = -30; // below the loudest point of the whole file
    private const double JumpDecibels = 6; // the rise from a little before the start to a little after it
    private const int FramesBefore = 2;
    private const int FramesAfter = 3;

    // The transform measures a low pitch over a long time (0.4 s for E1), so even a note out of silence grows slowly there:
    // below the guitar's low E the rise is measured over this share of that time, before and after the start. From there up
    // the few frames above are enough, and a longer look reaches the other strings of a strum (clean chords: sure notes right fell from 97 to 91 %).
    private const double LowPitchShare = 0.25;
    private const double OvertoneToleranceDecibels = 3;
    private static readonly int[] OvertoneSteps = [12, 19, 24];

    /// <summary>The notes of a mono signal, from <paramref name="lowestMidi"/> up.</summary>
    public static IReadOnlyList<FoundNote> Transcribe(float[] samples, int sampleRate, int lowestMidi = LowestMidi, CancellationToken cancellation = default)
    {
        // One bin more below the lowest note, so that this note has a neighbour on both sides; the highest bin stays the same.
        int firstMidi = lowestMidi - 1;
        int binCount = LowestMidi + BinCount - firstMidi;
        double[][] decibels = ToDecibels(Cqt.Magnitudes(samples, sampleRate, HopLength, PitchRange.MidiToHertz(firstMidi), binCount, BinsPerOctave, cancellation));
        int[] lowPitchFrames = [.. Enumerable.Range(firstMidi, binCount).Select(midi => LowPitchFrames(midi, sampleRate))];
        double endSeconds = (double)samples.Length / sampleRate;
        var notes = new List<FoundNote>();
        var openNotes = new Dictionary<int, double>(); // bin -> start seconds
        foreach (int onsetFrame in OnsetDetector.FindOnsetFrames(samples, sampleRate, cancellation))
        {
            cancellation.ThrowIfCancellationRequested();
            double start = (double)(onsetFrame * OnsetDetector.HopLength) / sampleRate;
            int frame = FrameOf(start, sampleRate);
            int[] before = [.. lowPitchFrames.Select(frames => Math.Max(0, frame - Math.Max(FramesBefore, frames)))];
            int[] after = [.. lowPitchFrames.Select(frames => Math.Min(decibels[0].Length - 1, frame + Math.Max(FramesAfter, frames)))];
            List<int> peaks = FindPeaks(decibels, before, after);
            foreach (int bin in openNotes.Keys.ToList())
            {
                if (decibels[bin][after[bin]] <= LoudDecibels || peaks.Contains(bin))
                {
                    notes.Add(MakeNote(openNotes[bin], start, firstMidi + bin));
                    openNotes.Remove(bin);
                }
            }

            foreach (int bin in peaks)
            {
                openNotes[bin] = start;
            }
        }

        notes.AddRange(openNotes.Select(open => MakeNote(open.Value, endSeconds, firstMidi + open.Key)));
        return notes.Where(note => note.EndSeconds - note.StartSeconds >= NoteCutter.MinNoteSeconds).OrderBy(note => note.StartSeconds).ToList();
    }

    // How many frames before and after a start a low pitch is looked at; 0 for the other pitches, which need no longer look.
    private static int LowPitchFrames(int midi, int sampleRate)
    {
        if (midi >= PitchRanges.GuitarLowestMidi)
        {
            return 0;
        }

        double windowSamples = Cqt.WindowSamples(PitchRange.MidiToHertz(midi), sampleRate, BinsPerOctave);
        return (int)Math.Round(windowSamples * LowPitchShare / HopLength);
    }

    // librosa.time_to_frames: whole samples (truncated), then whole hops.
    private static int FrameOf(double seconds, int sampleRate) => (int)((long)(seconds * sampleRate) / HopLength);

    // amplitude_to_db(ref=np.max): decibels below the loudest value of the whole spectrum, nothing lower than 80 below it.
    private static double[][] ToDecibels(double[][] magnitudes)
    {
        double reference = Math.Max(AmplitudeFloor, magnitudes.Max(row => row.Max()));
        double[][] decibels = magnitudes.Select(row => row.Select(value => 20 * Math.Log10(Math.Max(AmplitudeFloor, value) / reference)).ToArray()).ToArray();
        double highest = decibels.Max(row => row.Max());
        foreach (double[] row in decibels)
        {
            for (int frame = 0; frame < row.Length; frame++)
            {
                row[frame] = Math.Max(row[frame], highest - TopDecibels);
            }
        }

        return decibels;
    }

    // A pitch is a peak of its column (not the shoulder of a neighbour) that is loud and rose; overtones of a kept peak go.
    // The columns before and after the start are given per bin.
    private static List<int> FindPeaks(double[][] decibels, int[] before, int[] after)
    {
        var peaks = new List<int>();
        for (int bin = 1; bin < decibels.Length - 1; bin++)
        {
            int column = after[bin];
            double level = decibels[bin][column];
            bool isPeak = level >= decibels[bin - 1][column] && level >= decibels[bin + 1][column];
            if (isPeak && level > LoudDecibels && level - decibels[bin][before[bin]] > JumpDecibels)
            {
                peaks.Add(bin);
            }
        }

        return DropOvertones(peaks, decibels, after);
    }

    // Leaves out a peak 12, 19 or 24 bins above a kept peak that is about as loud (octave, twelfth, double octave).
    private static List<int> DropOvertones(List<int> peaks, double[][] decibels, int[] after)
    {
        var kept = new List<int>();
        foreach (int bin in peaks)
        {
            bool isOvertone = kept.Any(lower => OvertoneSteps.Contains(bin - lower) && decibels[lower][after[lower]] >= decibels[bin][after[bin]] - OvertoneToleranceDecibels);
            if (!isOvertone)
            {
                kept.Add(bin);
            }
        }

        return kept;
    }

    private static FoundNote MakeNote(double start, double end, int pitch) =>
        new(pitch, start, end, Sure: true, HeardAsPitch: pitch, AfterBend: false);
}
