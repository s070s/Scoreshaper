using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Editing;

/// <summary>The note head a drum piece is drawn with.</summary>
public enum KitHead
{
    Normal,
    X,
    CircledX,
    Diamond,
    Triangle,
}

/// <summary>
/// One piece of a drum track's kit map: its words, its MIDI number (channel 10), its place on the staff (half spaces, 0 above the top line to 12) and its note head.
/// <paramref name="Source"/> is the place of the piece in the track's drum list before the change, or <see cref="KitMap.NewPiece"/> for a piece that is added.
/// <paramref name="Id"/> is the drum's own id, which Hi-hat state and Rim shot know it by (the half-open hi-hat is 92 with the number 46); null for a piece the person
/// adds, whose id is its number.
/// </summary>
public sealed record KitPiece(string Name, int Sound, int StaffLine, KitHead Head, int Source = KitMap.NewPiece, int? Id = null)
{
    /// <summary>The id the drum of this piece has or gets.</summary>
    public int DrumId => Id ?? Sound;
}

/// <summary>
/// The kit map of a drum track: its drum list (alphaTab's InstrumentArticulation list, which Guitar Pro stores with each drum's name, number, staff line and head)
/// seen as pieces. The rules for a changed kit live here: a number belongs to one plain drum (a playing style such as the half-open hi-hat may share it), a staff line
/// is 0 to 12, and the standard kit of 18 is one call.
/// </summary>
public static class KitMap
{
    public const int NewPiece = -1;
    public const int FirstGeneralMidi = 35;
    public const int LastGeneralMidi = 81;
    public const int HighestSound = 127;
    public const int HighestStaffLine = 12;

    /// <summary>The kit map counts staff lines from 0 (the line above the staff where a crash sits); alphaTab's own number is 2 less (the top staff line is 0 there).</summary>
    private const int StaffLineOffset = 2;
    private const int UnknownStaffLine = 5;
    internal const string NoDrumList = "This track has no drum list to change.";

    /// <summary>Open and half-open hi-hat, snare and rim shot: two ways to play one drum, so they may always have one number.</summary>
    private static readonly (int Plain, int Style)[] SharedNumbers = [(46, 92), (38, 91)];

    /// <summary>The General MIDI percussion map, notes 35 to 81, in note order: the base of the kit map's number choice.</summary>
    public static IReadOnlyList<DrumPiece> GeneralMidi { get; } =
        [.. Enumerable.Range(FirstGeneralMidi, LastGeneralMidi - FirstGeneralMidi + 1).Select(sound => new DrumPiece(RollDrumRows.GeneralMidiNames[sound], sound))];

    /// <summary>The pieces of the track's drum list, in list order. Empty for a track without a drum list.</summary>
    public static IReadOnlyList<KitPiece> Read(Track track) =>
        [.. track.PercussionArticulations.Select((drum, index) => new KitPiece(NameOf(drum, track.PercussionArticulations), (int)drum.OutputMidiNumber, LineOf(drum), HeadOf(drum), index, (int)drum.Id))];

    /// <summary>
    /// The standard kit of 18 with each piece's standard number, staff line and head. A piece the track has keeps its place in the list (so its hits stay);
    /// a piece of the track that is not in the standard kit but has hits is kept at the end; one without hits goes.
    /// </summary>
    public static IReadOnlyList<KitPiece> Standard(Track track)
    {
        var current = Read(track);
        var pieces = new List<KitPiece>();
        foreach (var (words, sound) in EuclidTool.DrumSounds)
        {
            var standard = DrumKitFixer.StandardDrumPlaying(sound);
            int source = PlainDrumPlace(track, sound);
            int? id = source < 0 ? null : current[source].Id;
            pieces.Add(new KitPiece(words, sound, standard is null ? UnknownStaffLine : LineOf(standard), standard is null ? KitHead.Normal : HeadOf(standard), source, id));
        }

        var kept = current.Where(piece => pieces.TrueForAll(standard => standard.Source != piece.Source) && UsedCount(track, piece.Source) > 0);
        return [.. pieces.Concat(kept)];
    }

    /// <summary>The place in the track's drum list of the plain drum for a number: the drum whose id is the number (the open hi-hat, not the half-open one that plays 46 too), else the first drum with the number; -1 when there is none.</summary>
    private static int PlainDrumPlace(Track track, int sound)
    {
        var drums = track.PercussionArticulations.ToList();
        int plain = drums.FindIndex(drum => (int)drum.Id == sound && (int)drum.OutputMidiNumber == sound);
        return plain >= 0 ? plain : drums.FindIndex(drum => (int)drum.OutputMidiNumber == sound);
    }

    /// <summary>The MusicXML names of the heads, in the order of <see cref="KitHead"/>; the normal head needs none.</summary>
    private static readonly string?[] MusicXmlHeadNames = [null, "x", "circle-x", "diamond", "triangle"];

    /// <summary>The MusicXML name of the drum's head, or null for the normal head. The half-open hi-hat's head (a circle with a slash) is none of <see cref="KitHead"/>.</summary>
    internal static string? MusicXmlHeadOf(InstrumentArticulation drum) =>
        HiHatStates.Of(drum) == HiHatState.HalfOpen ? "circled" : MusicXmlHeadNames[(int)HeadOf(drum)];

    /// <summary>The words of the heads, in the order of <see cref="KitHead"/>.</summary>
    public static IReadOnlyList<string> HeadWords { get; } = ["Normal", "x", "Circled x", "Diamond", "Triangle"];

    /// <summary>The head for its words ("Circled x"); the normal head for words that are none of them.</summary>
    public static KitHead HeadFrom(string words)
    {
        int index = HeadWords.ToList().FindIndex(candidate => string.Equals(candidate, words, StringComparison.OrdinalIgnoreCase));
        return index < 0 ? KitHead.Normal : (KitHead)index;
    }

    /// <summary>A piece to add for a drum sound: the staff line and head of alphaTab's standard drum for that sound, else the middle of the staff with the normal head.</summary>
    public static KitPiece NewPieceFor(string name, int sound, InstrumentArticulation? standard) =>
        new(name, sound, standard is null ? UnknownStaffLine : LineOf(standard), standard is null ? KitHead.Normal : HeadOf(standard));

    /// <summary>The refusal for a piece that cannot go while the song has hits of it.</summary>
    public static string UsedSentence(string name, int used) => $"{name} has {used} {(used == 1 ? "hit" : "hits")} in the song, so it stays in the kit. Remove its hits first.";

    /// <summary>How many hits of the track play the drum at this place of its drum list.</summary>
    public static int UsedCount(Track track, int index) =>
        ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes).Count(note => note.IsPercussion && (int)note.PercussionArticulation == index);

    /// <summary>The piece's name: the one typed (stored as the drum's name), else the pane's word, else the General MIDI name, else "Drum 31".</summary>
    public static string NameOf(InstrumentArticulation drum) => IsTypedName(drum) ? drum.ElementType : RollDrumRows.NameOf((int)drum.OutputMidiNumber);

    /// <summary><see cref="NameOf(InstrumentArticulation)"/> for a drum of this drum list, where <see cref="IsTypedName(InstrumentArticulation, IList{InstrumentArticulation})"/> decides.</summary>
    public static string NameOf(InstrumentArticulation drum, IList<InstrumentArticulation> list) =>
        IsTypedName(drum, list) ? drum.ElementType : RollDrumRows.NameOf((int)drum.OutputMidiNumber);

    /// <summary>True when the drum has a name somebody gave it (the Kit map, or a Guitar Pro file) and not one of alphaTab's standard names.</summary>
    public static bool IsTypedName(InstrumentArticulation drum) => !string.IsNullOrWhiteSpace(drum.ElementType) && !DrumKitFixer.IsStandardName(drum.ElementType, (int)drum.OutputMidiNumber);

    /// <summary>
    /// As <see cref="IsTypedName(InstrumentArticulation)"/>, and one of alphaTab's words counts too in a short list (a kit somebody put together) for a drum
    /// that is not one of the pane's own pieces: such a drum was added on purpose, so it has a button and keeps its word.
    /// </summary>
    public static bool IsTypedName(InstrumentArticulation drum, IList<InstrumentArticulation> list) =>
        IsTypedName(drum)
        || (!string.IsNullOrWhiteSpace(drum.ElementType) && IsShortList(list.Count) && !IsPanePiece((int)drum.OutputMidiNumber));

    /// <summary>True for a drum list with no more drums than Add piece can offer; alphaTab's built-in list has about twice as many.</summary>
    internal static bool IsShortList(int drumCount) => drumCount <= GeneralMidi.Count;

    /// <summary>True for the number of one of the 18 pieces of the standard kit.</summary>
    internal static bool IsPanePiece(int sound) => EuclidTool.DrumSounds.Any(entry => entry.Sound == sound);

    /// <summary>
    /// "" when the pieces can be a kit, else a plain sentence for the first problem (two pieces on one number name both). <paramref name="listBefore"/> is the drum
    /// list the pieces come from: drums that stand there with their number already never clash with each other.
    /// </summary>
    public static string Check(IReadOnlyList<KitPiece> pieces, IReadOnlyList<KitPiece>? listBefore = null)
    {
        string problem = CheckPieces(pieces);
        return problem.Length > 0 ? problem : CheckNumbers(pieces, listBefore ?? []);
    }

    /// <summary>"" when every piece by itself has a name, a number and a staff line that can be kept.</summary>
    internal static string CheckPieces(IReadOnlyList<KitPiece> pieces)
    {
        foreach (var piece in pieces)
        {
            if (string.IsNullOrWhiteSpace(piece.Name))
            {
                return "Give every piece a name.";
            }

            if (piece.Sound is < 0 or > HighestSound)
            {
                return $"{piece.Name} needs a MIDI number from 0 to {HighestSound}.";
            }

            if (piece.StaffLine is < 0 or > HighestStaffLine)
            {
                return $"{piece.Name} needs a staff line from 0 to {HighestStaffLine}.";
            }
        }

        return "";
    }

    private static string CheckNumbers(IReadOnlyList<KitPiece> pieces, IReadOnlyList<KitPiece> listBefore)
    {
        for (int index = 1; index < pieces.Count; index++)
        {
            var other = pieces.Take(index).FirstOrDefault(earlier => Clash(earlier, pieces[index], listBefore));
            if (other is not null)
            {
                return $"{other.Name} and {pieces[index].Name} both use MIDI number {other.Sound}. Give one of them another number.";
            }
        }

        return "";
    }

    private static bool Clash(KitPiece first, KitPiece second, IReadOnlyList<KitPiece> listBefore)
    {
        bool stoodSoBefore = StandsAsBefore(first, listBefore) && StandsAsBefore(second, listBefore);
        if (first.Sound != second.Sound || stoodSoBefore || MayShare(first.DrumId, second.DrumId))
        {
            return false;
        }

        return CountsAsPlain(first, listBefore) && CountsAsPlain(second, listBefore);
    }

    private static bool StandsAsBefore(KitPiece piece, IReadOnlyList<KitPiece> listBefore) =>
        piece.Source >= 0 && piece.Source < listBefore.Count && listBefore[piece.Source].Sound == piece.Sound;

    /// <summary>The plain drum of a number has it as its id; a drum of the list that got another number counts as the plain drum of the new one.</summary>
    private static bool CountsAsPlain(KitPiece piece, IReadOnlyList<KitPiece> listBefore)
    {
        bool hasNewNumber = piece.Source >= 0 && piece.Source < listBefore.Count && listBefore[piece.Source].Sound != piece.Sound;
        return piece.DrumId == piece.Sound || hasNewNumber;
    }

    private static bool MayShare(int firstId, int secondId) => SharedNumbers.Contains((firstId, secondId)) || SharedNumbers.Contains((secondId, firstId));

    /// <summary>The drum's staff line on the kit map's scale; a line of alphaTab's list that is farther out than the scale goes (a ledger line far above the staff) shows at the end of it.</summary>
    private static int LineOf(InstrumentArticulation drum) => Math.Clamp((int)drum.StaffLine + StaffLineOffset, 0, HighestStaffLine);

    private static KitHead HeadOf(InstrumentArticulation drum) => drum.NoteHeadDefault switch
    {
        MusicFontSymbol.NoteheadXBlack or MusicFontSymbol.NoteheadXHalf or MusicFontSymbol.NoteheadXWhole or MusicFontSymbol.NoteheadHeavyX or MusicFontSymbol.NoteheadHeavyXHat => KitHead.X,
        MusicFontSymbol.NoteheadCircleX or MusicFontSymbol.NoteheadCircleXHalf or MusicFontSymbol.NoteheadCircleXWhole => KitHead.CircledX,
        MusicFontSymbol.NoteheadDiamondBlack or MusicFontSymbol.NoteheadDiamondWhite or MusicFontSymbol.NoteheadDiamondWhole
            or MusicFontSymbol.NoteheadDiamondBlackWide or MusicFontSymbol.NoteheadDiamondWhiteWide => KitHead.Diamond,
        MusicFontSymbol.NoteheadTriangleUpBlack or MusicFontSymbol.NoteheadTriangleUpHalf or MusicFontSymbol.NoteheadTriangleUpWhole => KitHead.Triangle,
        _ => KitHead.Normal,
    };

    /// <summary>A copy of the drum with the piece's words, number, staff line and head; everything else of the drum (technique symbol, its id) stays.</summary>
    internal static InstrumentArticulation Made(KitPiece piece, InstrumentArticulation? from, bool isInShortList = false)
    {
        var drum = new InstrumentArticulation
        {
            Id = from?.Id ?? piece.DrumId,
            ElementType = from is not null && KeepsElementType(piece, from, isInShortList) ? from.ElementType : piece.Name,
            StaffLine = from is not null && piece.StaffLine == LineOf(from) ? from.StaffLine : piece.StaffLine - StaffLineOffset,
            OutputMidiNumber = piece.Sound,
            NoteHeadDefault = from?.NoteHeadDefault ?? MusicFontSymbol.NoteheadBlack,
            NoteHeadHalf = from?.NoteHeadHalf ?? MusicFontSymbol.NoteheadBlack,
            NoteHeadWhole = from?.NoteHeadWhole ?? MusicFontSymbol.NoteheadBlack,
            TechniqueSymbol = from?.TechniqueSymbol ?? MusicFontSymbol.None,
            TechniqueSymbolPlacement = from?.TechniqueSymbolPlacement ?? TechniqueSymbolPlacement.Outside,
        };
        // A drum without any head counts as "Normal" in the list, so it needs one set here.
        if (from is null || from.NoteHeadDefault == MusicFontSymbol.None || HeadOf(from) != piece.Head)
        {
            SetHead(drum, piece.Head);
        }

        return drum;
    }

    /// <summary>True when the drum's own word still says what the piece is called: it was not typed, and it fits the piece's number.</summary>
    private static bool KeepsElementType(KitPiece piece, InstrumentArticulation from, bool isInShortList) =>
        // In a short list the word is what gives a drum outside the standard kit its name, so the row's own word is written.
        !(isInShortList && !IsPanePiece(piece.Sound))
        && piece.Name == RollDrumRows.NameOf(piece.Sound) && !IsTypedName(from)
        && (string.IsNullOrWhiteSpace(from.ElementType) || DrumKitFixer.IsStandardName(from.ElementType, piece.Sound));

    internal static void SetHead(InstrumentArticulation drum, KitHead head)
    {
        (drum.NoteHeadDefault, drum.NoteHeadHalf, drum.NoteHeadWhole) = head switch
        {
            KitHead.X => (MusicFontSymbol.NoteheadXBlack, MusicFontSymbol.NoteheadXHalf, MusicFontSymbol.NoteheadXWhole),
            KitHead.CircledX => (MusicFontSymbol.NoteheadCircleX, MusicFontSymbol.NoteheadCircleXHalf, MusicFontSymbol.NoteheadCircleXWhole),
            // The wide diamonds: they are the ones alphaTab's Guitar Pro reader knows by name, so they survive a save.
            KitHead.Diamond => (MusicFontSymbol.NoteheadDiamondBlackWide, MusicFontSymbol.NoteheadDiamondWhite, MusicFontSymbol.NoteheadDiamondWhiteWide),
            KitHead.Triangle => (MusicFontSymbol.NoteheadTriangleUpBlack, MusicFontSymbol.NoteheadTriangleUpHalf, MusicFontSymbol.NoteheadTriangleUpWhole),
            _ => (MusicFontSymbol.NoteheadBlack, MusicFontSymbol.NoteheadHalf, MusicFontSymbol.NoteheadWhole),
        };
    }
}

/// <summary>
/// Sets the kit map of a drum track to these pieces, in this order: each piece with a Source keeps that drum of the list (its hits follow it), a piece without
/// one is added. Refused when the pieces clash (<see cref="KitMap.Check"/>) or a drum that is left out has hits (the refusal names the count). One undo step.
/// </summary>
public sealed class SetKitMapCommand(int trackIndex, IReadOnlyList<KitPiece> pieces) : IEditCommand
{
    private List<InstrumentArticulation> oldList = [];
    private List<(Note Note, int OldIndex)> moved = [];

    public string Description => "Change kit map";

    public EditResult Apply(Score score)
    {
        string problem = Check(score);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var track = score.Tracks[trackIndex];
        oldList = [.. track.PercussionArticulations];
        bool isShortList = KitMap.IsShortList(pieces.Count);
        var newList = pieces.Select(piece => KitMap.Made(piece, piece.Source == KitMap.NewPiece ? null : oldList[piece.Source], isShortList)).ToList();
        moved = [.. ScoreFacts.AllBeats(track).SelectMany(beat => beat.Notes).Where(note => note.IsPercussion && (int)note.PercussionArticulation >= 0 && (int)note.PercussionArticulation < oldList.Count).Select(note => (note, (int)note.PercussionArticulation))];
        track.PercussionArticulations.Clear();
        newList.ForEach(track.PercussionArticulations.Add);
        foreach (var (note, oldIndex) in moved)
        {
            note.PercussionArticulation = pieces.ToList().FindIndex(piece => piece.Source == oldIndex);
        }

        var bars = moved.Select(entry => (int)entry.Note.Beat.Voice.Bar.Index).Distinct().Order().ToList();
        return EditResult.Done(bars);
    }

    public void Undo(Score score)
    {
        var track = score.Tracks[trackIndex];
        track.PercussionArticulations.Clear();
        oldList.ForEach(track.PercussionArticulations.Add);
        foreach (var (note, oldIndex) in moved)
        {
            note.PercussionArticulation = oldIndex;
        }
    }

    private string Check(Score score)
    {
        if (trackIndex < 0 || trackIndex >= score.Tracks.Count || !score.Tracks[trackIndex].Staves[0].IsPercussion)
        {
            return DrumHits.NotADrumTrack;
        }

        var track = score.Tracks[trackIndex];
        int oldCount = track.PercussionArticulations.Count;
        if (oldCount == 0)
        {
            return KitMap.NoDrumList;
        }

        if (pieces.Any(piece => piece.Source >= oldCount || piece.Source < KitMap.NewPiece) || pieces.Where(piece => piece.Source >= 0).GroupBy(piece => piece.Source).Any(group => group.Count() > 1))
        {
            return "The kit map does not match the track's drums.";
        }

        var oldPieces = KitMap.Read(track);
        foreach (var gone in oldPieces.Where(old => pieces.All(piece => piece.Source != old.Source)))
        {
            int used = KitMap.UsedCount(track, gone.Source);
            if (used > 0)
            {
                return KitMap.UsedSentence(gone.Name, used);
            }
        }

        return KitMap.Check(pieces, oldPieces);
    }
}
