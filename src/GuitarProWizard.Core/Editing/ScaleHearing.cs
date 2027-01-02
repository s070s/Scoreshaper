using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The Hear button of the My scales window: the scale up to the octave and down again from the root at or above middle C, eighth notes at 120 beats a minute.
/// A second press stops it. When the sound cannot play, <see cref="Line"/> says why.
/// </summary>
public sealed class ScaleHearing(Action<byte[]> play, Action stop)
{
    private const int MiddleC = 60;

    /// <summary>An eighth note, in the 480 ticks of a quarter note of <see cref="EditorPlayback.PreviewRunMidi"/>.</summary>
    private const int NoteTicks = 240;

    public bool IsPlaying { get; private set; }

    /// <summary>Why the scale is not heard; "" when it is.</summary>
    public string Line { get; private set; } = "";

    public string ButtonText => IsPlaying ? "Stop" : "Hear";

    public void Press(ScaleChoice choice)
    {
        Line = "";
        if (IsPlaying)
        {
            IsPlaying = false;
            stop();
            return;
        }

        // Before the call: a player without a sound device answers at once.
        IsPlaying = true;
        play(Midi(choice));
    }

    /// <summary>The player stopped by itself: at the end ("") or because it could not play, with the reason.</summary>
    public void Ended(string reason)
    {
        IsPlaying = false;
        Line = reason;
    }

    /// <summary>The pitches in the order they are heard.</summary>
    public static IReadOnlyList<int> PitchesOf(ScaleChoice choice)
    {
        int root = MiddleC + KeyNames.Modulo(choice.Root, MusicLimits.SemitonesPerOctave);
        int[] up = [.. choice.Scale.Intervals.Select(step => root + step), root + MusicLimits.SemitonesPerOctave];
        return [.. up, .. up.Reverse().Skip(1)];
    }

    private static byte[] Midi(ScaleChoice choice)
    {
        var track = new Track();
        return EditorPlayback.PreviewRunMidi(track, PitchesOf(choice), NoteTicks, NoteTicks, TrackLevels.Of(track))!;
    }
}
