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
    private const double JumpDecibels = 6; // the rise from 2 frames before the start to 3 frames after it
    private const int FramesBefore = 2;
    private const int FramesAfter = 3;
    private const double OvertoneToleranceDecibels = 3;
    private static readonly int[] OvertoneSteps = [12, 19, 24];

    /// <summary>The notes of a mono signal.</summary>
    public static IReadOnlyList<FoundNote> Transcribe(float[] samples, int sampleRate, CancellationToken cancellation = default)
    {
        double[][] decibels = ToDecibels(Cqt.Magnitudes(samples, sampleRate, HopLength, PitchRange.MidiToHertz(LowestMidi), BinCount, BinsPerOctave, cancellation));
        double endSeconds = (double)samples.Length / sampleRate;
        var notes = new List<FoundNote>();
        var openNotes = new Dictionary<int, double>(); // bin -> start seconds
        foreach (int onsetFrame in OnsetDetector.FindOnsetFrames(samples, sampleRate, cancellation))
        {
            cancellation.ThrowIfCancellationRequested();
            double start = (double)(onsetFrame * OnsetDetector.HopLength) / sampleRate;
            int frame = FrameOf(start, sampleRate);
            int after = Math.Min(decibels[0].Length - 1, frame + FramesAfter);
            List<int> peaks = FindPeaks(decibels, after, Math.Max(0, frame - FramesBefore));
            foreach (int bin in openNotes.Keys.ToList())
            {
                if (decibels[bin][after] <= LoudDecibels || peaks.Contains(bin))
                {
                    notes.Add(MakeNote(openNotes[bin], start, bin));
                    openNotes.Remove(bin);
                }
            }

            foreach (int bin in peaks)
            {
                openNotes[bin] = start;
            }
        }

        notes.AddRange(openNotes.Select(open => MakeNote(open.Value, endSeconds, open.Key)));
        return notes.Where(note => note.EndSeconds - note.StartSeconds >= NoteCutter.MinNoteSeconds).OrderBy(note => note.StartSeconds).ToList();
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

    // A pitch is a peak of the column (not the shoulder of a neighbour) that is loud and rose; overtones of a kept peak go.
    private static List<int> FindPeaks(double[][] decibels, int after, int before)
    {
        var peaks = new List<int>();
        for (int bin = 1; bin < decibels.Length - 1; bin++)
        {
            double level = decibels[bin][after];
            bool isPeak = level >= decibels[bin - 1][after] && level >= decibels[bin + 1][after];
            if (isPeak && level > LoudDecibels && level - decibels[bin][before] > JumpDecibels)
            {
                peaks.Add(bin);
            }
        }

        return DropOvertones(peaks, decibels, after);
    }

    // Leaves out a peak 12, 19 or 24 bins above a kept peak that is about as loud (octave, twelfth, double octave).
    private static List<int> DropOvertones(List<int> peaks, double[][] decibels, int frame)
    {
        var kept = new List<int>();
        foreach (int bin in peaks)
        {
            bool isOvertone = kept.Any(lower => OvertoneSteps.Contains(bin - lower) && decibels[lower][frame] >= decibels[bin][frame] - OvertoneToleranceDecibels);
            if (!isOvertone)
            {
                kept.Add(bin);
            }
        }

        return kept;
    }

    private static FoundNote MakeNote(double start, double end, int bin)
    {
        int pitch = LowestMidi + bin;
        return new FoundNote(pitch, start, end, Sure: true, HeardAsPitch: pitch, AfterBend: false);
    }
}
