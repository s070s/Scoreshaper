using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>A drum of the kit: its words and its drum sound number (General MIDI).</summary>
public sealed record DrumPiece(string Name, int Sound);

/// <summary>
/// The drums of a drum track as the pane lists them: the common kit pieces (the ones the generator tools offer) that the track's own drum list has.
/// A drum note stores an index into the track's drum list, or the sound number itself when the track has no list (see <see cref="MusicReader.SoundingPitch"/>),
/// so a sound is turned into that number here before a note is written.
/// </summary>
public static class DrumKit
{
    /// <summary>The kit pieces of the staff that a click can enter, in the order of the standard kit (Kick first). None for a staff that is not a drum staff.</summary>
    public static IReadOnlyList<DrumPiece> PiecesOf(Staff staff) =>
        !staff.IsPercussion ? [] : [.. EuclidTool.DrumSounds.Where(entry => IndexOf(staff, entry.Sound) >= 0).Select(entry => new DrumPiece(entry.Words, entry.Sound))];

    /// <summary>What a note of the track stores for a drum sound: its place in the track's drum list, the sound number itself when the track has no list, or -1 when the list has no such drum.</summary>
    public static int IndexOf(Staff staff, int sound)
    {
        var list = staff.Track.PercussionArticulations;
        return list.Count == 0 ? sound : list.ToList().FindIndex(articulation => (int)articulation.OutputMidiNumber == sound);
    }

    /// <summary>The words of a drum sound ("Snare"), or "Drum 31" for a sound outside the common kit.</summary>
    public static string NameOf(int sound) =>
        EuclidTool.DrumSounds.Where(entry => entry.Sound == sound).Select(entry => entry.Words).FirstOrDefault() ?? $"Drum {sound}";
}
