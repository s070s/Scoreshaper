using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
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
    /// <summary>Snare, kick, closed hi-hat, crash and ride: the drums of nearly every beat, in the order a click prefers them.</summary>
    private static readonly int[] MainDrumIds = [38, 40, 36, 35, 42, 49, 51];

    // The names of the two lists the Remap pitches window gets the kit in.
    private const string KitNamesKey = "drumNames";
    private const string KitSoundsKey = "drumSounds";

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

        var main = MainDrums.Of(staff.Track);
        int?[] seconds = [main.SecondKickSound, main.SecondSnareSound];
        var list = staff.Track.PercussionArticulations;
        if (list.Count == 0)
        {
            var plain = EuclidTool.DrumSounds.Select(entry => new DrumPiece(entry.Words, main.SoundFor(entry.Sound))).ToList();
            var extra = seconds.OfType<int>().Where(sound => plain.TrueForAll(piece => piece.Sound != sound)).Select(sound => new DrumPiece(RollDrumRows.NameOf(sound), sound));
            return [.. plain.Concat(extra)];
        }

        // The main snare and kick come first, so that they stand for their number when another drum plays it too.
        var listed = list.OrderByDescending(drum => (int)drum.Id == main.Snare || (int)drum.Id == main.Kick)
            .Select(drum => (Piece: new DrumPiece(KitMap.NameOf(drum, list), (int)drum.OutputMidiNumber), IsNamedByUser: KitMap.IsTypedName(drum, list), HasOwnWord: KitMap.IsTypedName(drum)))
            .ToList().DistinctBy(entry => entry.Piece.Sound).ToList();
        var standard = StandardPieces(listed, main);
        var standardSounds = standard.Select(piece => piece.Sound).ToList();
        // alphaTab's own list holds 51 drums that the pane never showed; a drum outside the standard kit is a piece of the pane only when a Kit map or a
        // Guitar Pro file named it, or when it is the track's second snare or kick.
        var added = list.Select(drum => (int)drum.OutputMidiNumber).Distinct()
            .Select(sound => listed.Find(entry => entry.Piece.Sound == sound))
            .Where(entry => !standardSounds.Contains(entry.Piece.Sound) && (entry.IsNamedByUser || seconds.Contains(entry.Piece.Sound)));
        return [.. standard.Concat(added.Select(entry => entry.Piece))];
    }

    /// <summary>The standard kit's pieces the track has; its snare and kick have the numbers of the track's main ones and keep the standard words.</summary>
    private static List<DrumPiece> StandardPieces(List<(DrumPiece Piece, bool IsNamedByUser, bool HasOwnWord)> listed, MainDrums.Answer main)
    {
        var pieces = new List<DrumPiece>();
        foreach (var (words, sound) in EuclidTool.DrumSounds)
        {
            int wanted = main.SoundFor(sound);
            foreach (var entry in listed.Where(entry => entry.Piece.Sound == wanted))
            {
                bool takesStandardWords = wanted != sound && !entry.HasOwnWord;
                pieces.Add(takesStandardWords ? entry.Piece with { Name = words } : entry.Piece);
            }
        }

        return pieces;
    }

    /// <summary>The words of a drum sound in this track: the name its Kit map gives it, else <see cref="NameOf(int)"/>.</summary>
    public static string NameOf(Staff staff, int sound) =>
        staff.Track.PercussionArticulations.Where(drum => (int)drum.OutputMidiNumber == sound)
            .Select(drum => KitMap.NameOf(drum, staff.Track.PercussionArticulations)).FirstOrDefault() ?? NameOf(sound);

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
        // A snare or kick the Kit map gave the number of its twin: the one the track uses is meant.
        var sameNumber = drums.Where(drum => (int)drum.OutputMidiNumber == sound).Select(drum => (int)drum.Id).ToList();
        if (MainDrums.HasPair(sameNumber))
        {
            var main = MainDrums.Of(staff.Track);
            int mainId = MainDrums.IsSnareId(sameNumber.Find(id => id == main.Snare)) ? main.Snare : main.Kick;
            return drums.FindIndex(drum => (int)drum.OutputMidiNumber == sound && (int)drum.Id == mainId);
        }

        int plain = drums.FindIndex(articulation => (int)articulation.OutputMidiNumber == sound && (int)articulation.Id == sound);
        return plain >= 0 ? plain : drums.FindIndex(articulation => (int)articulation.OutputMidiNumber == sound);
    }

    /// <summary>The drum the cursor chooses on the staff: the sound when the kit has it, else the kit's first drum (the sound itself on a track without kit pieces).</summary>
    public static int ChosenSound(Staff staff, int sound)
    {
        var pieces = PiecesOf(staff);
        if (pieces.Count == 0 || pieces.Any(piece => piece.Sound == sound))
        {
            return sound;
        }

        // The snare or kick under its other number is still the snare or kick.
        int main = MainDrums.Of(staff.Track).SoundFor(sound);
        return pieces.Any(piece => piece.Sound == main) ? main : pieces[0].Sound;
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

    /// <summary>
    /// The kit piece drawn nearest to this place on the drum staff (half spaces below the top line); null when the kit has none. Several drums share a place
    /// (side stick, snare, hand clap): a main drum is meant then, else the first of the pane.
    /// </summary>
    public static int? SoundAt(Staff staff, int halfSpaces) =>
        PiecesOf(staff).Where(piece => StaffLineOf(staff, piece.Sound) is not null)
            .OrderBy(piece => Math.Abs(StaffLineOf(staff, piece.Sound)!.Value - halfSpaces))
            .ThenBy(piece => MainDrumRank(staff, piece.Sound))
            .FirstOrDefault()?.Sound;

    /// <summary>The place of the drum among the main drums, by its id in the track's list (the Kit map may have given it another number); last for any other.</summary>
    private static int MainDrumRank(Staff staff, int sound)
    {
        var list = staff.Track.PercussionArticulations;
        int id = list.Count == 0 ? sound : (int)list[IndexOf(staff, sound)].Id;
        int rank = Array.IndexOf(MainDrumIds, id);
        return rank < 0 ? MainDrumIds.Length : rank;
    }

    /// <summary>The words of a drum sound: the common kit's ("Snare"), else the General MIDI name, else "Drum 31".</summary>
    public static string NameOf(int sound) =>
        EuclidTool.DrumSounds.Where(entry => entry.Sound == sound).Select(entry => entry.Words).FirstOrDefault()
            ?? RollDrumRows.GeneralMidiNames.GetValueOrDefault(sound) ?? $"Drum {sound}";

    /// <summary>The words of the drum choices of a tool: each drum's name, with its number behind a name that two of the drums share.</summary>
    public static IReadOnlyList<string> ChoiceWords(IReadOnlyList<DrumPiece> pieces) =>
        [.. pieces.Select(piece => pieces.Count(other => other.Name.Equals(piece.Name, StringComparison.OrdinalIgnoreCase)) > 1 ? $"{piece.Name} ({piece.Sound})" : piece.Name)];

    /// <summary>The drum that <see cref="ChoiceWords"/> lists with these words, or null: two drums can have one name, so a list is read by its words.</summary>
    public static DrumPiece? PieceOfWords(IReadOnlyList<DrumPiece> pieces, string words) =>
        pieces.Zip(ChoiceWords(pieces)).Where(pair => pair.Second == words).Select(pair => pair.First).FirstOrDefault();

    /// <summary>The words <see cref="ChoiceWords"/> has for the drum of this sound, "" when the list has no such drum.</summary>
    public static string ChoiceWordOf(IReadOnlyList<DrumPiece> pieces, int sound) =>
        pieces.Zip(ChoiceWords(pieces)).Where(pair => pair.First.Sound == sound).Select(pair => pair.Second).FirstOrDefault() ?? "";

    /// <summary>
    /// The drums a "becomes" box of Remap pitches offers for the drum <paramref name="sound"/>: the kit's (the common kit's when none is given), and the
    /// drum itself when they lack its number. Their names are the unique words of <see cref="ChoiceWords"/>, so a chosen word names one drum.
    /// </summary>
    public static List<DrumPiece> BecomesChoices(IReadOnlyList<DrumPiece> kit, int sound)
    {
        var offered = kit.Count > 0 ? kit.ToList() : [.. EuclidTool.DrumSounds.Select(entry => new DrumPiece(entry.Words, entry.Sound))];
        if (offered.TrueForAll(piece => piece.Sound != sound))
        {
            offered.Add(new DrumPiece(NameOf(sound), sound));
        }

        var words = ChoiceWords(offered);
        return [.. offered.Select((piece, place) => piece with { Name = words[place] })];
    }

    /// <summary>The kit of the cursor's track, handed to the Remap pitches window as texts (<see cref="PiecesIn"/> reads them).</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> RemapChoices(EditorScreen screen)
    {
        var pieces = PiecesOf(screen.Cursor.CurrentStaff);
        return new Dictionary<string, IReadOnlyList<string>>
        {
            [KitNamesKey] = [.. pieces.Select(piece => piece.Name)],
            [KitSoundsKey] = [.. pieces.Select(piece => piece.Sound.ToString(CultureInfo.InvariantCulture))],
        };
    }

    /// <summary>The kit <see cref="RemapChoices"/> handed over; none when the window got none.</summary>
    public static List<DrumPiece> PiecesIn(IReadOnlyDictionary<string, IReadOnlyList<string>> choices) =>
        choices.TryGetValue(KitNamesKey, out var names) && choices.TryGetValue(KitSoundsKey, out var sounds)
            ? [.. names.Zip(sounds, (name, sound) => new DrumPiece(name, int.Parse(sound, CultureInfo.InvariantCulture)))]
            : [];
}
