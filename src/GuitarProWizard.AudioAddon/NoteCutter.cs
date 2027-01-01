// Follows the research's pitch_track_to_notes and pyin_notes in research/audio/transcribe.py: a note starts where voicing
// starts, where the voiced pitch, rounded to a semitone, changes, or at a detected note start (onset).
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>Cuts a pitch track into notes.</summary>
public static class NoteCutter
{
    /// <summary>The shortest note kept, in seconds (a 16th at 140 BPM is 0.107 s).</summary>
    public const double MinNoteSeconds = 0.058;

    /// <summary>
    /// A piece is a note only when the finder is this sure of a tone in one of its frames. A moment of hiss gives its best bad match a chance a hair above
    /// 0.01; real notes, soft ones in hiss too, reach 0.2 and more.
    /// </summary>
    public const double MinVoicedChance = 0.02;

    /// <summary>The research ran pYIN with a hop of 256 samples (11.6 ms at 22,050 Hz), half of librosa's default.</summary>
    public const int HopLength = 256;

    private const double ConcertA4Hertz = 440;
    private const int ConcertA4Midi = 69;
    private const int SemitonesPerOctave = 12;
    private const int NoPitch = -1;

    // A glide (a bend or slide) moves the pitch gradually from the old note's pitch to the new one, so several voiced frames
    // lie clearly between the two pitches. A clean jump (hammer-on, a singer's step) shows one or two such frames at most,
    // from the 2048-sample pYIN frame that sees both tones. A whole tone over 0.3 s has about 0.5 semitone between the two
    // margins, which is 8 frames of 11.6 ms; 4 frames (46 ms) is above a jump and below that glide.
    private const int MinGlideFrames = 4;

    // A slide goes through the half steps in pieces too short for notes, so the piece right before the new note is only one
    // step away. Against the last note itself, clean jumps give at most 5 frames in between and quick slides 8 to 15.
    private const int MinSlideFrames = 7;

    // "Clearly between" = further than this many semitones from both notes' pitches; the pitch of a held note wobbles by less.
    private const double GlideMarginSemitones = 0.25;

    // The pitch search hears a note up to half a pitch frame (4 frames) before it starts, and the onset finder reports the start
    // up to 2 frames late: an onset this soon after a note began out of silence is that note's own start.
    private const int MaxOwnOnsetFrames = 6;

    // The onset finder can report nothing before this frame of the pitch track (0.070 s).
    private const int FirstPossibleOnsetFrame = 6;

    // A run of frames with the same rounded pitch; the end frame is the first frame after the run.
    private readonly record struct Segment(int Pitch, int StartFrame, int EndFrame);

    /// <summary>Finds the notes of a mono signal: pitch candidates, the Viterbi path, the onsets, then the cut.</summary>
    public static IReadOnlyList<FoundNote> Transcribe(float[] samples, int sampleRate, PitchRange range, CancellationToken cancellation = default)
    {
        PyinCandidates candidates = Pyin.FindCandidates(samples, sampleRate, range, HopLength, cancellation);
        PitchTrack track = PyinViterbi.Track(candidates, cancellation);
        return Cut(track, OnsetFrames(samples, sampleRate, cancellation));
    }

    /// <summary>
    /// The notes of the track, split also at <paramref name="onsetFrames"/> (frames of the track). A note of another pitch that
    /// starts in the frame where the one before it ended (no unvoiced frame between, even when a too short piece lies
    /// between them) is marked <see cref="FoundNote.AfterBend"/> when the pitch glided into it: at least
    /// <see cref="MinGlideFrames"/> voiced frames around the boundary lie clearly between the two pitches, or at least
    /// <see cref="MinSlideFrames"/> between the pitches of the new piece and of the last piece that became a note.
    /// </summary>
    public static IReadOnlyList<FoundNote> Cut(PitchTrack track, IReadOnlyCollection<int> onsetFrames)
    {
        var notes = new List<FoundNote>();
        Segment? before = null;
        // The last piece that became a note, as long as the pieces since then follow each other without a gap.
        Segment? lastNote = null;
        foreach (Segment segment in FindSegments(track, onsetFrames.ToHashSet()))
        {
            bool touches = before != null && before.Value.EndFrame == segment.StartFrame;
            // The real middle pitches, so a guitar that is out of tune makes no slide either.
            bool glided = touches && before!.Value.Pitch != segment.Pitch
                && CountFramesBetween(track, segment.StartFrame, MiddlePitch(track, before.Value), MiddlePitch(track, segment)) >= MinGlideFrames;
            lastNote = touches ? lastNote : null;
            bool slid = lastNote != null && SlidFrom(track, lastNote.Value, segment);
            before = segment;

            // The research ends the last note at the time of the last frame.
            double start = track.FrameToSeconds(segment.StartFrame);
            double end = track.FrameToSeconds(Math.Min(segment.EndFrame, track.FrameCount - 1));
            // The whole piece is judged, not single frames, so a real note is not cut into parts.
            if (end - start >= MinNoteSeconds && HoldsATone(track, segment))
            {
                notes.Add(new FoundNote(segment.Pitch, start, end, Sure: true, HeardAsPitch: segment.Pitch, AfterBend: glided || slid));
                lastNote = segment;
            }
        }

        return notes;
    }

    // The real middle pitches, not the rounded ones, so a guitar that is out of tune or a vibrato makes no slide.
    private static bool SlidFrom(PitchTrack track, Segment from, Segment to)
    {
        if (from.Pitch == to.Pitch)
        {
            return false;
        }

        // The new piece may start after the slide has arrived (an attack cuts it in two, or the guitar is out of tune), so the
        // frames are counted from where the arrival began.
        double target = MiddlePitch(track, to);
        int arrival = to.StartFrame;
        while (arrival > from.StartFrame && IsBetween(track, arrival - 1, target - GlideMarginSemitones, target + GlideMarginSemitones))
        {
            arrival--;
        }

        return CountFramesBetween(track, arrival, MiddlePitch(track, from), target) >= MinSlideFrames;
    }

    private static double MiddlePitch(PitchTrack track, Segment segment) => OnsetDetector.Median(
        [.. Enumerable.Range(segment.StartFrame, segment.EndFrame - segment.StartFrame).Select(frame => FractionalMidi(track, frame))]);

    private static bool HoldsATone(PitchTrack track, Segment segment) =>
        track.VoicedChance.Take(segment.StartFrame..segment.EndFrame).Any(chance => chance >= MinVoicedChance);

    // The track frame of each onset: the first frame at or after its time (numpy.searchsorted), found in whole samples.
    private static List<int> OnsetFrames(float[] samples, int sampleRate, CancellationToken cancellation)
    {
        return OnsetDetector.FindOnsetFrames(samples, sampleRate, cancellation)
            .Select(onset => ((onset * OnsetDetector.HopLength) + HopLength - 1) / HopLength)
            .ToList();
    }

    private static List<Segment> FindSegments(PitchTrack track, HashSet<int> onsetFrames)
    {
        var segments = new List<Segment>();
        int startFrame = 0;
        int pitch = NoPitch;
        // True while the onset of a note that began out of silence may still come.
        bool awaitsOwnOnset = false;
        for (int frame = 0; frame < track.FrameCount; frame++)
        {
            int rounded = RoundedMidi(track, frame);
            if (rounded == pitch && !onsetFrames.Contains(frame))
            {
                continue;
            }

            if (rounded == pitch && awaitsOwnOnset && frame - startFrame <= MaxOwnOnsetFrames)
            {
                startFrame = OwnStartFrame(startFrame, frame);
                awaitsOwnOnset = false;
                continue;
            }

            // A piece too short to be a note (the attack heard as another pitch) is not one that the next note follows.
            bool isTooShort = track.FrameToSeconds(frame) - track.FrameToSeconds(startFrame) < MinNoteSeconds;
            awaitsOwnOnset = pitch == NoPitch || (awaitsOwnOnset && isTooShort);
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

    // Where the note starts, from the frame its pitch was first heard in and the frame of its onset. A note heard before the first
    // possible onset whose onset is exactly there may have started well before it, so the middle of the two is taken.
    private static int OwnStartFrame(int heardFrame, int onsetFrame) =>
        heardFrame < FirstPossibleOnsetFrame && onsetFrame == FirstPossibleOnsetFrame ? (heardFrame + onsetFrame) / 2 : onsetFrame;

    // The voiced frames in a row, going back from the frame before the boundary and forward from the boundary frame, whose
    // pitch is clearly between the two note pitches.
    private static int CountFramesBetween(PitchTrack track, int boundaryFrame, double fromPitch, double toPitch)
    {
        double low = Math.Min(fromPitch, toPitch) + GlideMarginSemitones;
        double high = Math.Max(fromPitch, toPitch) - GlideMarginSemitones;
        int count = 0;
        for (int frame = boundaryFrame - 1; frame >= 0 && IsBetween(track, frame, low, high); frame--)
        {
            count++;
        }

        for (int frame = boundaryFrame; frame < track.FrameCount && IsBetween(track, frame, low, high); frame++)
        {
            count++;
        }

        return count;
    }

    private static bool IsBetween(PitchTrack track, int frame, double low, double high)
    {
        if (!track.Voiced[frame])
        {
            return false;
        }

        double midi = FractionalMidi(track, frame);
        return midi > low && midi < high;
    }

    private static int RoundedMidi(PitchTrack track, int frame)
    {
        if (!track.Voiced[frame])
        {
            return NoPitch;
        }

        return (int)Math.Round(FractionalMidi(track, frame), MidpointRounding.ToEven);
    }

    private static double FractionalMidi(PitchTrack track, int frame)
    {
        return ConcertA4Midi + (SemitonesPerOctave * Math.Log2(track.Hertz[frame] / ConcertA4Hertz));
    }
}
