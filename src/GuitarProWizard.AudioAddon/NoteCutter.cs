// Follows the research's pitch_track_to_notes and pyin_notes in research/audio/transcribe.py: a note starts where voicing
// starts, where the voiced pitch, rounded to a semitone, changes, or at a detected note start (onset).
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>Cuts a pitch track into notes.</summary>
public static class NoteCutter
{
    /// <summary>The shortest note kept, in seconds (a 16th at 140 BPM is 0.107 s).</summary>
    public const double MinNoteSeconds = 0.058;

    /// <summary>The research ran pYIN with a hop of 256 samples (11.6 ms at 22,050 Hz), half of librosa's default.</summary>
    public const int HopLength = 256;

    private const double ConcertA4Hertz = 440;
    private const int ConcertA4Midi = 69;
    private const int SemitonesPerOctave = 12;
    private const int NoPitch = -1;

    // A run of frames with the same rounded pitch; the end frame is the first frame after the run.
    private readonly record struct Segment(int Pitch, int StartFrame, int EndFrame);

    /// <summary>Finds the notes of a mono signal: pitch candidates, the Viterbi path, the onsets, then the cut.</summary>
    public static IReadOnlyList<FoundNote> Transcribe(float[] samples, int sampleRate, PitchRange range)
    {
        PyinCandidates candidates = Pyin.FindCandidates(samples, sampleRate, range, HopLength);
        return Cut(PyinViterbi.Track(candidates), OnsetFrames(samples, sampleRate));
    }

    /// <summary>
    /// The notes of the track, split also at <paramref name="onsetFrames"/> (frames of the track). A note of another pitch that
    /// starts in the frame where the one before it ended (no unvoiced frame between, even when a too short piece lies
    /// between them) is marked <see cref="FoundNote.AfterBend"/>: the pitch glided into it.
    /// </summary>
    public static IReadOnlyList<FoundNote> Cut(PitchTrack track, IReadOnlyCollection<int> onsetFrames)
    {
        var notes = new List<FoundNote>();
        Segment? before = null;
        foreach (Segment segment in FindSegments(track, onsetFrames.ToHashSet()))
        {
            bool glided = before != null && before.Value.EndFrame == segment.StartFrame && before.Value.Pitch != segment.Pitch;
            before = segment;

            // The research ends the last note at the time of the last frame.
            double start = track.FrameToSeconds(segment.StartFrame);
            double end = track.FrameToSeconds(Math.Min(segment.EndFrame, track.FrameCount - 1));
            if (end - start >= MinNoteSeconds)
            {
                notes.Add(new FoundNote(segment.Pitch, start, end, Sure: true, HeardAsPitch: segment.Pitch, AfterBend: glided));
            }
        }

        return notes;
    }

    // The track frame of each onset: the first frame at or after its time (numpy.searchsorted), found in whole samples.
    private static List<int> OnsetFrames(float[] samples, int sampleRate)
    {
        return OnsetDetector.FindOnsetFrames(samples, sampleRate)
            .Select(onset => ((onset * OnsetDetector.HopLength) + HopLength - 1) / HopLength)
            .ToList();
    }

    private static List<Segment> FindSegments(PitchTrack track, HashSet<int> onsetFrames)
    {
        var segments = new List<Segment>();
        int startFrame = 0;
        int pitch = NoPitch;
        for (int frame = 0; frame < track.FrameCount; frame++)
        {
            int rounded = RoundedMidi(track, frame);
            if (rounded == pitch && !onsetFrames.Contains(frame))
            {
                continue;
            }

            if (pitch != NoPitch)
            {
                segments.Add(new Segment(pitch, startFrame, frame));
            }

            pitch = rounded;
            startFrame = frame;
        }

        if (pitch != NoPitch)
        {
            segments.Add(new Segment(pitch, startFrame, track.FrameCount));
        }

        return segments;
    }

    private static int RoundedMidi(PitchTrack track, int frame)
    {
        if (!track.Voiced[frame])
        {
            return NoPitch;
        }

        double midi = ConcertA4Midi + (SemitonesPerOctave * Math.Log2(track.Hertz[frame] / ConcertA4Hertz));
        return (int)Math.Round(midi, MidpointRounding.ToEven);
    }
}
