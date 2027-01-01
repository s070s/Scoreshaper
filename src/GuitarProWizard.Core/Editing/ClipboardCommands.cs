using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>The drum a copied hit played: its sound number, its name in the kit it came from, and its id in that kit's drum list (-1 when the track had no list).</summary>
internal sealed record ClipDrum(int Sound, string Name, int Id);

/// <summary>
/// One copied beat: a detached copy and the sounding pitch of each of its notes (same order), so a paste can prove every pitch. For a beat copied from a drum
/// track <paramref name="Drums"/> names the drum of each note (same order), so a paste into another kit can find the same drum there; null for the beats a
/// command built itself. <paramref name="ChordName"/> is the chord name written above the beat ("" for none) and <paramref name="Chord"/> a full copy of the chord with its box and switches (null for none; a box is a drawing for the strings of the track it was copied from).
/// </summary>
internal sealed record ClipBeat(Beat Copy, int[] Pitches, ClipDrum[]? Drums = null, string ChordName = "", Chord? Chord = null)
{
    /// <summary>The copied beat this is a piece of, when a paste by time cut it at a bar line; else null.</summary>
    public Beat? CutFrom { get; init; }

    /// <summary>The unit the copied beat swung with where it stood; 0 = it did not swing, or the music was not copied from a song.</summary>
    public int SwingUnit { get; init; }

    /// <summary>A later piece of a cut beat: its notes are held, not struck again.</summary>
    public bool IsHeldPiece { get; init; }

    /// <summary>Every note of the beat is held from a note that was copied too, so nothing is struck there.</summary>
    public bool IsAllHeld { get; init; }

    /// <summary>The hold sign above the copied beat; null for none. A file keeps it on the bar, so the paste writes it there.</summary>
    public Fermata? Fermata { get; init; }
}

/// <summary>The strings of the staff the music was copied from; equal strings let a paste keep every string and fret.</summary>
internal sealed record ClipStaff(bool IsStringed, bool IsPercussion, int Transposition, int[] OpenPitches)
{
    public static ClipStaff Of(Staff staff) => new(
        staff.IsStringed,
        staff.IsPercussion,
        (int)staff.TranspositionPitch,
        staff.IsStringed ? Enumerable.Range(1, staff.Tuning.Count).Select(number => StaffPitch.OpenPitch(staff, number)).ToArray() : []);

    public bool SameStringsAs(ClipStaff other) =>
        IsStringed == other.IsStringed && Transposition == other.Transposition && OpenPitches.SequenceEqual(other.OpenPitches);
}

/// <summary>
/// The copied beats of one voice in one bar, with rests for the time between them. Offsets count from the first copied track and bar; LeadTicks is how far
/// after the copy's first beat this group starts (only for the first bar); Ticks is the written length of the beats. A group without beats says only that
/// the voice is silent in this bar.
/// </summary>
internal sealed record ClipGroup(int TrackOffset, int Staff, int Voice, int BarOffset, double LeadTicks, double Ticks, ClipStaff Source, List<ClipBeat> Beats)
{
    public bool IsSilent => Beats.Count == 0;
}

/// <summary>A bar that was copied whole: its time signature, swing sign and tempo marks, and whether it has repeat signs or an ending.</summary>
internal sealed record ClipBar(int Beats, int Unit, bool IsCommon, List<Automation> Tempos, TripletFeel Feel, bool HasRepeatSigns)
{
    public int Ticks => Beats * BeatChunker.TicksPerWhole / Unit;

    public string Signature => $"{Beats}/{Unit}";

    public static ClipBar Of(MasterBar bar) => new(
        (int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator, bar.TimeSignatureCommon, bar.TempoAutomations.Select(Copy).ToList(),
        bar.TripletFeel, bar.IsRepeatStart || bar.IsRepeatEnd || bar.AlternateEndings != 0);

    public static Automation Copy(Automation mark) => new()
    {
        Type = mark.Type,
        Value = mark.Value,
        RatioPosition = mark.RatioPosition,
        IsLinear = mark.IsLinear,
        IsVisible = mark.IsVisible,
        Text = mark.Text,
    };
}

/// <summary>ScoreShaper's own clipboard: the copied music as detached beat copies, kept in memory (no system clipboard in Core).</summary>
public sealed partial class ClipboardContent
{
    // Bar is where the beat was selected, Source the voice that holds it: for a bar that repeats another one, the voice of that other bar.
    private sealed record Piece(Bar Bar, Voice Source, ClipBeat Beat, int Index, double Start, double Ticks);

    private ClipboardContent(List<ClipGroup> groups, Dictionary<int, SectionMarker>? markers = null)
    {
        Groups = groups;
        Markers = markers ?? [];
        IsFromOneVoice = groups.Where(group => !group.IsSilent).Select(group => (group.TrackOffset, group.Staff, group.Voice)).Distinct().Count() == 1;
    }

    internal IReadOnlyList<ClipGroup> Groups { get; }

    /// <summary>The music was copied from one voice of one staff, so a paste may put it into another voice.</summary>
    internal bool IsFromOneVoice { get; }

    /// <summary>
    /// The section markers of the bars that were copied whole, by bar offset: a marker goes with its bar, except the signs that would repeat (Fine and Segno).
    /// A bar copied only in part brings no marker.
    /// </summary>
    internal IReadOnlyDictionary<int, SectionMarker> Markers { get; }

    /// <summary>The bars that were copied whole (silent ones too), by bar offset.</summary>
    internal Dictionary<int, ClipBar> WholeBars { get; private init; } = [];

    /// <summary>The sustain pedal of the keyboard staves that were copied as whole bars; empty for any other copy.</summary>
    internal List<ClipPedals> Pedals { get; private init; } = [];

    /// <summary>How many bars <see cref="Pedals"/> were read over.</summary>
    internal int PedalBars { get; private init; }

    /// <summary>Content made from beats a command built itself (a library pattern), one group per bar.</summary>
    internal static ClipboardContent FromGroups(List<ClipGroup> groups) => new(groups);

    /// <summary>How many tracks the copied music covers.</summary>
    public int TrackCount => Groups.Max(group => group.TrackOffset) + 1;

    /// <summary>How many bars the copied music covers.</summary>
    public int BarCount => Groups.Max(group => group.BarOffset) + 1;

    /// <summary>How many of the copied notes were still unchecked (a song made from audio): a paste takes no mark along, so it says so.</summary>
    public int UncheckedCount { get; set; }

    /// <summary>How many copied notes lost a hammer-on or slide because its second note was not copied: a paste says so.</summary>
    internal int LostJoinCount { get; private init; }

    /// <summary>How many beats (chords or rests) the copy holds.</summary>
    public int BeatCount => Groups.Sum(group => group.Beats.Count);

    /// <summary>Copies the selected beats (a whole beat, or only the selected notes of it); null with the refusal sentence in <paramref name="problem"/> when there is nothing to copy. A tie is copied when both of its notes are; else the copied note starts a new sound.</summary>
    public static ClipboardContent? Copy(Score score, IReadOnlyList<SelectedItem> items, out string problem)
    {
        // Whole beats mean whole bars, so their silence counts too. Single notes (a box, the piano roll) are notes the user chose, not bars.
        bool choosesBeats = items.Any(item => item.IsWholeBeat);
        var selectedBars = new HashSet<Bar>();
        var chosen = new List<(Bar Place, Beat Beat, List<Note> Kept)>();
        foreach (var place in items.GroupBy(item => item.Position))
        {
            var beat = Selection.Find(score, place.Key);
            if (beat is null)
            {
                problem = "A selected beat is no longer in the song.";
                return null;
            }

            var bar = beat.Voice.Bar;
            selectedBars.Add(bar);

            // A beat of an empty voice holds nothing; empty space inside a voice is copied, so the notes after it keep their place.
            if ((beat.IsEmpty && beat.Voice.IsEmpty) || (choosesBeats && RepeatsAnotherBar(bar)))
            {
                continue;
            }

            bool isWhole = place.Any(item => item.IsWholeBeat);
            var kept = beat.Notes.Where(note => isWhole || place.Any(item => item.NoteKey == Selection.NoteKey(note))).ToList();
            if (!isWhole && kept.Count == 0)
            {
                problem = "A selected note is no longer in the song.";
                return null;
            }

            chosen.Add((bar, beat, kept));
        }

        if (choosesBeats)
        {
            chosen.AddRange(RepeatedMusic(selectedBars));
        }

        if (chosen.Count == 0)
        {
            problem = "Select notes or rests to copy first.";
            return null;
        }

        problem = "";
        var copiedNotes = chosen.SelectMany(entry => entry.Kept).ToHashSet();
        var copiedBeats = chosen.Select(entry => entry.Beat).ToHashSet();
        var pieces = chosen
            .Select(entry => new Piece(entry.Place, entry.Beat.Voice, Detach(entry.Beat, entry.Kept, copiedNotes, copiedBeats), (int)entry.Beat.Index,
                TupletTime.StartInBar(entry.Beat), BarRules.WrittenLength(entry.Beat)))
            .ToList();
        int firstTrack = selectedBars.Min(bar => (int)bar.Staff.Track.Index);
        int firstBar = selectedBars.Min(bar => (int)bar.Index);
        double firstStart = pieces.Where(piece => piece.Bar.Index == firstBar).Select(piece => piece.Start).DefaultIfEmpty(0).Min();
        var groups = BuildGroups(pieces, firstTrack, firstBar, firstStart);
        if (choosesBeats)
        {
            groups.AddRange(SilentGroups(selectedBars, pieces, firstTrack, firstBar));
        }

        var ordered = groups.OrderBy(group => (group.TrackOffset, group.Staff, group.BarOffset, group.Voice)).ToList();
        var silentBars = ordered.Where(group => group.IsSilent).Select(group => score.MasterBars[firstBar + group.BarOffset]);
        var wholeBars = pieces.GroupBy(piece => (piece.Bar, piece.Source))
            .Where(voice => IsWhole(voice.Key.Bar.MasterBar, voice.Sum(piece => piece.Ticks)))
            .Select(voice => voice.Key.Bar.MasterBar)
            .Concat(silentBars)
            .Distinct()
            .ToDictionary(bar => (int)bar.Index - firstBar, ClipBar.Of);
        int beatTicks = BeatChunker.TicksPerWhole / (int)score.MasterBars[firstBar].TimeSignatureDenominator;
        int barCount = (int)selectedBars.Max(bar => bar.Index) - firstBar + 1;
        bool isWholeBars = choosesBeats && firstStart == 0 && Enumerable.Range(0, barCount).All(wholeBars.ContainsKey);
        return new ClipboardContent(ordered, WholeBarMarkers(pieces, firstBar))
        {
            Pedals = isWholeBars ? PastedPedals.Read(score, selectedBars, firstTrack, firstBar, barCount) : [],
            PedalBars = barCount,
            WholeBars = wholeBars,
            LostJoinCount = copiedNotes.Count(note => NewTrackCommand.LeadsOutOf(note, copiedNotes)),
            FirstStart = firstStart,
            FirstBeatNumber = (int)(firstStart / beatTicks) + 1,
            BarLengths = LengthsOfCopiedBars(score, firstBar, firstStart, ordered),
        };
    }

    private static bool RepeatsAnotherBar(Bar bar) => SimileWriter.PlayedBar(bar) != bar;

    /// <summary>A bar marked "repeat the previous bar" holds nothing in the file and yet it sounds: it is copied with the music of the bar it plays.</summary>
    private static IEnumerable<(Bar Place, Beat Beat, List<Note> Kept)> RepeatedMusic(IEnumerable<Bar> selectedBars) =>
        selectedBars.Where(RepeatsAnotherBar).SelectMany(bar => SimileWriter.PlayedBar(bar).Voices
            .Where(voice => !voice.IsEmpty)
            .SelectMany(voice => voice.Beats)
            .Select(beat => (bar, beat, beat.Notes.ToList())));

    /// <summary>
    /// A group without beats for every selected bar that is silent, so the paste counts the bar and empties the one it goes to. Music of one voice is
    /// silent where that voice is; music of several voices where voice 1 is.
    /// </summary>
    private static IEnumerable<ClipGroup> SilentGroups(IEnumerable<Bar> selectedBars, List<Piece> pieces, int firstTrack, int firstBar)
    {
        bool isFromOneVoice = pieces.Select(piece => (piece.Bar.Staff, piece.Source.Index)).Distinct().Count() == 1;
        int voice = isFromOneVoice ? (int)pieces[0].Source.Index : 0;
        return selectedBars
            .Where(bar => IsSilentIn(SimileWriter.PlayedBar(bar), voice))
            .Select(bar => new ClipGroup((int)bar.Staff.Track.Index - firstTrack, (int)bar.Staff.Index, voice, (int)bar.Index - firstBar, 0, 0,
                ClipStaff.Of(bar.Staff), []));
    }

    private static bool IsSilentIn(Bar bar, int voice) => voice >= bar.Voices.Count || bar.Voices[voice].IsEmpty;

    private static Dictionary<int, SectionMarker> WholeBarMarkers(List<Piece> pieces, int firstBar)
    {
        var markers = new Dictionary<int, SectionMarker>();
        foreach (var voice in pieces.GroupBy(piece => (piece.Bar, piece.Source)))
        {
            var masterBar = voice.Key.Bar.MasterBar;
            var marker = SectionMarker.Of(masterBar) with { Segno = false, Fine = false };
            if (!marker.IsEmpty && IsWhole(masterBar, voice.Sum(piece => piece.Ticks)))
            {
                markers[(int)masterBar.Index - firstBar] = marker;
            }
        }

        return markers;
    }

    private static bool IsWhole(MasterBar masterBar, double copiedTicks) => copiedTicks >= masterBar.CalculateDuration() - 1;

    private static ClipBeat Detach(Beat beat, List<Note> kept, HashSet<Note> copiedNotes, HashSet<Beat> copiedBeats)
    {
        var copy = BeatSnapshot.Copy(beat);
        // A slur leads to the next beat: when that one stays behind, the copy has no slur here.
        copy.IsLegatoOrigin = beat.IsLegatoOrigin && BarRules.BeatAfter(beat) is { } next && copiedBeats.Contains(next);
        for (int index = copy.Notes.Count - 1; index >= 0; index--)
        {
            if (!kept.Contains(beat.Notes[index]))
            {
                copy.RemoveNote(copy.Notes[index]);
            }
        }

        // The links point into the song; finishing the pasted bars links the notes that stay tied again.
        for (int index = 0; index < copy.Notes.Count; index++)
        {
            var note = copy.Notes[index];
            note.IsTieDestination = IsHeldFromCopiedNote(kept[index], copiedNotes);
            note.TieOrigin = null;
            note.TieDestination = null;
            if (NewTrackCommand.LeadsOutOf(kept[index], copiedNotes))
            {
                LooseJoins.Cut(note);
            }
        }

        // After all ties are marked: a whammy bar move is given only where no note of the beat stays held.
        for (int index = 0; index < copy.Notes.Count; index++)
        {
            var note = copy.Notes[index];
            if (kept[index].IsTieDestination && !note.IsTieDestination)
            {
                HeldBend.Strike(note, HeldBend.Read(kept[index]));
            }

            if (NewTrackCommand.IsHeldOutOf(kept[index], copiedNotes))
            {
                NoteLength.ForgetExactLength(note);
            }
        }

        // Sound, volume and pan changes belong to the track, not to the music; the name the app wrote for a sound change goes with it.
        if (beat.Automations.Any(automation => SoundChangeSpot.IsSoundChange(automation) && SoundChangeSpot.IsOurText(beat, automation)))
        {
            copy.Text = null;
        }

        copy.Automations.Clear();
        copy.ChordId = null; // a chord diagram belongs to the track it was written in; only the name travels with the beat
        var fermata = beat.Fermata is { } mark ? new Fermata { Type = mark.Type, Length = mark.Length } : null;
        copy.Fermata = null;
        var drums = beat.Voice.Bar.Staff.IsPercussion ? kept.Select(DrumOf).ToArray() : null;
        // Some notes of a chord go alone: the chord's name and box, its text and its syllable stay with the chord.
        bool isPartOfChord = kept.Count < beat.Notes.Count;
        if (isPartOfChord)
        {
            copy.Text = null;
            copy.Lyrics = null;
        }

        var held = isPartOfChord ? null : beat.Chord;
        var chord = held is null ? null : ChordNaming.Renamed(held, held.Name);
        return new ClipBeat(copy, kept.Select(note => (int)note.RealValue).ToArray(), drums, held?.Name ?? "", chord)
        {
            SwingUnit = KeptSwing.SwungUnitOf(beat),
            IsAllHeld = kept.Count > 0 && kept.All(note => IsHeldFromCopiedNote(note, copiedNotes)),
            Fermata = fermata,
        };
    }

    /// <summary>A tie stays only when the note it holds on from is copied too and stands directly before it.</summary>
    private static bool IsHeldFromCopiedNote(Note note, HashSet<Note> copiedNotes) =>
        note.IsTieDestination && note.TieOrigin is { } origin && copiedNotes.Contains(origin) && origin.Beat == BarRules.BeatBefore(note.Beat);

    internal static ClipDrum DrumOf(Note note)
    {
        var drum = RimShots.DrumOf(note);
        int sound = MusicReader.SoundingPitch(note);
        return new ClipDrum(sound, drum is null ? DrumKit.NameOf(sound) : KitMap.NameOf(drum), drum is null ? -1 : (int)drum.Id);
    }

    /// <summary>
    /// The staff a copied group is pasted into. In the cursor's track, music copied from one staff goes to the cursor's staff; music copied from several
    /// staves keeps its staves, and a further track of the copy keeps the staff it was copied from.
    /// </summary>
    internal int TargetStaff(ClipGroup group, BeatPosition cursor) => TargetStaff(group.TrackOffset, group.Staff, cursor);

    /// <summary>The same for a copied staff named by its track and place.</summary>
    internal int TargetStaff(int trackOffset, int staff, BeatPosition cursor)
    {
        bool isFromOneStaff = Groups.Where(other => other.TrackOffset == 0).Select(other => other.Staff).Distinct().Count() == 1;
        return trackOffset == 0 && isFromOneStaff ? cursor.Staff : staff;
    }

    /// <summary>
    /// The drum staff a paste at the cursor would put copied melodic music into (the music is turned into hits of one drum piece the musician chooses); null
    /// when no copied melodic group goes into a drum track.
    /// </summary>
    public Staff? PieceStaff(Score score, BeatPosition cursor) => Groups
        .Where(group => !group.Source.IsPercussion && !group.IsSilent)
        .Select(group => score.Tracks.ElementAtOrDefault(cursor.Track + group.TrackOffset)?.Staves.ElementAtOrDefault(TargetStaff(group, cursor)))
        .FirstOrDefault(staff => staff is { IsPercussion: true });

    private static List<ClipGroup> BuildGroups(List<Piece> pieces, int firstTrack, int firstBar, double firstStart)
    {
        var groups = new List<ClipGroup>();
        foreach (var voice in pieces.GroupBy(piece => (piece.Bar, piece.Source)))
        {
            // The place in the voice, not the start: a grace note starts where its note does.
            var ordered = voice.OrderBy(piece => piece.Index).ToList();
            var bar = voice.Key.Bar;
            int barOffset = (int)bar.Index - firstBar;
            double lead = barOffset == 0 ? ordered[0].Start - firstStart : 0;
            var beats = WithRests(voice.Key.Source, ordered, fromBarStart: barOffset > 0, out double ticks);
            groups.Add(new ClipGroup((int)bar.Staff.Track.Index - firstTrack, (int)bar.Staff.Index, (int)voice.Key.Source.Index, barOffset, lead,
                ticks, ClipStaff.Of(bar.Staff), beats));
        }

        return groups;
    }

    /// <summary>The copied beats of a voice with rests for the time of the beats that were not copied: between them, and in a later bar before the first.</summary>
    private static List<ClipBeat> WithRests(Voice voice, List<Piece> ordered, bool fromBarStart, out double ticks)
    {
        var beats = new List<ClipBeat>();
        ticks = 0;
        int next = fromBarStart ? 0 : ordered[0].Index;
        foreach (var piece in ordered)
        {
            // A grace note takes no time, so one that was not copied leaves no rest.
            var skipped = voice.Beats.Skip(next).Take(piece.Index - next).Where(beat => beat.GraceType == GraceType.None).ToList();
            beats.AddRange(RestsFor(skipped, piece.Beat.Copy.Dynamics));
            beats.Add(piece.Beat);
            ticks += skipped.Sum(BarRules.WrittenLength) + piece.Ticks;
            next = piece.Index + 1;
        }

        return beats;
    }

    /// <summary>Rests that last as long as the skipped beats; around a tuplet they take the skipped beats' own lengths, so the tuplet stays whole.</summary>
    private static IEnumerable<ClipBeat> RestsFor(List<Beat> skipped, DynamicValue dynamics)
    {
        bool hasTuplet = skipped.Any(beat => beat.TupletNumerator > 1 || beat.TupletDenominator > 1);
        var rests = hasTuplet
            ? skipped.Select(beat => new Beat { Duration = beat.Duration, Dots = beat.Dots, TupletNumerator = beat.TupletNumerator, TupletDenominator = beat.TupletDenominator })
            : BeatChunker.RestPieces((int)Math.Round(skipped.Sum(BarRules.WrittenLength))).Select(piece => new Beat { Duration = piece.Duration, Dots = piece.Dots });
        return rests.Select(rest =>
        {
            rest.Dynamics = dynamics; // else a new beat starts forte and would draw a stray "f"
            return new ClipBeat(rest, []);
        });
    }
}

/// <summary>
/// Writes the copied music over the music from the cursor, tracks in their order. From the start of a bar to the start of a bar, each copied bar goes
/// over the next bar, with its time signature and tempo marks where they can go. In every other case the music goes by time: it keeps its rhythm, is cut
/// at the bar lines it meets there, and a note over a bar line becomes tied notes; a tuplet that a bar line would tear refuses the paste. Bars are added
/// at the end when the song is too short. The beats it covers are replaced; time the copy does not fill becomes rests. The sound changes of the covered beats stay at their
/// time. A tie that reaches into or out of the music pasted over is taken off, so a held note after
/// it becomes a new note. A copied tie whose first note does not land right before it becomes a new note. A track with other
/// strings gets every note on a playable string at the same pitch, or the paste is refused and nothing changes.
/// Between drum and melodic tracks only the rhythm goes: melodic music pasted into a drum track becomes hits of <paramref name="piece"/> (one hit for each
/// copied chord), and drum music pasted into a melodic track becomes rests of the same lengths. Drum music pasted into another drum track keeps its drums:
/// each is found in the target kit by its number, then by its name, and the paste is refused naming the drums the kit lacks.
/// Music copied from one voice goes into <paramref name="chosenVoice"/> (the voice typing goes to, which the cursor's bar may not have yet;
/// null = the voice of <paramref name="cursor"/>); music of several voices keeps its voices.
/// </summary>
public sealed class PasteCommand(ClipboardContent content, BeatPosition cursor, DrumPiece? piece = null, int? chosenVoice = null) : IEditCommand
{
    private const double TickTolerance = 1;
    private const string RepeatsNotPasted = "The repeat signs and endings of the copied bars were not pasted, so this part plays once.";

    private sealed record Target(ClipGroup Group, Voice Voice, int Start);

    /// <summary>The copy as this paste writes it: as it was copied, or laid out anew by time.</summary>
    private ClipboardContent? arranged;
    private ClipboardContent Music => arranged ?? content;
    private readonly List<(Beat? Source, Beat Piece)> cutBeats = [];
    private InsertBarsCommand? addedBars;
    private BeatSnapshot? snapshot;
    private KeptSwing? keptSwing;
    private List<(Voice Voice, int BeatCount)> voiceSizes = [];
    private List<Bar> bars = [];
    private List<(MasterBar Bar, Section? Before)> markedBars = [];
    private readonly List<(MasterBar Bar, Automation Mark)> addedTempos = [];
    private readonly List<(Staff Staff, string Id)> addedChords = [];
    private int boxesNotKept;
    private readonly List<int> plainedHarmonicBars = [];
    private readonly List<string> droppedMarks = [];
    private readonly List<int> lostJoinBars = [];
    private HandLosses handLosses = new();
    private PastedFermatas fermatas = new();
    private PastedPedals pedals = new();

    /// <summary>The bars in which the stand-in of an unused voice gave way to empty space, and how to put the stand-ins back.</summary>
    private BarRebuild standIns = new();
    private readonly List<Bar> standInBars = [];

    /// <summary>The voices the paste added.</summary>
    private readonly List<AddVoiceCommand> addedVoices = [];

    /// <summary>The bars with a percent sign that were written out before the paste wrote into them.</summary>
    private readonly WrittenRepeats repeats = new();

    /// <summary>What to tell the musician about those bars, for a command that writes its own message; "" for none.</summary>
    internal string WrittenOutMessage => repeats.Message;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => "Paste";

    public EditResult Apply(Score score)
    {
        addedBars = null;
        snapshot = null;
        keptSwing = null;
        markedBars = [];
        addedTempos.Clear();
        addedChords.Clear();
        boxesNotKept = 0;
        plainedHarmonicBars.Clear();
        droppedMarks.Clear();
        lostJoinBars.Clear();
        handLosses = new HandLosses();
        fermatas = new PastedFermatas();
        pedals = new PastedPedals();
        standIns = new BarRebuild();
        standInBars.Clear();
        addedVoices.Clear();
        cutBeats.Clear();
        bars = [];
        var cursorBeat = Selection.Find(score, cursor);
        if (cursorBeat is null && !IsAtSongEnd(score))
        {
            return EditResult.Refused("There is no such beat in this song.");
        }

        string problem = ArrangeMusic(score, cursorBeat);
        problem = problem.Length > 0 ? problem : CheckTracks(score);
        problem = problem.Length > 0 ? problem : CheckDrums(score);
        problem = problem.Length > 0 ? problem : CheckLongerBars(score);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        // Said before bars are added: these have the signature of the copy.
        string shorterBars = ShorterBarsSentence(score);
        string otherSwing = OtherSwingSentence(score);
        int missingBars = cursor.Bar + Music.BarCount - score.MasterBars.Count;
        if (missingBars > 0)
        {
            var inserted = new InsertBarsCommand(score.MasterBars.Count, missingBars);
            var inserting = inserted.Apply(score);
            if (!inserting.Success)
            {
                return inserting;
            }

            addedBars = inserted;
            GiveCopiedSignatures(score, score.MasterBars.Count - missingBars);
        }

        // At the end of the song the cursor stood on no beat: the paste starts at the first beat of the first added bar.
        cursorBeat ??= score.Tracks[cursor.Track].Staves[cursor.Staff].Bars[cursor.Bar].Voices[0].Beats[0];
        cursorBeat = WriteOutRepeats(score, cursorBeat);

        var ids = new IdSource(score);
        problem = MakeVoices(score, ids);
        if (problem.Length > 0)
        {
            return Fail(score, problem);
        }

        var targets = new List<Target>();
        problem = FindTargets(score, cursorBeat, ids, targets);
        if (problem.Length > 0)
        {
            return Fail(score, problem);
        }

        var voices = targets.Select(target => target.Voice).ToList();
        var covered = targets.SelectMany(CoveredBeats).ToList();
        var heldAfter = targets.Select(HeldAfter).OfType<Beat>().ToList();
        // A tie partner outside these voices changes too (its tie goes), so it is saved as well.
        var partners = TieRelease.Partners(covered.Concat(heldAfter)).Concat(heldAfter).Where(beat => !voices.Contains(beat.Voice)).Distinct().ToList();
        snapshot = BeatSnapshot.Take(voices.SelectMany(voice => voice.Beats).Concat(partners));
        voiceSizes = voices.Select(voice => (voice, voice.Beats.Count)).ToList();
        bars = voices.Select(voice => voice.Bar).Concat(partners.Select(partner => partner.Voice.Bar)).Distinct().ToList();
        // Frets copied as they are, from strings that may hold one above the limit already.
        foreach (var group in Music.Groups.Where(group => !group.IsSilent))
        {
            snapshot.Faults.AllowFrets(StaffFor(score, group), group.Beats.SelectMany(clip => clip.Copy.Notes));
        }

        keptSwing = KeptSwing.Take(bars);
        covered.ForEach(TieRelease.Release);
        heldAfter.ForEach(beat => beat.Notes.ToList().ForEach(TieRelease.ReleaseFromBefore));

        var pasted = new List<(Beat Beat, int[] Pitches)>();
        // The beats that are written, each with the copied beat it was made from.
        var newBeats = new Dictionary<Beat, ClipBeat>();
        // The beats that get other strings: they are placed when all are written, so joined notes are seen over bar lines.
        var unplaced = new List<(Beat Beat, int[] Pitches, ClipStaff Source)>();
        foreach (var target in targets)
        {
            problem = Write(target, pasted, unplaced, cutBeats, ids, piece, addedChords, ref boxesNotKept, droppedMarks, newBeats);
            if (problem.Length > 0)
            {
                return Fail(score, problem);
            }
        }

        problem = PlaceVoices(unplaced);
        if (problem.Length > 0)
        {
            return Fail(score, problem);
        }

        // The text, bend and slides of a note that was cut at a bar line stand once.
        CutPieces.ShareBySource(cutBeats);
        CutLooseSlurs(newBeats);
        BarRules.Finish(bars);
        problem = CheckPitches(pasted);
        problem = problem.Length > 0 ? problem : BarRules.Check(bars, snapshot.PickupTicks, snapshot.Faults);
        if (problem.Length > 0)
        {
            return Fail(score, problem);
        }

        keptSwing.Settle(bars, pasted: newBeats.ToDictionary(entry => entry.Key, entry => entry.Value.SwingUnit));
        NoteCommand.RefreshBars(bars);
        PasteMarkers(score);
        PasteTempos(score);
        var fermataBars = fermatas.Place(score, newBeats);
        var pedalBars = arranged is null ? pedals.Write(score, content, cursor, voices) : [];
        string drumsAsRests = DrumsAsRestsSentence(score);
        var barsChanged = bars.Select(bar => (int)bar.Index).Union(fermataBars).Union(pedalBars).ToList();
        string boxes = boxesNotKept == 0 ? "" : NotKeptSentence(boxesNotKept);
        string harmonics = plainedHarmonicBars.Count == 0 ? "" : PlainedSentence(plainedHarmonicBars);
        // Repeat signs hold for all tracks, so they are never pasted.
        string repeatSigns = content.WholeBars.Values.Any(bar => bar.HasRepeatSigns) ? RepeatsNotPasted : "";
        string message = string.Join(" ", new[] { boxes, drumsAsRests, harmonics, PastedStrings.LostSentence(lostJoinBars), LooseJoins.Sentence(content.LostJoinCount), DroppedSentence(droppedMarks), handLosses.Sentence(), shorterBars, otherSwing, repeatSigns }.Where(part => part.Length > 0));
        return repeats.AddTo(new EditResult(true, message, barsChanged));
    }

    /// <summary>Writes out the marked bars the paste writes into, and gives the cursor's beat as it is then.</summary>
    private Beat WriteOutRepeats(Score score, Beat cursorBeat)
    {
        double start = TupletTime.StartInBar(cursorBeat);
        var targets = new List<Bar>();
        foreach (var group in Music.Groups)
        {
            var staff = score.Tracks[cursor.Track + group.TrackOffset].Staves.ElementAtOrDefault(Music.TargetStaff(group, cursor));
            if (staff is not null)
            {
                targets.Add(staff.Bars[cursor.Bar + group.BarOffset]);
            }
        }

        repeats.Write(targets, bar => IsReplaced(score, bar, start));
        var cursorBar = cursorBeat.Voice.Bar;
        return repeats.HasWritten(cursorBar) ? Selection.Find(score, cursor) ?? cursorBar.Voices[0].Beats[0] : cursorBeat;
    }

    /// <summary>True when the paste writes the whole bar anew, in every voice that has notes in the bar it plays.</summary>
    private bool IsReplaced(Score score, Bar bar, double cursorStart)
    {
        var covered = new HashSet<int>();
        foreach (var group in Music.Groups.Where(group => !group.IsSilent && cursor.Bar + group.BarOffset == bar.Index))
        {
            double start = group.BarOffset == 0 ? cursorStart + group.LeadTicks : 0;
            if (StaffFor(score, group) == bar.Staff && start < TickTolerance && group.Ticks >= BarRules.LengthOf(bar.MasterBar) - TickTolerance)
            {
                covered.Add(TargetVoice(group));
            }
        }

        var sounding = SimileWriter.PlayedBar(bar).Voices.Where(voice => voice.Beats.Any(beat => beat.Notes.Count > 0));
        return covered.Count > 0 && sounding.All(voice => covered.Contains((int)voice.Index));
    }

    /// <summary>Lays the copy out anew where it goes by time; "" or why it cannot go there.</summary>
    private string ArrangeMusic(Score score, Beat? cursorBeat)
    {
        arranged = null;
        double start = cursorBeat is null ? 0 : TupletTime.StartInBar(cursorBeat);
        if (!content.GoesByTime(start))
        {
            return "";
        }

        // An odd bar may hold the cursor behind its bar line: it then lasts to the end of the cursor's beat.
        double cursorEnd = start + (cursorBeat is null ? 0 : TupletTime.ExactDuration(cursorBeat));
        double LengthOfBar(int offset) => offset == 0 ? Math.Max(BarLengthAt(score, cursor.Bar), cursorEnd) : BarLengthAt(score, cursor.Bar + offset);
        arranged = content.LaidOutByTime(cursor.Bar, start, LengthOfBar, out string problem);
        return problem;
    }

    /// <summary>The length of a bar pasted into; a bar the paste adds is as long as the time signature of the last bar says.</summary>
    private static double BarLengthAt(Score score, int index)
    {
        var bar = score.MasterBars[Math.Min(index, score.MasterBars.Count - 1)];
        double length = index < score.MasterBars.Count ? BarRules.LengthOf(bar) : 0;
        return length > 0 ? length : bar.CalculateDuration(respectAnacrusis: false);
    }

    /// <summary>The copied whole bars that go into bars the song has already, with those bars.</summary>
    private IEnumerable<(ClipBar Copied, int Offset, MasterBar Target)> IntoOldBars(Score score) => Music.WholeBars
        .Where(entry => cursor.Bar + entry.Key < score.MasterBars.Count)
        .OrderBy(entry => entry.Key)
        .Select(entry => (entry.Value, entry.Key, score.MasterBars[cursor.Bar + entry.Key]));

    /// <summary>"" or why a copied bar with music does not fit the shorter bar it would go into.</summary>
    private string CheckLongerBars(Score score)
    {
        var soundingOffsets = Music.Groups.Where(group => group.Beats.Any(beat => beat.Pitches.Length > 0)).Select(group => group.BarOffset).ToHashSet();
        foreach (var (copied, offset, target) in IntoOldBars(score))
        {
            var there = ClipBar.Of(target);
            if (soundingOffsets.Contains(offset) && copied.Ticks > there.Ticks)
            {
                return $"The copied bars are in {copied.Signature} and bar {target.Index + 1} is in {there.Signature}, so the pasted music does not fit it. "
                    + $"Set the time signature of these bars to {copied.Signature} and paste again.";
            }
        }

        return "";
    }

    /// <summary>"" or the warning that the copied bars are shorter than the bars they go into.</summary>
    private string ShorterBarsSentence(Score score)
    {
        foreach (var (copied, _, target) in IntoOldBars(score))
        {
            var there = ClipBar.Of(target);
            if (copied.Ticks < there.Ticks)
            {
                return $"The copied bars are in {copied.Signature} and these bars are in {there.Signature}, so the pasted music ends before each bar line. "
                    + $"To avoid this, undo, set the time signature of these bars to {copied.Signature} and paste again.";
            }
        }

        return "";
    }

    /// <summary>"" or the warning that a copied bar has another swing sign than the bar it goes into; that one stays, as it holds for all tracks.</summary>
    private string OtherSwingSentence(Score score) => IntoOldBars(score).Any(entry => entry.Copied.Feel != entry.Target.TripletFeel)
        ? "The copied bars and these bars do not have the same swing sign, so the pasted music now plays with the swing of these bars."
        : "";

    /// <summary>The bars the paste added get the time signature and swing sign of the copied bar, and rests of that length.</summary>
    private void GiveCopiedSignatures(Score score, int firstAdded)
    {
        var changed = new List<MasterBar>();
        var regrouped = new List<MasterBar>();
        for (int index = firstAdded; index < score.MasterBars.Count; index++)
        {
            if (!Music.WholeBars.TryGetValue(index - cursor.Bar, out var copied))
            {
                continue;
            }

            var masterBar = score.MasterBars[index];
            // A new bar has the beam groups of the last bar, which are kept when the copied bar has its time signature.
            if (masterBar.TimeSignatureNumerator != copied.Beats || masterBar.TimeSignatureDenominator != copied.Unit)
            {
                regrouped.Add(masterBar);
            }

            masterBar.TimeSignatureNumerator = copied.Beats;
            masterBar.TimeSignatureDenominator = copied.Unit;
            masterBar.TimeSignatureCommon = copied.IsCommon;
            masterBar.TripletFeel = copied.Feel;
            changed.Add(masterBar);
        }

        if (changed.Count == 0)
        {
            return;
        }

        if (regrouped.Count > 0)
        {
            BeamGroups.Give(score, regrouped);
        }

        BarLayout.Relink(score);
        var ids = new IdSource(score);
        var newBars = BarLayout.StavesOf(score).SelectMany(staff => changed.Select(masterBar => staff.Bars[(int)masterBar.Index])).ToList();
        foreach (var voice in newBars.SelectMany(bar => bar.Voices).Where(voice => !voice.IsEmpty))
        {
            AddVoiceCommand.FillWithRests(voice, ids);
        }

        BarRules.Finish(newBars);
    }

    /// <summary>The beats the paste takes out of the target voice.</summary>
    private static List<Beat> CoveredBeats(Target target)
    {
        var beats = new List<Beat>();
        double covered = 0;
        foreach (var beat in target.Voice.Beats.Skip(target.Start))
        {
            if (covered >= target.Group.Ticks - TickTolerance)
            {
                break;
            }

            beats.Add(beat);
            covered += BarRules.WrittenLength(beat);
        }

        return beats;
    }

    /// <summary>The first beat after the covered ones when it has a held note: the pasted music comes between it and its start.</summary>
    private static Beat? HeldAfter(Target target)
    {
        var last = CoveredBeats(target).LastOrDefault();
        var after = last is null ? null : BarRules.BeatAfter(last);
        return after is not null && after.Notes.Any(note => note.IsTieDestination) ? after : null;
    }

    /// <summary>The copied whole bars' tempo marks go on the bars they were pasted into, where those have none.</summary>
    private void PasteTempos(Score score)
    {
        foreach (var (offset, copied) in Music.WholeBars)
        {
            var masterBar = score.MasterBars[cursor.Bar + offset];
            if (masterBar.TempoAutomations.Count > 0)
            {
                continue;
            }

            foreach (var mark in copied.Tempos.Select(ClipBar.Copy))
            {
                masterBar.TempoAutomations.Add(mark);
                addedTempos.Add((masterBar, mark));
            }
        }
    }

    /// <summary>The copied bars' markers go on the bars they were pasted into, where those have none.</summary>
    private void PasteMarkers(Score score)
    {
        foreach (var (offset, marker) in Music.Markers)
        {
            var masterBar = score.MasterBars[cursor.Bar + offset];
            if (SectionMarker.Of(masterBar).IsEmpty)
            {
                var before = masterBar.Section;
                marker.WriteTo(masterBar);
                // Signs alone leave a section mark without a name where it is.
                masterBar.Section ??= before;
                markedBars.Add((masterBar, before));
            }
        }
    }

    public void Undo(Score score)
    {
        pedals.Undo(score);
        var fermataBars = fermatas.Undo(score);
        // The very section each bar had, also one without a name.
        markedBars.ForEach(marked => SectionMarker.None.PutBack(marked.Bar, marked.Before));
        markedBars = [];
        addedTempos.ForEach(added => added.Bar.TempoAutomations.Remove(added.Mark));
        addedTempos.Clear();
        keptSwing?.Undo();
        keptSwing = null;
        if (snapshot is not null)
        {
            foreach (var (staff, id) in addedChords)
            {
                staff.Chords!.Delete(id);
            }

            addedChords.Clear();
            foreach (var (voice, beatCount) in voiceSizes)
            {
                while (voice.Beats.Count > beatCount)
                {
                    voice.Beats.RemoveAt(voice.Beats.Count - 1);
                }

                while (voice.Beats.Count < beatCount)
                {
                    voice.Beats.Add(new Beat());
                }
            }

            snapshot.Restore();
        }

        standIns.Undo();
        VoiceSlots.UndoAll(score, addedVoices);
        addedBars?.Undo(score);

        // Every older bar that got its beats back is made ready again; the bars that were added are gone now.
        var changed = bars.Union(standInBars).Where(IsStillInSong).ToList();
        BarRules.Finish(changed);
        NoteCommand.RefreshBars(changed);
        FermataCommand.Refinish(score, [.. fermataBars.Where(index => index < score.MasterBars.Count)]);
        repeats.Undo();
    }

    private static bool IsStillInSong(Bar bar) => ReferenceEquals(bar.Staff.Bars.ElementAtOrDefault((int)bar.Index), bar);

    private bool IsAtSongEnd(Score score) =>
        cursor.Bar == score.MasterBars.Count && cursor.Beat == 0
        && score.Tracks.ElementAtOrDefault(cursor.Track)?.Staves.ElementAtOrDefault(cursor.Staff) is not null;

    private EditResult Fail(Score score, string problem)
    {
        Undo(score);
        return EditResult.Refused(problem);
    }

    private Staff StaffFor(Score score, ClipGroup group) => score.Tracks[cursor.Track + group.TrackOffset].Staves[Music.TargetStaff(group, cursor)];

    private int TargetVoice(ClipGroup group) => Music.IsFromOneVoice ? chosenVoice ?? cursor.Voice : group.Voice;

    /// <summary>"" when every copied track and staff has a track and staff to go into.</summary>
    private string CheckTracks(Score score)
    {
        foreach (var group in Music.Groups)
        {
            int trackIndex = cursor.Track + group.TrackOffset;
            var track = score.Tracks.ElementAtOrDefault(trackIndex);
            if (track is null)
            {
                return $"The copied music covers {Music.TrackCount} track(s), but the song has no track {trackIndex + 1} to paste into.";
            }

            // A silent bar brings no notes, so any track can take it.
            if (group.IsSilent)
            {
                continue;
            }

            if (track.Staves.ElementAtOrDefault(Music.TargetStaff(group, cursor)) is null)
            {
                return MissingStaffSentence(track, group);
            }
        }

        return HasPitchedTracks() ? DrumsOnPitchedProblem(score) : "";
    }

    /// <summary>Why a track with one staff cannot take the group: both staves were copied, or only the lower one of a further track.</summary>
    private string MissingStaffSentence(Track track, ClipGroup group)
    {
        string name = string.IsNullOrEmpty(track.Name) ? $"{(int)track.Index + 1}" : track.Name;
        bool hasUpperStaff = Music.Groups.Any(other => other.TrackOffset == group.TrackOffset && other.Staff == 0 && !other.IsSilent);
        return hasUpperStaff
            ? $"The copied music has two staves, but the track {name} has one. Copy one staff only, or paste into a track with two staves."
            : $"The copied music is from the lower staff, but the track {name} has only one staff. Copy from the upper staff, or paste into a track with two staves.";
    }

    private bool HasPitchedTracks() => Music.Groups.Any(group => !group.Source.IsPercussion);

    /// <summary>The first copied drum track with a hit that would land on a track that is not a drum track; null when every hit has a drum track.</summary>
    private int? TrackThatWouldSilenceDrums(Score score)
    {
        var silenced = Music.Groups.FirstOrDefault(group =>
            group.Source.IsPercussion && group.Beats.Any(clip => clip.Drums is { Length: > 0 }) && !StaffFor(score, group).IsPercussion);
        return silenced is null ? null : cursor.Track + silenced.TrackOffset;
    }

    /// <summary>
    /// Drums copied alone onto a pitched track are a deliberate choice and become rests. Copied together with other tracks they only land there by
    /// the order of the tracks, so that paste is refused.
    /// </summary>
    private string DrumsOnPitchedProblem(Score score)
    {
        if (TrackThatWouldSilenceDrums(score) is not { } trackIndex)
        {
            return "";
        }

        string name = score.Tracks[trackIndex].Name ?? "";
        string target = name.Length == 0 ? $"track {trackIndex + 1}" : $"track {trackIndex + 1} ({name})";
        var before = score.Tracks.ElementAtOrDefault(trackIndex - 1);
        string place = before is not null && Tunings.IsBass(before) ? "the bass" : "the track before it";
        // The first track has none before it.
        string move = before is null ? "" : $", or move the drum track directly under {place} first";
        return $"The copied drums would land on {target} and become rests, so nothing was pasted. Copy and paste the drums on their own{move}.";
    }

    private string DrumsAsRestsSentence(Score score) => TrackThatWouldSilenceDrums(score) is { } trackIndex
        ? $"The drums became rests, because track {trackIndex + 1} is not a drum track."
        : "";

    /// <summary>"" when the drums of a paste have somewhere to go: a piece chosen for melodic music going into a drum track, and every copied drum in the kit it goes into.</summary>
    private string CheckDrums(Score score)
    {
        var pieceStaff = Music.PieceStaff(score, cursor);
        if (pieceStaff is not null)
        {
            if (piece is null)
            {
                return "Choose the drum piece for the pasted rhythm first.";
            }

            if (DrumKit.IndexOf(pieceStaff, piece.Sound) < 0)
            {
                return $"{piece.Name} is not in this drum track's kit, so nothing was pasted.";
            }
        }

        var missing = new List<ClipDrum>();
        foreach (var group in Music.Groups.Where(group => group.Source.IsPercussion && !group.IsSilent))
        {
            var staff = StaffFor(score, group);
            var lacking = staff.IsPercussion ? group.Beats.SelectMany(beat => beat.Drums ?? []).Where(drum => TargetPlace(staff, drum) < 0) : [];
            missing.AddRange(lacking);
        }

        if (missing.Count == 0)
        {
            return "";
        }

        var names = missing.Select(drum => drum.Name.ToLowerInvariant()).Distinct();
        return $"This drum track has no {string.Join(", ", names)} to paste into, so nothing was pasted. {WayToTheDrum(missing)}";
    }

    // The Add list of the Kit map offers only the General MIDI drums, so any other number has to be typed into a row that is not used.
    private static string WayToTheDrum(List<ClipDrum> missing)
    {
        var notOffered = missing.FirstOrDefault(drum => KitMap.GeneralMidi.All(offered => offered.Sound != drum.Sound));
        return notOffered is null
            ? "Add the drum in the Kit map first."
            : $"To paste it, open the Kit map, give a drum that you do not use the MIDI number {notOffered.Sound.ToString(CultureInfo.InvariantCulture)}, and paste again.";
    }

    /// <summary>The place in the target kit of a copied drum: the same drum (id and number), else a drum with its number, else a drum with its name; -1 when the kit has none.</summary>
    internal static int TargetPlace(Staff staff, ClipDrum drum)
    {
        var list = staff.Track.PercussionArticulations.ToList();
        if (list.Count == 0)
        {
            return drum.Sound;
        }

        int same = list.FindIndex(listed => (int)listed.Id == drum.Id && (int)listed.OutputMidiNumber == drum.Sound);
        int number = same >= 0 ? same : DrumKit.IndexOf(staff, drum.Sound);
        return number >= 0 ? number : list.FindIndex(listed => string.Equals(KitMap.NameOf(listed), drum.Name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>A voice the bar does not use gets empty space of the bar's length to paste into.</summary>
    private void OpenUnusedBar(Voice voice, IdSource ids)
    {
        standIns.SetBeats(voice, BarRebuild.SpaceForUnused(voice, ids));
        standInBars.Add(voice.Bar);
        BarRules.Finish([voice.Bar]);
    }

    /// <summary>Gives every target bar the voices the copy needs, as typing into a missing voice does; "" or the refusal sentence.</summary>
    private string MakeVoices(Score score, IdSource ids)
    {
        // A silent bar needs no new voice: a voice the target bar does not have is silent already.
        foreach (var group in Music.Groups.Where(group => !group.IsSilent))
        {
            var bar = StaffFor(score, group).Bars[cursor.Bar + group.BarOffset];
            int before = AddVoiceCommand.VoiceCount(bar);
            int voice = TargetVoice(group);
            if (voice < before)
            {
                continue;
            }

            var added = VoiceSlots.Ensure(score, [bar], voice, ids, out string problem);
            if (added is null)
            {
                return problem;
            }

            addedVoices.AddRange(added);
        }

        return "";
    }

    /// <summary>A rest or empty space that the paste would start inside is cut in two there; "" or why the paste cannot start at this place.</summary>
    private string SplitRestAt(Voice voice, double tick, IdSource ids)
    {
        var rest = voice.Beats.FirstOrDefault(beat => IsInside(tick, beat));
        if (rest is null)
        {
            return "";
        }

        string place = $"Track {(int)voice.Bar.Staff.Track.Index + 1}, bar {(int)voice.Bar.Index + 1}";
        if (rest.Notes.Count > 0)
        {
            return $"{place}: a longer note is still sounding there. Shorten it or paste at its start.";
        }

        int front = (int)Math.Round(tick - TupletTime.StartInBar(rest));
        int back = (int)rest.DisplayDuration - front;
        if (VoiceFlow.IsTuplet(rest) || !IsExactInRests(front) || !IsExactInRests(back))
        {
            return $"{place}: the paste would leave part of a tuplet at the cursor, so nothing was pasted.";
        }

        var pieces = SplitBarCommand.Pieces(rest, front, ids);
        pieces.AddRange(SplitBarCommand.Pieces(rest, back, ids));
        BarRebuild.CarrySounds(rest, pieces[0]);
        pieces[0].Text = rest.Text;
        int at = voice.Beats.IndexOf(rest);
        standIns.SetBeats(voice, [.. voice.Beats.Take(at), .. pieces, .. voice.Beats.Skip(at + 1)]);
        standInBars.Add(voice.Bar);
        BarRules.Finish([voice.Bar]);
        return "";
    }

    private static bool IsInside(double tick, Beat beat)
    {
        double start = TupletTime.StartInBar(beat);
        return start < tick - TickTolerance && start + TupletTime.ExactDuration(beat) > tick + TickTolerance;
    }

    internal static bool IsExactInRests(double ticks) =>
        Math.Abs(BeatChunker.RestPieces((int)Math.Round(ticks)).Sum(piece => piece.Ticks) - ticks) < TickTolerance;

    private string FindTargets(Score score, Beat cursorBeat, IdSource ids, List<Target> targets)
    {
        foreach (var group in Music.Groups)
        {
            double startTick = TupletTime.StartInBar(cursorBeat) + group.LeadTicks;
            if (group.IsSilent)
            {
                AddSilentTarget(score, startTick, group, targets);
                continue;
            }

            int barIndex = cursor.Bar + group.BarOffset;
            var bar = StaffFor(score, group).Bars[barIndex];
            var voice = bar.Voices[TargetVoice(group)];
            if (BarRebuild.IsUnused(voice))
            {
                OpenUnusedBar(voice, ids);
            }

            string problem = group.BarOffset == 0 ? SplitRestAt(voice, startTick, ids) : "";
            if (problem.Length > 0)
            {
                return problem;
            }

            int start = group.BarOffset == 0 ? voice.Beats.ToList().FindIndex(beat => Math.Abs(TupletTime.StartInBar(beat) - startTick) < TickTolerance) : 0;
            if (start < 0)
            {
                return $"Bar {barIndex + 1} has no note that starts where the paste begins.";
            }

            targets.Add(new Target(group, voice, start));
        }

        return "";
    }

    /// <summary>
    /// A silent bar empties the voice the music would go into, from the paste's start: its beats become rests of the same lengths. A voice without notes
    /// there stays as it is.
    /// </summary>
    private void AddSilentTarget(Score score, double startTick, ClipGroup group, List<Target> targets)
    {
        var staff = score.Tracks[cursor.Track + group.TrackOffset].Staves.ElementAtOrDefault(Music.TargetStaff(group, cursor));
        var voice = staff?.Bars[cursor.Bar + group.BarOffset].Voices.ElementAtOrDefault(TargetVoice(group));
        if (voice is null)
        {
            return;
        }

        int start = group.BarOffset == 0 ? voice.Beats.ToList().FindIndex(beat => TupletTime.StartInBar(beat) > startTick - TickTolerance) : 0;
        if (start < 0)
        {
            return;
        }

        // Silence laid out by time ends after its own length; a silent bar (no length of its own) lasts to the end of the bar.
        double end = group.Ticks > 0 ? (group.BarOffset == 0 ? startTick : 0) + group.Ticks : double.MaxValue;
        var covered = voice.Beats.Skip(start).TakeWhile(beat => TupletTime.StartInBar(beat) < end - TickTolerance).ToList();
        if (!covered.Any(beat => beat.Notes.Count > 0))
        {
            return;
        }

        var rests = covered.Where(beat => beat.GraceType == GraceType.None).Select(RestInPlaceOf).ToList();
        var filled = group with { Source = ClipStaff.Of(voice.Bar.Staff), Beats = rests, Ticks = covered.Sum(BarRules.WrittenLength) };
        targets.Add(new Target(filled, voice, start));
    }

    private static ClipBeat RestInPlaceOf(Beat beat) => new(
        new Beat
        {
            Duration = beat.Duration,
            Dots = beat.Dots,
            TupletNumerator = beat.TupletNumerator,
            TupletDenominator = beat.TupletDenominator,
            Dynamics = beat.Dynamics,
            IsEmpty = beat.IsEmpty,
        },
        []);

    /// <summary>Replaces the beats the copy covers with copies of the copied beats; "" or the refusal sentence.</summary>
    private static string Write(Target target, List<(Beat Beat, int[] Pitches)> pasted, List<(Beat Beat, int[] Pitches, ClipStaff Source)> unplaced,
        List<(Beat? Source, Beat Piece)> cutBeats, IdSource ids, DrumPiece? hitPiece, List<(Staff Staff, string Id)> addedChords, ref int boxesNotKept,
        List<string> droppedMarks, Dictionary<Beat, ClipBeat> newBeats)
    {
        var (group, voice, start) = target;
        double covered = 0;
        var removed = new List<(double Time, Beat Beat)>();
        foreach (var old in CoveredBeats(target))
        {
            removed.Add((covered, old));
            covered += BarRules.WrittenLength(old);
            voice.Beats.RemoveAt(start);
        }

        // Only grace notes were pasted: nothing went, but another beat may become the track's first.
        var oldStart = removed.Count == 0 ? VoiceSlots.StartBeat([voice.Bar]) : null;

        bool hasSameStrings = group.Source.SameStringsAs(ClipStaff.Of(voice.Bar.Staff));
        int at = start;
        var written = new List<(Beat Beat, int[] Pitches)>();
        foreach (var clip in group.Beats)
        {
            var beat = BeatSnapshot.Copy(clip.Copy);
            ChangeDrums(beat, clip, group.Source, voice.Bar.Staff, hitPiece);
            // A drum hit cannot be held: the later pieces of a cut beat are rests there.
            if (clip.IsHeldPiece && voice.Bar.Staff.IsPercussion)
            {
                beat.Notes.ToList().ForEach(beat.RemoveNote);
            }

            if (clip.CutFrom is not null)
            {
                cutBeats.Add((clip.CutFrom, beat));
            }

            beat.Voice = voice;
            beat.Id = -1;
            SetNoteIds(beat, _ => -1);
            voice.Beats.Insert(at, beat);
            RhythmCommand.Renumber(voice, at);
            beat.Id = ids.TakeBeatId();
            SetNoteIds(beat, _ => ids.TakeNoteId());
            NoteCommand.NumberNotes(beat);
            if (TakesChord(beat, clip))
            {
                boxesNotKept += WriteChord(beat, clip, hasSameStrings, addedChords);
            }

            written.Add((beat, clip.Pitches));
            newBeats[beat] = clip;
            at++;
        }

        string gapProblem = FillGap(voice, start, ref at, covered - group.Ticks, ids);
        if (gapProblem.Length > 0)
        {
            return gapProblem;
        }

        if (written.Count > 0 && IsGraceBeforeHeldNote(voice, written[^1].Beat))
        {
            return $"Bar {(int)voice.Bar.Index + 1}: a held note has no grace note, so nothing was pasted. Paste at a note that is struck.";
        }

        at += SpellLoneRest(voice, group, start, ids);
        KeepSounds(removed, voice.Beats.Skip(start).Take(at - start).ToList());
        VoiceSlots.HandOverStart(oldStart, [voice.Bar]);

        // Drum notes are indexes into a drum list, not pitches, so only the pitched tracks have pitches to prove and strings to choose.
        if (group.Source.IsPercussion || voice.Bar.Staff.IsPercussion)
        {
            return "";
        }

        // Before the pitches are listed: two notes of one pitch become one there.
        if (!hasSameStrings && !voice.Bar.Staff.IsStringed)
        {
            MoveSecondNotes(written, (int)voice.Bar.Staff.TranspositionPitch - group.Source.Transposition);
            TakeOffStrings(written, droppedMarks);
        }

        pasted.AddRange(written);
        DropLooseTies(written, pasted);
        if (hasSameStrings || !voice.Bar.Staff.IsStringed)
        {
            return "";
        }

        MoveSecondNotes(written, (int)voice.Bar.Staff.TranspositionPitch - group.Source.Transposition);
        unplaced.AddRange(written.Select(entry => (entry.Beat, entry.Pitches, group.Source)));
        return "";
    }

    /// <summary>A grace note before a held note would become the note it is held from, and give it its fret.</summary>
    private static bool IsGraceBeforeHeldNote(Voice voice, Beat last) =>
        last.GraceType != GraceType.None
        && voice.Beats.ElementAtOrDefault(voice.Beats.IndexOf(last) + 1) is { } after && after.Notes.Any(note => note.IsTieDestination);

    /// <summary>
    /// A whole-bar rest counts with the length of its own bar but is written as a whole rest, which is right only while it is alone in a bar. Beside other
    /// beats it is written as rests of the length it counts with. Returns how many rests were added after it.
    /// </summary>
    private static int SpellLoneRest(Voice voice, ClipGroup group, int index, IdSource ids)
    {
        if (group.Beats.Count != 1 || voice.Beats.Count == 1)
        {
            return 0;
        }

        var rest = voice.Beats[index];
        bool isPlainRest = rest.Notes.Count == 0 && !rest.IsEmpty && SkipRules.TupletOrGraceReasonFor(rest) is null;
        int ticks = (int)Math.Round(group.Ticks);
        if (!isPlainRest || RhythmCommand.Ticks(rest.Duration, (int)rest.Dots) == ticks || !IsExactInRests(group.Ticks))
        {
            return 0;
        }

        var lengths = BeatChunker.RestPieces(ticks);
        rest.Duration = lengths[0].Duration;
        rest.Dots = lengths[0].Dots;
        for (int place = 1; place < lengths.Count; place++)
        {
            RhythmCommand.InsertRest(voice, index + place, lengths[place].Duration, lengths[place].Dots, ids, rest.Dynamics);
        }

        return lengths.Count - 1;
    }

    /// <summary>A pasted slur stays only where a pasted beat comes directly after it: gap rests and older music are not what it led to.</summary>
    private static void CutLooseSlurs(Dictionary<Beat, ClipBeat> newBeats)
    {
        foreach (var beat in newBeats.Keys.Where(beat => beat.IsLegatoOrigin))
        {
            beat.IsLegatoOrigin = BarRules.BeatAfter(beat) is { } next && newBeats.ContainsKey(next);
        }
    }

    /// <summary>
    /// Time the copy does not fill becomes rests, so the beats after it keep their time. Where plain rests cannot last that long, a copied tuplet that
    /// lacks notes is filled up with rests of its own first. "" or the refusal sentence.
    /// </summary>
    private static string FillGap(Voice voice, int start, ref int at, double gap, IdSource ids)
    {
        if (gap < TickTolerance)
        {
            return "";
        }

        bool isPartOfTupletCopied = false;
        if (!IsExactInRests(gap))
        {
            var lastGroup = TupletGroups.Of(voice.Beats.Skip(start).Take(at - start)).LastOrDefault()?.Where(beat => beat.GraceType == GraceType.None).ToList();
            isPartOfTupletCopied = lastGroup is not null && lastGroup[^1] == voice.Beats[at - 1] && !TupletGroups.IsComplete(lastGroup);
            gap -= isPartOfTupletCopied ? CompleteTuplet(voice, ref at, lastGroup!, gap, ids) : 0;
        }

        if (gap < TickTolerance)
        {
            return "";
        }

        if (!IsExactInRests(gap))
        {
            int barNumber = (int)voice.Bar.Index + 1;
            return isPartOfTupletCopied
                ? $"Bar {barNumber}: the copied music holds only part of a tuplet, and the time left cannot be filled with rests. Copy the whole tuplet."
                : $"Bar {barNumber}: the paste would leave part of a tuplet at the cursor, so nothing was pasted.";
        }

        foreach (var piece in RestGrouping.At(voice, at, (int)Math.Round(gap)))
        {
            RhythmCommand.InsertRest(voice, at++, piece.Duration, piece.Dots, ids);
        }

        return "";
    }

    /// <summary>Adds rests of the group's tuplet until the group is full, as long as they fit into the time; returns the time they take.</summary>
    private static double CompleteTuplet(Voice voice, ref int at, List<Beat> group, double room, IdSource ids)
    {
        var shortest = group.MinBy(TupletTime.ExactDuration)!;
        double length = TupletTime.ExactDuration(shortest);
        double taken = 0;
        while (!TupletGroups.IsComplete(group) && taken + length < room + TickTolerance)
        {
            RhythmCommand.InsertRest(voice, at, shortest.Duration, (int)shortest.Dots, ids);
            var rest = voice.Beats[at++];
            rest.TupletNumerator = shortest.TupletNumerator;
            rest.TupletDenominator = shortest.TupletDenominator;
            group.Add(rest);
            taken += length;
        }

        return taken;
    }

    /// <summary>Each sound change of a covered beat goes on the new beat that now stands at its time, with the sound's name above the bar.</summary>
    private static void KeepSounds(List<(double Time, Beat Beat)> removed, List<Beat> written)
    {
        foreach (var (time, old) in removed.Where(entry => entry.Beat.Automations.Count > 0))
        {
            var target = StandingAt(written, time);
            bool hasName = old.Automations.Any(automation => SoundChangeSpot.IsSoundChange(automation) && SoundChangeSpot.IsOurText(old, automation));
            if (hasName && string.IsNullOrEmpty(target.Text))
            {
                target.Text = old.Text;
            }

            foreach (var automation in old.Automations)
            {
                target.Automations.Add(automation);
            }
        }
    }

    /// <summary>The beat that starts at the time (counted from the first of them), else the nearest earlier one; the first beat for the start.</summary>
    private static Beat StandingAt(List<Beat> beats, double time)
    {
        var standing = beats[0];
        if (time <= TickTolerance)
        {
            return standing;
        }

        double start = 0;
        foreach (var beat in beats)
        {
            if (start > time + TickTolerance)
            {
                break;
            }

            standing = beat;
            start += BarRules.WrittenLength(beat);
        }

        return standing;
    }

    /// <summary>A tie needs its first note right before it: where the paste puts other music there, the held note is written as a new note.</summary>
    private static void DropLooseTies(List<(Beat Beat, int[] Pitches)> written, List<(Beat Beat, int[] Pitches)> pasted)
    {
        foreach (var (beat, pitches) in written.Where(entry => entry.Beat.Notes.Any(note => note.IsTieDestination)))
        {
            var before = BarRules.BeatBefore(beat);
            var sounding = pasted.Where(entry => entry.Beat == before).SelectMany(entry => entry.Pitches).ToList();
            for (int index = 0; index < beat.Notes.Count; index++)
            {
                beat.Notes[index].IsTieDestination &= sounding.Contains(pitches[index]);
            }
        }
    }

    /// <summary>
    /// Turns the notes of a copied beat into what the target track holds: hits of the chosen piece (copied from a melodic track), none (copied from a drum
    /// track into a melodic one, so the beat is a rest), or the same drums in the target kit (drum to drum).
    /// </summary>
    private static void ChangeDrums(Beat beat, ClipBeat clip, ClipStaff source, Staff target, DrumPiece? piece)
    {
        if (!source.IsPercussion && target.IsPercussion)
        {
            // A beat that is only held from the copied note before is no new stroke: it becomes a rest.
            bool isStruck = beat.Notes.Count > 0 && !clip.IsAllHeld;
            // Read before the notes go: the one hit is as loud as the loudest of them, and a ghost note only when all were.
            int? velocity = beat.Notes.Max(note => NotePerformances.Get(note)?.Velocity);
            bool isGhost = beat.Notes.All(note => note.IsGhost);
            beat.Notes.ToList().ForEach(beat.RemoveNote);
            BeatEffects.ClearNoteMarks(beat);
            if (isStruck)
            {
                var hit = new Note { PercussionArticulation = DrumKit.IndexOf(target, piece!.Sound), IsGhost = isGhost };
                NotePerformances.Set(hit, new NotePerformance(Velocity: velocity));
                beat.IsEmpty = false;
                beat.AddNote(hit);
            }
        }
        else if (source.IsPercussion && !target.IsPercussion)
        {
            beat.Notes.ToList().ForEach(beat.RemoveNote);
            BeatEffects.ClearNoteMarks(beat);
        }
        else if (source.IsPercussion && clip.Drums is { } drums)
        {
            for (int index = 0; index < beat.Notes.Count; index++)
            {
                beat.Notes[index].PercussionArticulation = TargetPlace(target, drums[index]);
            }
        }
    }

    /// <summary>A written rest keeps its chord in a saved file, so it gets it; empty space and a drum hit that became a rest do not.</summary>
    private static bool TakesChord(Beat beat, ClipBeat clip)
    {
        bool hasChord = clip.ChordName.Length > 0 || ChordWriting.HasDiagram(clip.Chord);
        bool isWrittenRest = clip.Copy.Notes.Count == 0 && !clip.Copy.IsEmpty;
        return hasChord && (beat.Notes.Count > 0 || isWrittenRest);
    }

    /// <summary>The beat gets the copied chord: its box when the strings are the same (a box is a drawing for those strings), else only its name. 1 when a shown box was left out because the tuning differs.</summary>
    private static int WriteChord(Beat beat, ClipBeat clip, bool hasSameStrings, List<(Staff Staff, string Id)> addedChords)
    {
        var staff = beat.Voice.Bar.Staff;
        bool hasBox = ChordWriting.HasDiagram(clip.Chord);
        if (hasBox && hasSameStrings)
        {
            beat.ChordId = BoxIdFor(staff, clip.Chord!, addedChords);
            return 0;
        }

        if (clip.ChordName.Length == 0)
        {
            return 0;
        }

        beat.ChordId = ChordNaming.IdFor(beat, clip.ChordName, addedChords);
        // Nothing is said about a box nobody saw, or on a track without strings, which has no boxes to draw.
        return hasBox && clip.Chord!.ShowDiagram && staff.IsStringed ? 1 : 0;
    }

    /// <summary>The id of the same chord in the staff's list (the row of boxes shows it once), else of a new copy: no command changes a chord in place.</summary>
    internal static string BoxIdFor(Staff staff, Chord chord, List<(Staff Staff, string Id)> addedChords)
    {
        string? heldId = staff.Chords?.Where(pair => pair.Value.UniqueId == chord.UniqueId).Select(pair => pair.Key).FirstOrDefault();
        return heldId ?? ChordNaming.AddBoxChord(staff, ChordNaming.Renamed(chord, chord.Name), addedChords);
    }

    private static string NotKeptSentence(int count) =>
        $"Tuning differs: {count} chord {(count == 1 ? "box was" : "boxes were")} not copied, only the chord name. Open Chord box… and choose From notes to draw {(count == 1 ? "it" : "them")} on these strings.";

    private static void SetNoteIds(Beat beat, Func<Beat, double> idFor)
    {
        foreach (var note in beat.Notes)
        {
            note.Id = idFor(beat);
        }
    }

    /// <summary>A trill's second note is stored as a written pitch, so a staff with another transposition writes it elsewhere to sound the same.</summary>
    private static void MoveSecondNotes(List<(Beat Beat, int[] Pitches)> written, int semitones) =>
        written.SelectMany(entry => entry.Beat.Notes).ToList().ForEach(note => StaffPitch.ShiftTrill(note, semitones));

    /// <summary>
    /// A track without strings: every note keeps its sounding pitch and loses its string and fret. What only works along a string goes, noted in
    /// <paramref name="droppedMarks"/>. Two notes of one beat with the same pitch become one, the one that sounds longer.
    /// </summary>
    private static void TakeOffStrings(List<(Beat Beat, int[] Pitches)> written, List<string> droppedMarks)
    {
        for (int place = 0; place < written.Count; place++)
        {
            var (beat, pitches) = written[place];
            var notes = beat.Notes.Select((note, index) => (Note: note, Pitch: pitches[index])).ToList();
            var kept = notes.GroupBy(entry => entry.Pitch)
                .Select(same => same.MaxBy(entry => NotePerformances.Get(entry.Note)?.LengthTicks ?? int.MaxValue))
                .ToList();
            notes.ForEach(entry => beat.RemoveNote(entry.Note));
            foreach (var (note, pitch) in kept)
            {
                droppedMarks.AddRange(StringMarksOf(note));
                StaffPitch.TakeOffStrings(note, beat.Voice.Bar.Staff, pitch);
                note.SlideInType = SlideInType.None;
                note.SlideOutType = SlideOutType.None;
                beat.AddNote(note);
            }

            NoteCommand.NumberNotes(beat);
            written[place] = (beat, kept.Select(entry => entry.Pitch).ToArray());
        }
    }

    private static IEnumerable<string> StringMarksOf(Note note)
    {
        if (!StaffPitch.IsPlain(note))
        {
            yield return "harmonic";
        }

        if (note.SlideInType != SlideInType.None || note.SlideOutType != SlideOutType.None)
        {
            yield return "slide";
        }

        if (note.IsHammerPullOrigin)
        {
            yield return "hammer-on or pull-off";
        }
    }

    /// <summary>"" or what was left out of a track without strings, each kind of mark counted.</summary>
    internal static string DroppedSentence(List<string> marks)
    {
        if (marks.Count == 0)
        {
            return "";
        }

        var counts = marks.GroupBy(mark => mark).Select(same => $"{same.Count()} {(same.Count() == 1 ? same.Key : PluralOf(same.Key))}");
        return $"A track without strings cannot hold them, so these marks were left out: {string.Join(", ", counts)}.";
    }

    private static string PluralOf(string mark) => mark == "hammer-on or pull-off" ? "hammer-ons or pull-offs" : $"{mark}s";

    private static string PlainedSentence(List<int> bars)
    {
        var numbers = bars.Distinct().Order().ToList();
        string what = bars.Count == 1 ? "1 harmonic became a plain note" : $"{bars.Count} harmonics became plain notes";
        return $"{what}: {(numbers.Count == 1 ? "bar" : "bars")} {string.Join(", ", numbers)}.";
    }

    /// <summary>Gives the pasted beats of each voice their strings: the joined notes are planned together first. "" or the refusal sentence.</summary>
    private string PlaceVoices(List<(Beat Beat, int[] Pitches, ClipStaff Source)> unplaced)
    {
        foreach (var voice in unplaced.GroupBy(entry => (entry.Beat.Voice.Bar.Staff, entry.Beat.Voice.Index)))
        {
            var source = voice.First().Source;
            var written = voice.Select(entry => (entry.Beat, entry.Pitches)).ToList();
            var beats = written.Select(entry => entry.Beat).ToList();
            var pitches = written.SelectMany(entry => entry.Beat.Notes.Zip(entry.Pitches)).ToDictionary(pair => pair.First, pair => pair.Second);
            var joins = PastedStrings.JoinsOf(beats);
            var plan = PastedStrings.Plan(beats, joins, pitches, source);
            string problem = PlaceOnStrings(written, source, plan, handLosses, plainedHarmonicBars);
            if (problem.Length > 0)
            {
                return problem;
            }

            lostJoinBars.AddRange(PastedStrings.TakeOffLost(beats, joins));
        }

        return "";
    }

    /// <summary>
    /// Another tuning, capo or string count: every note goes on a free string that plays its pitch (and the second note of its trill). A harmonic stays one
    /// where a string can play it, else it is a plain note at the same pitch, noted in <paramref name="plainedHarmonicBars"/>.
    /// </summary>
    private static string PlaceOnStrings(
        List<(Beat Beat, int[] Pitches)> written, ClipStaff source, PastedPlan plan, HandLosses handLosses, List<int> plainedHarmonicBars)
    {
        // Where the muted notes of the beat before went, by the string they had: what is held on from one goes with it.
        var mutedBefore = new Dictionary<int, (int String, int Fret)>();
        foreach (var (beat, pitches) in written)
        {
            var muted = beat.Notes.Where(note => note.IsDead || (note.IsTieDestination && mutedBefore.ContainsKey((int)note.String))).ToHashSet();
            var ownStrings = muted.ToDictionary(note => note, note => (int)note.String);
            var heldFrom = new Dictionary<int, (int String, int Fret)>(mutedBefore);
            mutedBefore.Clear();
            if (beat.Notes.Count == 0)
            {
                continue;
            }

            int barNumber = (int)beat.Voice.Bar.Index + 1;
            var staff = beat.Voice.Bar.Staff;
            bool HoldsTrill(int index, int stringNumber) =>
                !beat.Notes[index].IsTrill || StaffPitch.FretFits(staff, (int)beat.Notes[index].TrillValue - StaffPitch.OpenPitch(staff, stringNumber));
            var harmonics = beat.Notes.Where(note => !note.IsTieDestination && !StaffPitch.IsPlain(note)).ToList();
            var harmonicFrets = new Dictionary<Note, int>();
            var strings = ChooseStringsOf(beat, pitches, source, plan, harmonicFrets, HoldsTrill, muted);
            if (strings.Contains(null) && harmonicFrets.Count > 0)
            {
                // A harmonic can sit on the only string another note has; the harmonics give way then.
                beat.Notes.ToList().ForEach(MakePlain);
                harmonicFrets.Clear();
                strings = ChooseStringsOf(beat, pitches, source, plan, harmonicFrets, HoldsTrill, muted);
            }

            var mutedFrets = PlaceMuted(beat, pitches, source, strings, muted, heldFrom);

            for (int index = 0; index < pitches.Length; index++)
            {
                if (strings[index] is null)
                {
                    return $"Bar {barNumber}: the note {NoteNames.ToName(pitches[index])} cannot be played on the strings of this track.";
                }
            }

            var moves = beat.Notes.Select((note, index) => (note, strings[index]!.Value,
                mutedFrets.TryGetValue(note, out int mutedFret) ? mutedFret
                : harmonicFrets.TryGetValue(note, out int fret) ? fret
                : StaffPitch.FretFor(staff, strings[index]!.Value, pitches[index]))).ToList();
            foreach (var (note, stringNumber, fret) in moves.Where(move => muted.Contains(move.note)))
            {
                mutedBefore[ownStrings[note]] = (stringNumber, fret);
            }

            plainedHarmonicBars.AddRange(harmonics.Where(StaffPitch.IsPlain).Select(_ => barNumber));
            NoteCommand.PlaceNotes(beat, moves, losses: handLosses);
            // A note from a track without strings still has its written pitch, which a note on a string does not keep.
            foreach (var (note, _, _) in moves)
            {
                note.Octave = -1;
                note.Tone = -1;
            }
        }

        return "";
    }

    /// <summary>
    /// A string for every note of the beat (null where none is left): held notes first, then the harmonics, then the joined notes, then the other plain notes.
    /// </summary>
    private static int?[] ChooseStringsOf(
        Beat beat, int[] pitches, ClipStaff source, PastedPlan plan, Dictionary<Note, int> harmonicFrets, Func<int, int, bool> holdsTrill,
        HashSet<Note> muted)
    {
        var strings = HeldStrings(beat, pitches);
        SetMutedAside(beat, strings, muted);
        FollowHeldHarmonics(beat, strings, harmonicFrets);
        PlaceHarmonics(beat, pitches, strings, plan.Strings, harmonicFrets, holdsTrill);
        TakePlannedStrings(beat, strings, plan.Strings);
        var reserved = plan.Reserved.GetValueOrDefault(beat) ?? [];
        KeepStrings(beat, pitches, source, strings, reserved, holdsTrill);
        ChooseFreeStrings(beat, pitches, strings, reserved, holdsTrill);
        if (strings.Contains(null))
        {
            // A string kept for one note can be the only one left for another (a guitar chord on a ukulele): all are chosen anew then.
            strings = HeldStrings(beat, pitches);
            SetMutedAside(beat, strings, muted);
            PlaceHarmonics(beat, pitches, strings, [], harmonicFrets, holdsTrill);
            ChooseFreeStrings(beat, pitches, strings, [], holdsTrill);
        }

        return strings;
    }

    /// <summary>A held note is a harmonic, on the same fret, exactly when the note it is held from is one.</summary>
    private static void FollowHeldHarmonics(Beat beat, int?[] strings, Dictionary<Note, int> harmonicFrets)
    {
        var before = BarRules.BeatBefore(beat);
        for (int index = 0; index < strings.Length; index++)
        {
            var note = beat.Notes[index];
            if (strings[index] is not { } held || before?.Notes.FirstOrDefault(candidate => (int)candidate.String == held) is not { } origin)
            {
                continue;
            }

            note.HarmonicType = origin.HarmonicType;
            note.HarmonicValue = origin.HarmonicValue;
            if (!StaffPitch.IsPlain(origin))
            {
                harmonicFrets[note] = (int)origin.Fret;
            }
        }
    }

    /// <summary>
    /// A harmonic stays on its string and fret when it sounds the same pitch there, else it goes to the nearest free string that can play it as the same
    /// kind of harmonic; where none can, it becomes a plain note.
    /// </summary>
    private static void PlaceHarmonics(
        Beat beat, int[] pitches, int?[] strings, Dictionary<Note, int> planned, Dictionary<Note, int> harmonicFrets, Func<int, int, bool> holdsTrill)
    {
        var staff = beat.Voice.Bar.Staff;
        foreach (int index in Enumerable.Range(0, pitches.Length).Where(index => strings[index] is null && !StaffPitch.IsPlain(beat.Notes[index])).ToList())
        {
            var note = beat.Notes[index];
            int own = (int)note.String;
            // A joined harmonic takes the string of its group, as long as that one is free.
            bool isBound = planned.TryGetValue(note, out int bound) && !strings.Contains(bound);
            bool IsFree(int number) => !strings.Contains(number) && holdsTrill(index, number) && (!isBound || number == bound);
            // A note from a track without strings has no string of its own.
            if (own >= 1 && own <= staff.Tuning.Count && IsFree(own) && StaffPitch.FretFits(staff, (int)note.Fret) && (int)note.RealValue == pitches[index])
            {
                strings[index] = own;
                harmonicFrets[note] = (int)note.Fret;
                continue;
            }

            foreach (int number in Enumerable.Range(1, staff.Tuning.Count).Where(IsFree).OrderBy(number => Math.Abs(number - own)))
            {
                int reach = pitches[index] + (int)staff.TranspositionPitch - StaffPitch.OpenPitch(staff, number);
                if (HarmonicCommand.SoundingPlace(note.HarmonicType, reach, note.HarmonicValue) is { } place && StaffPitch.FretFits(staff, place.Fret))
                {
                    note.HarmonicValue = place.Value;
                    strings[index] = number;
                    harmonicFrets[note] = place.Fret;
                    break;
                }
            }

            if (strings[index] is null)
            {
                harmonicFrets.Remove(note);
                MakePlain(note);
            }
        }
    }

    private static void MakePlain(Note note)
    {
        note.HarmonicType = HarmonicType.None;
        note.HarmonicValue = 0;
    }

    private const int MutedAside = 0; // no string has this number: the sounding notes choose as if the muted ones were not there

    private static void SetMutedAside(Beat beat, int?[] strings, HashSet<Note> muted)
    {
        for (int index = 0; index < strings.Length; index++)
        {
            if (muted.Contains(beat.Notes[index]))
            {
                strings[index] = MutedAside;
            }
        }
    }

    /// <summary>
    /// A muted note has no pitch: it goes to the string with the same open pitch, else to the one at the same place counted from the highest (nearest
    /// fret), else to a free string on fret 0. The fret of each placed one; its string stays null when none is free.
    /// </summary>
    private static Dictionary<Note, int> PlaceMuted(
        Beat beat, int[] pitches, ClipStaff source, int?[] strings, HashSet<Note> muted, Dictionary<int, (int String, int Fret)> heldFrom)
    {
        var staff = beat.Voice.Bar.Staff;
        var frets = new Dictionary<Note, int>();
        for (int index = 0; index < strings.Length; index++)
        {
            var note = beat.Notes[index];
            if (!muted.Contains(note))
            {
                continue;
            }

            strings[index] = null;
            var taken = strings.OfType<int>().ToHashSet();
            int own = (int)note.String;
            int place = source.IsStringed && own >= 1 ? own + staff.Tuning.Count - source.OpenPitches.Length : 0;
            var held = note.IsTieDestination && heldFrom.TryGetValue(own, out var origin) ? origin : ((int String, int Fret)?)null;
            if (held is { } from && !taken.Contains(from.String))
            {
                (strings[index], frets[note]) = from;
            }
            else if (StaffPitch.StringWithFret(staff, own, pitches[index], (int)note.Fret, taken) is { } same)
            {
                (strings[index], frets[note]) = (same, (int)note.Fret);
            }
            else if (place >= 1 && place <= staff.Tuning.Count && !taken.Contains(place))
            {
                (strings[index], frets[note]) = (place, Math.Clamp(StaffPitch.FretFor(staff, place, pitches[index]), 0, BarRules.HighestFret(staff)));
            }
            else
            {
                strings[index] = Enumerable.Range(1, staff.Tuning.Count).Where(number => !taken.Contains(number)).OrderBy(number => Math.Abs(number - place)).Cast<int?>().FirstOrDefault();
                frets[note] = 0;
            }
        }

        return frets;
    }

    /// <summary>Gives every note without a string one that is still free; a note stays without one when none is left.</summary>
    private static void ChooseFreeStrings(Beat beat, int[] pitches, int?[] strings, HashSet<int> reserved, Func<int, int, bool> holdsTrill)
    {
        var free = Enumerable.Range(0, pitches.Length).Where(index => strings[index] is null).ToList();
        if (free.Count == 0)
        {
            return;
        }

        var freePitches = free.Select(index => pitches[index]).ToList();
        var taken = strings.OfType<int>().Concat(reserved).ToHashSet();
        var chosen = StaffPitch.ChooseStrings(
            beat.Voice.Bar.Staff, freePitches, taken, StaffPitch.HandPositionBefore(beat), (place, number) => holdsTrill(free[place], number));
        for (int place = 0; place < free.Count; place++)
        {
            strings[free[place]] = chosen[place];
        }
    }

    private static void TakePlannedStrings(Beat beat, int?[] strings, Dictionary<Note, int> planned)
    {
        for (int index = 0; index < strings.Length; index++)
        {
            if (strings[index] is null && planned.TryGetValue(beat.Notes[index], out int chosen) && !strings.Contains(chosen))
            {
                strings[index] = chosen;
            }
        }
    }

    // A note's own string comes before a free choice, so bass and guitar lines keep their strings.
    private static void KeepStrings(Beat beat, int[] pitches, ClipStaff source, int?[] strings, HashSet<int> reserved, Func<int, int, bool> holdsTrill)
    {
        foreach (int index in Enumerable.Range(0, pitches.Length).Where(index => strings[index] is null).ToList())
        {
            var taken = strings.OfType<int>().Concat(reserved).ToHashSet();
            var kept = PastedStrings.KeptString(beat.Notes[index], pitches[index], source, taken);
            strings[index] = kept is { } found && holdsTrill(index, found) ? found : null;
        }
    }

    /// <summary>A held note stays on the string of the note it holds on from; null for every note that is not held.</summary>
    private static int?[] HeldStrings(Beat beat, int[] pitches)
    {
        var strings = new int?[pitches.Length];
        var before = BarRules.BeatBefore(beat);
        for (int index = 0; index < pitches.Length; index++)
        {
            if (beat.Notes[index].IsTieDestination)
            {
                var origin = before!.Notes.FirstOrDefault(note => (int)note.RealValue == pitches[index] && !strings.Contains((int)note.String));
                strings[index] = origin is null ? null : (int)origin.String;
            }
        }

        return strings;
    }

    /// <summary>Every pasted note must sound exactly like the note it was copied from (the song is finished again).</summary>
    private static string CheckPitches(List<(Beat Beat, int[] Pitches)> pasted)
    {
        // A muted note on a string has no pitch to compare.
        var wrong = pasted.FirstOrDefault(entry => entry.Beat.Notes
            .Where((note, index) => (int)note.RealValue != entry.Pitches[index] && !(entry.Beat.Voice.Bar.Staff.IsStringed && MovePlanner.IsDeadNote(note))).Any());
        return wrong.Beat is null ? "" : $"A note in bar {wrong.Beat.Voice.Bar.Index + 1} would not sound right, so nothing was pasted.";
    }
}

/// <summary>Deletes the selection: a selected beat becomes a rest of its length and a selected rest becomes empty space (DeleteBeatsCommand), a selected note is taken out of its chord (SingleNoteRemoval).</summary>
public sealed class DeleteSelectionCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private List<IEditCommand> applied = [];
    private readonly SlurFollowsDelete slurs = new();
    private readonly EmptyGraceBeats graces = new();
    private readonly SingleNoteRemoval singleRemoval = new();

    public string Description => "Delete selection";

    public EditResult Apply(Score score)
    {
        applied = [];
        if (items.Count == 0)
        {
            return EditResult.Refused("Nothing is selected.");
        }

        var widened = GraceNotesBefore.AddTo(score, items);
        // Looked for before any step, while the links still stand.
        var lostHammerOns = LostHammerOns.Of(widened.SelectMany(item => NotesOf(score, item)));

        // Single notes go first and whole beats become rests next: neither changes how many beats a bar has, so the
        // places stay right. Selected rests go last: they become empty space and the later beats of the bar keep their start.
        var wholeBeats = widened.Where(item => item.IsWholeBeat).Select(item => item.Position).Distinct().ToList();
        // An empty grace beat is no rest and no empty space: deleting it takes it out.
        var restBeats = wholeBeats.Where(position => Selection.Find(score, position) is { } beat && IsRemovableRest(beat)).ToList();
        // Empty space has nothing left to delete: it never refuses a selection that holds other beats.
        var spaceBeats = wholeBeats.Where(position => Selection.Find(score, position) is { IsEmpty: true, GraceType: GraceType.None }).ToList();
        // A rest of a tuplet stays as it is, or the group would not be whole.
        var tupletRests = wholeBeats.Where(position => Selection.Find(score, position) is { } beat && IsTupletRest(beat)).ToList();
        var noteBeats = wholeBeats.Except(restBeats).Except(spaceBeats).Except(tupletRests).ToList();
        var singleNotes = widened.Where(item => !item.IsWholeBeat && !wholeBeats.Contains(item.Position));
        var commands = new List<IEditCommand>();
        var removals = singleNotes.ToList();
        if (noteBeats.Count > 0)
        {
            commands.Add(DeleteBeatsCommand.LeaveRests(noteBeats, keepsEmptyGraceBeats: true));
        }

        if (restBeats.Count > 0)
        {
            commands.Add(DeleteBeatsCommand.LeaveSpace(restBeats));
        }

        if (commands.Count == 0 && removals.Count == 0 && tupletRests.Count > 0)
        {
            return EditResult.Refused("A rest inside a tuplet stays: it keeps the group whole.");
        }

        if (commands.Count == 0 && removals.Count == 0)
        {
            // Only empty space was selected: the delete says so, as before.
            commands.Add(DeleteBeatsCommand.LeaveRests(spaceBeats));
        }

        // Found before any step, while every place still names its beat.
        var touched = widened.Select(item => Selection.Find(score, item.Position)).OfType<Beat>().ToList();
        var changedBars = new SortedSet<int>();
        if (removals.Count > 0)
        {
            // All single notes in one step: one command for each note finished and drew its bar again for every note.
            var taken = singleRemoval.Apply(score, removals);
            if (!taken.Success)
            {
                return taken;
            }

            changedBars.UnionWith(taken.ChangedBars);
        }

        foreach (var command in commands)
        {
            var result = command.Apply(score);
            if (!result.Success)
            {
                Undo(score);
                return result;
            }

            applied.Add(command);
            changedBars.UnionWith(result.ChangedBars);
        }

        // Emptied grace beats go after every other step, so the places of the other selected beats stay right.
        changedBars.UnionWith(graces.TakeOut(touched));

        // A slur whose end note was deleted ends on the nearest note that is left.
        changedBars.UnionWith(slurs.Apply(score, widened.Select(item => item.Position)));
        return lostHammerOns.DropAndSay(EditResult.Done(changedBars.ToList()));
    }

    private static IEnumerable<Note> NotesOf(Score score, SelectedItem item)
    {
        var beat = Selection.Find(score, item.Position);
        if (beat is null)
        {
            return [];
        }

        return item.IsWholeBeat ? beat.Notes : new[] { Selection.NoteByKey(beat, item.NoteKey!.Value) }.OfType<Note>();
    }

    public void Undo(Score score)
    {
        slurs.Undo(score);
        graces.PutBack();
        foreach (var command in Enumerable.Reverse(applied))
        {
            command.Undo(score);
        }

        applied = [];
        singleRemoval.Undo();
    }

    /// <summary>A rest that can become empty space: not part of a tuplet (that group would break) and not an empty voice.</summary>
    private static bool IsRemovableRest(Beat beat) =>
        beat.Notes.Count == 0 && !beat.IsEmpty && beat.GraceType == GraceType.None && beat.TupletNumerator <= 1 && beat.TupletDenominator <= 1;

    /// <summary>A rest inside a tuplet: it keeps the group whole, so Delete leaves it.</summary>
    private static bool IsTupletRest(Beat beat) =>
        LengthenIntoGapsCommand.HasNothingToPlay(beat) && !beat.IsEmpty && beat.GraceType == GraceType.None && (beat.TupletNumerator > 1 || beat.TupletDenominator > 1);
}

/// <summary>Copy plus delete: Clipboard holds the copy after a successful Apply; the selection becomes rests.</summary>
public sealed class CutCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private DeleteSelectionCommand? delete;

    /// <summary>The copied music; null until Apply has worked.</summary>
    public ClipboardContent? Clipboard { get; private set; }

    public string Description => "Cut";

    public EditResult Apply(Score score)
    {
        // Widened once, before the copy, so Paste brings the grace notes back.
        var widened = GraceNotesBefore.AddTo(score, items);
        var copied = ClipboardContent.Copy(score, widened, out string problem);
        if (copied is null)
        {
            return EditResult.Refused(problem);
        }

        delete = new DeleteSelectionCommand(widened);
        var result = delete.Apply(score);
        if (result.Success)
        {
            Clipboard = copied;
        }

        return result;
    }

    public void Undo(Score score) => delete!.Undo(score);
}
