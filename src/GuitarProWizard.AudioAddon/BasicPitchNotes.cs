// A C# port of Basic Pitch's note creation: spotify/basic-pitch v0.4.0, basic_pitch/note_creation.py (Apache-2.0, see the notice
// shipped with the add-on): get_infered_onsets, output_to_notes_polyphonic (onset peaks, frame energy, melodia trick) and its
// defaults in inference.predict. Pitch bends from the contour output are not used (a bent note stays an extra unsure note).
using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.AudioAddon;

/// <summary>A note Basic Pitch found. <paramref name="Amplitude"/> is the mean note strength (0 to 1), <paramref name="Velocity"/> that scaled to MIDI (1 to 127).</summary>
public sealed record BasicPitchNote(int Pitch, double StartSeconds, double EndSeconds, double Amplitude, int Velocity);

/// <summary>Makes notes from what the model said about every frame, with Basic Pitch's own rules and defaults.</summary>
public static class BasicPitchNotes
{
    /// <summary>A start must be at least this likely (Basic Pitch's default onset_threshold).</summary>
    public const float OnsetThreshold = 0.5f;

    /// <summary>A note goes on while its strength is at least this (Basic Pitch's default frame_threshold).</summary>
    public const float FrameThreshold = 0.3f;

    /// <summary>
    /// Basic Pitch's default shortest note is 127.7 ms; the research ran it with 58 ms (a 16th at 140 BPM, the same as the add-on's
    /// own <see cref="NoteCutter.MinNoteSeconds"/>) and its numbers are the gate's baseline, so this is that: 5 frames.
    /// </summary>
    public static readonly int MinNoteFrames = (int)Math.Round(NoteCutter.MinNoteSeconds * BasicPitchInput.ModelSampleRate / BasicPitchInput.FrameSamples);

    /// <summary>A note ends after this many frames in a row below the frame threshold (Basic Pitch's energy_tol).</summary>
    public const int EnergyTolerance = 11;

    private const int InferredOnsetDifferences = 2;
    private const int MaxVelocity = 127;

    /// <summary>The notes of the frames, by start time.</summary>
    public static IReadOnlyList<BasicPitchNote> Create(BasicPitchFrames frames, CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(frames);

        float[] onsets = InferOnsets(frames);
        float[] remaining = (float[])frames.Notes.Clone();
        var found = new List<(int StartFrame, int EndFrame, int Bin)>();

        foreach ((int startFrame, int bin) in OnsetPeaks(onsets, frames.FrameCount).AsEnumerable().Reverse())
        {
            cancellation.ThrowIfCancellationRequested();
            AddNoteFromOnset(frames, remaining, startFrame, bin, found);
        }

        AddMelodiaNotes(frames, remaining, found, cancellation);

        return found
            .Select(note => ToNote(frames, note.StartFrame, note.EndFrame, note.Bin))
            .OrderBy(note => note.StartSeconds)
            .ThenBy(note => note.Pitch)
            .ToList();
    }

    /// <summary>The notes as the cross-check reads them: Basic Pitch alone is never sure of a note. It does not notice bends and slides, so the notes around them are not marked for it.</summary>
    public static IReadOnlyList<FoundNote> ToFoundNotes(IReadOnlyList<BasicPitchNote> notes) =>
        notes.Select(note => new FoundNote(note.Pitch, note.StartSeconds, note.EndSeconds, Sure: false, HeardAsPitch: note.Pitch, AfterBend: false, note.Velocity)).ToList();

    // A start also shows as a sudden rise of a note's strength: the smaller of the rises over 1 and over 2 frames, scaled to the
    // loudest start the model reported, and the larger of that and the model's own start value is used (get_infered_onsets).
    private static float[] InferOnsets(BasicPitchFrames frames)
    {
        int bins = BasicPitchInput.NoteBins;
        float[] rise = new float[frames.Notes.Length];
        float largestRise = 0;
        for (int frame = InferredOnsetDifferences; frame < frames.FrameCount; frame++)
        {
            for (int bin = 0; bin < bins; bin++)
            {
                int index = (frame * bins) + bin;
                float smallest = float.MaxValue;
                for (int back = 1; back <= InferredOnsetDifferences; back++)
                {
                    smallest = Math.Min(smallest, frames.Notes[index] - frames.Notes[index - (back * bins)]);
                }

                rise[index] = Math.Max(0, smallest);
                largestRise = Math.Max(largestRise, rise[index]);
            }
        }

        float[] inferred = (float[])frames.Onsets.Clone();
        if (largestRise <= 0)
        {
            return inferred;
        }

        float largestOnset = frames.Onsets.Length == 0 ? 0 : frames.Onsets.Max();
        for (int index = 0; index < inferred.Length; index++)
        {
            inferred[index] = Math.Max(inferred[index], largestOnset * rise[index] / largestRise);
        }

        return inferred;
    }

    // Local peaks over time (strictly higher than both neighbours) that reach the onset threshold, in order of frame, then note.
    private static List<(int Frame, int Bin)> OnsetPeaks(float[] onsets, int frameCount)
    {
        int bins = BasicPitchInput.NoteBins;
        var peaks = new List<(int Frame, int Bin)>();
        for (int frame = 1; frame < frameCount - 1; frame++)
        {
            for (int bin = 0; bin < bins; bin++)
            {
                int index = (frame * bins) + bin;
                if (onsets[index] > onsets[index - bins] && onsets[index] > onsets[index + bins] && onsets[index] >= OnsetThreshold)
                {
                    peaks.Add((frame, bin));
                }
            }
        }

        return peaks;
    }

    private static void AddNoteFromOnset(BasicPitchFrames frames, float[] remaining, int startFrame, int bin, List<(int StartFrame, int EndFrame, int Bin)> found)
    {
        int bins = BasicPitchInput.NoteBins;
        if (startFrame >= frames.FrameCount - 1)
        {
            return;
        }

        // Go on while the strength stays up; it may dip for up to EnergyTolerance frames, and then the note ended where the dip began.
        int frame = startFrame + 1;
        int quietFrames = 0;
        while (frame < frames.FrameCount - 1 && quietFrames < EnergyTolerance)
        {
            quietFrames = remaining[(frame * bins) + bin] < FrameThreshold ? quietFrames + 1 : 0;
            frame++;
        }

        int endFrame = frame - quietFrames;
        if (endFrame - startFrame <= MinNoteFrames)
        {
            return;
        }

        ClearWithNeighbours(remaining, bin, startFrame, endFrame, frames.FrameCount);
        found.Add((startFrame, endFrame, bin));
    }

    // The melodia trick: strength that no start explained (a note that began without a clear start) still makes a note, from its
    // loudest frame outwards, loudest first. Ordering the cells once is the same as searching for the maximum again every time,
    // because cells are only ever set to 0.
    private static void AddMelodiaNotes(BasicPitchFrames frames, float[] remaining, List<(int StartFrame, int EndFrame, int Bin)> found, CancellationToken cancellation)
    {
        int bins = BasicPitchInput.NoteBins;
        int[] candidates = Enumerable.Range(0, remaining.Length).Where(index => remaining[index] > FrameThreshold).ToArray();
        Array.Sort(candidates, (first, second) => remaining[second] != remaining[first] ? remaining[second].CompareTo(remaining[first]) : first.CompareTo(second));

        foreach (int index in candidates)
        {
            cancellation.ThrowIfCancellationRequested();
            if (remaining[index] <= FrameThreshold)
            {
                continue;
            }

            int middleFrame = index / bins;
            int bin = index % bins;
            remaining[index] = 0;
            int endFrame = SweepEnd(frames, remaining, middleFrame, bin);
            int startFrame = SweepStart(remaining, middleFrame, bin, frames.FrameCount);
            if (endFrame - startFrame > MinNoteFrames)
            {
                found.Add((startFrame, endFrame, bin));
            }
        }
    }

    private static int SweepEnd(BasicPitchFrames frames, float[] remaining, int middleFrame, int bin)
    {
        int frame = middleFrame + 1;
        int quietFrames = 0;
        while (frame < frames.FrameCount - 1 && quietFrames < EnergyTolerance)
        {
            quietFrames = remaining[(frame * BasicPitchInput.NoteBins) + bin] < FrameThreshold ? quietFrames + 1 : 0;
            ClearWithNeighbours(remaining, bin, frame, frame + 1, frames.FrameCount);
            frame++;
        }

        return frame - 1 - quietFrames;
    }

    private static int SweepStart(float[] remaining, int middleFrame, int bin, int frameCount)
    {
        int frame = middleFrame - 1;
        int quietFrames = 0;
        while (frame > 0 && quietFrames < EnergyTolerance)
        {
            quietFrames = remaining[(frame * BasicPitchInput.NoteBins) + bin] < FrameThreshold ? quietFrames + 1 : 0;
            ClearWithNeighbours(remaining, bin, frame, frame + 1, frameCount);
            frame--;
        }

        return frame + 1 + quietFrames;
    }

    // Sets the note and the two notes beside it to 0 for the frames, so a neighbour's leaked strength does not become a note of its own.
    private static void ClearWithNeighbours(float[] remaining, int bin, int fromFrame, int toFrame, int frameCount)
    {
        int bins = BasicPitchInput.NoteBins;
        int firstBin = Math.Max(0, bin - 1);
        int lastBin = Math.Min(bins - 1, bin + 1);
        for (int frame = fromFrame; frame < Math.Min(toFrame, frameCount); frame++)
        {
            for (int clearBin = firstBin; clearBin <= lastBin; clearBin++)
            {
                remaining[(frame * bins) + clearBin] = 0;
            }
        }
    }

    private static BasicPitchNote ToNote(BasicPitchFrames frames, int startFrame, int endFrame, int bin)
    {
        float total = 0;
        for (int frame = startFrame; frame < endFrame; frame++)
        {
            total += frames.Notes[(frame * BasicPitchInput.NoteBins) + bin];
        }

        double amplitude = total / (endFrame - startFrame);
        int velocity = Math.Clamp((int)Math.Round(MaxVelocity * amplitude, MidpointRounding.ToEven), 1, MaxVelocity);
        return new BasicPitchNote(
            bin + BasicPitchInput.LowestMidi,
            BasicPitchInput.FrameToSeconds(startFrame),
            BasicPitchInput.FrameToSeconds(endFrame),
            amplitude,
            velocity);
    }
}
