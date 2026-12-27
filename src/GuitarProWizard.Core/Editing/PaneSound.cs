using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What the Fretboard pane's Hear button plays: a scale up one octave, one note after the other, with the sound of the track under the cursor (the preview path of the Sound list,
/// <see cref="EditorPlayback"/>). The scale starts on its root at the bottom of the track's strings (the lowest open string or the first root above it), and on a track without
/// strings on the octave of middle C. A scale with a note the strings cannot play is not played at all: the pane says so in a plain sentence.
/// </summary>
public static class PaneSound
{
    /// <summary>An eighth note, in the 480-ticks-a-quarter-note of <see cref="EditorPlayback.PreviewRunMidi"/>.</summary>
    private const int NoteTicks = 240;

    private const int MiddleC = 60;

    /// <summary>The pitches of the scale from its root up to the root an octave above, or null with the sentence of why not in <paramref name="problem"/>.</summary>
    public static IReadOnlyList<int>? ScalePitches(Fretboard? board, ScaleChoice choice, out string problem)
    {
        int lowest = board is null ? MiddleC : board.LowestOpenPitch;
        int rootPitch = lowest + KeyNames.Modulo(choice.Root - lowest, MusicLimits.SemitonesPerOctave);
        var pitches = new List<int>(choice.Scale.Intervals.Select(step => rootPitch + step))
        {
            rootPitch + MusicLimits.SemitonesPerOctave,
        };

        var unplayable = pitches.Where(pitch => pitch > MusicLimits.HighestMidiNumber || (board is not null && board.SpotsFor(pitch).Count == 0)).ToList();
        problem = unplayable.Count == 0 ? "" : $"This track cannot play the note {NoteNames.ToName(unplayable[0])}, so the scale is not played.";
        return unplayable.Count == 0 ? pitches : null;
    }

    /// <summary>The short MIDI of the scale on the track's sound; null when a pitch is no MIDI key.</summary>
    public static byte[]? ScaleMidi(Track track, IReadOnlyList<int> pitches) => EditorPlayback.PreviewRunMidi(track, pitches, NoteTicks, NoteTicks, TrackLevels.Of(track));
}
