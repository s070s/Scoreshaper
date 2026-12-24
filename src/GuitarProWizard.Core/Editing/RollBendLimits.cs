using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The bend limit of each track: how far the piano roll's pitch curves may go up and down from a note's own pitch. A Guitar Pro file has no place
/// for it, so it is remembered by track name in the settings; a track without one has the guitar's limit (2 semitones up, 1 down).
/// </summary>
public static class RollBendLimits
{
    /// <summary>The largest limit, up or down, in semitones.</summary>
    public const int MostSemitones = 12;

    public const int MostTracks = 200;

    /// <summary>The semitones a limit can be set to: 0 to 12.</summary>
    public static IReadOnlyList<int> Choices { get; } = [.. Enumerable.Range(0, MostSemitones + 1)];

    /// <summary>The limit the roll's curve tools (Ramp note, Tension curve) use for a track name. The App points it at the remembered limits.</summary>
    public static Func<string, RollCurveLimit> OfTrack { get; set; } = _ => RollCurveLimit.Guitar;

    /// <summary>The remembered limit of the track name, or the guitar's limit when it has none; a value edited by hand outside 0 to 12 is brought inside.</summary>
    public static RollCurveLimit For(EditorSettings editor, string trackName)
    {
        var remembered = editor.RollBendLimits.LastOrDefault(entry => IsSame(entry.TrackName, trackName));
        return remembered is null ? RollCurveLimit.Guitar : new RollCurveLimit(Bounded(remembered.UpSemitones), Bounded(remembered.DownSemitones));
    }

    /// <summary>Remembers the limit of the track name as the newest memory; the guitar's limit is the default, so it is not written down.</summary>
    public static void Remember(EditorSettings editor, string trackName, RollCurveLimit limit)
    {
        editor.RollBendLimits.RemoveAll(entry => IsSame(entry.TrackName, trackName));
        var bounded = new RollCurveLimit(Bounded(limit.UpSemitones), Bounded(limit.DownSemitones));
        if (bounded == RollCurveLimit.Guitar)
        {
            return;
        }

        editor.RollBendLimits.Add(new TrackBendLimitEntry { TrackName = trackName.Trim(), UpSemitones = bounded.UpSemitones, DownSemitones = bounded.DownSemitones });
        if (editor.RollBendLimits.Count > MostTracks)
        {
            editor.RollBendLimits.RemoveRange(0, editor.RollBendLimits.Count - MostTracks);
        }
    }

    /// <summary>The limit of the track the roll edits (the active track), for the curve tools.</summary>
    internal static RollCurveLimit OfActiveTrack(EditorScreen screen)
    {
        var tracks = screen.Score.Tracks;
        int track = screen.ActiveTrack;
        return track >= 0 && track < tracks.Count ? OfTrack(tracks[track].Name) : RollCurveLimit.Guitar;
    }

    private static int Bounded(int semitones) => Math.Clamp(semitones, 0, MostSemitones);

    // "Guitar" and "guitar " are the same track name.
    private static bool IsSame(string written, string trackName) => TrackNameText.IsSame(written.Trim(), trackName.Trim());
}
