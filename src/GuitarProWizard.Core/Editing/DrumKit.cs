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
    /// <summary>
    /// The kit pieces of the staff that a click can enter: the standard kit's pieces the track has, in the order of the standard kit (Kick first), then the pieces
    /// the Kit map or the file added, in list order; each with the name the Kit map gives it. None for a staff that is not a drum staff.
    /// </summary>
    public static IReadOnlyList<DrumPiece> PiecesOf(Staff staff)
    {
        if (!staff.IsPercussion)
        {
            return [];
        }

        var list = staff.Track.PercussionArticulations;
        if (list.Count == 0)
        {
            return [.. EuclidTool.DrumSounds.Select(entry => new DrumPiece(entry.Words, entry.Sound))];
        }

        var listed = list.Select(drum => (Piece: new DrumPiece(KitMap.NameOf(drum), (int)drum.OutputMidiNumber), IsNamedByUser: KitMap.IsTypedName(drum))).DistinctBy(entry => entry.Piece.Sound).ToList();
        var standardSounds = EuclidTool.DrumSounds.Select(entry => entry.Sound).ToList();
        var standard = listed.Where(entry => standardSounds.Contains(entry.Piece.Sound)).OrderBy(entry => standardSounds.IndexOf(entry.Piece.Sound));
        // alphaTab's own list holds 51 drums that the pane never showed; a drum outside the standard kit is a piece of the pane only when a Kit map or a Guitar Pro file named it.
        var added = listed.Where(entry => !standardSounds.Contains(entry.Piece.Sound) && entry.IsNamedByUser);
        return [.. standard.Concat(added).Select(entry => entry.Piece)];
    }

    /// <summary>The words of a drum sound in this track: the name its Kit map gives it, else <see cref="NameOf(int)"/>.</summary>
    public static string NameOf(Staff staff, int sound) =>
        staff.Track.PercussionArticulations.Where(drum => (int)drum.OutputMidiNumber == sound).Select(KitMap.NameOf).FirstOrDefault() ?? NameOf(sound);

    /// <summary>What a note of the track stores for a drum sound: its place in the track's drum list, the sound number itself when the track has no list, or -1 when the list has no such drum.</summary>
    public static int IndexOf(Staff staff, int sound)
    {
        var list = staff.Track.PercussionArticulations;
        if (list.Count == 0)
        {
            return sound;
        }

        // Guitar Pro's list holds several drums that play one number (half-open hi-hat 92 and open hi-hat 46 both play 46): the drum with that id is the plain one.
        var drums = list.ToList();
        int plain = drums.FindIndex(articulation => (int)articulation.OutputMidiNumber == sound && (int)articulation.Id == sound);
        return plain >= 0 ? plain : drums.FindIndex(articulation => (int)articulation.OutputMidiNumber == sound);
    }

    /// <summary>The drum the cursor chooses on the staff: the sound when the kit has it, else the kit's first drum (the sound itself on a track without kit pieces).</summary>
    public static int ChosenSound(Staff staff, int sound)
    {
        var pieces = PiecesOf(staff);
        return pieces.Count == 0 || pieces.Any(piece => piece.Sound == sound) ? sound : pieces[0].Sound;
    }

    /// <summary>
    /// The drum <paramref name="steps"/> places after (or before, when negative) the sound; stays at the first and the last. The drums are the kit pieces,
    /// then the drums <paramref name="beat"/> plays that are no piece, by their number.
    /// </summary>
    public static int StepFrom(Staff staff, int sound, int steps, Beat? beat = null)
    {
        var sounds = PiecesOf(staff).Select(piece => piece.Sound).ToList();
        if (sounds.Count == 0)
        {
            return sound;
        }

        var hits = beat?.Notes.Select(MusicReader.SoundingPitch) ?? [];
        sounds.AddRange(hits.Except(sounds).Order().ToList());
        int index = sounds.IndexOf(sound);
        return sounds[Math.Clamp(index < 0 ? 0 : index + steps, 0, sounds.Count - 1)];
    }

    /// <summary>The place of the drum on the drum staff, in half spaces below the top line; null when the track has no drum list.</summary>
    public static int? StaffLineOf(Staff staff, int sound)
    {
        int index = IndexOf(staff, sound);
        var list = staff.Track.PercussionArticulations;
        return list.Count == 0 || index < 0 ? null : (int)list[index].StaffLine;
    }

    /// <summary>The kit piece drawn nearest to this place on the drum staff (half spaces below the top line); null when the kit has none.</summary>
    public static int? SoundAt(Staff staff, int halfSpaces) =>
        PiecesOf(staff).Where(piece => StaffLineOf(staff, piece.Sound) is not null)
            .MinBy(piece => Math.Abs(StaffLineOf(staff, piece.Sound)!.Value - halfSpaces))?.Sound;

    /// <summary>The words of a drum sound ("Snare"), or "Drum 31" for a sound outside the common kit.</summary>
    public static string NameOf(int sound) =>
        EuclidTool.DrumSounds.Where(entry => entry.Sound == sound).Select(entry => entry.Words).FirstOrDefault() ?? $"Drum {sound}";
}
