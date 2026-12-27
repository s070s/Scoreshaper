using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Paste between drum and melodic tracks (E2-0031, E2-0204, E2-0205, E2-0514, E2-0515): a rhythm becomes hits of one piece, drums become rests, kits are matched by number then name.</summary>
[Collection(AlphaTabCollection.Name)]
public class DrumPasteTests
{
    private const string Rhythm = "\\title \"T\" . \\track \"G\" :4 5.6 r 7.6.8 8.6.8 8.6.4 | \\track \"D\" \\instrument percussion :4 42 38 42 38 |";
    private const string TwoKits = "\\title \"T\" . \\track \"D1\" \\instrument percussion :4 36 38 42 38 | \\track \"D2\" \\instrument percussion :4 r r r r |";
    private const int Kick = 36;
    private const int Snare = 38;
    private const int Closed = 42;
    private const int NotInTheKit = 99;
    private const int FirstDrumTrack = 0;
    private const int SecondDrumTrack = 1;

    private static DrumPiece Piece(int sound) => new(DrumKit.NameOf(sound), sound);

    private static string BeatTexts(Score score, int track, int bar = 0) =>
        string.Join(",", score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats.Select(beat => beat.Notes.Count == 0 ? $"rest {beat.Duration}" : $"{MusicReader.SoundingPitch(beat.Notes[0])} {beat.Duration}"));

    private static ClipboardContent CopyOf(Score score, int track, int beats)
    {
        var copied = ClipboardContent.Copy(score, Enumerable.Range(0, beats).Select(beat => Beat(track, 0, beat)).ToList(), out string problem);
        Assert.Equal("", problem);
        return copied!;
    }

    private static Score RhythmSong() => WithStandardDrumList(TestSongs.FromAlphaTex(Rhythm));

    [Fact]
    public void AMelodicRhythm_BecomesHitsOfTheChosenPiece_AndItsRestsStayRests()
    {
        var score = RhythmSong();
        var paste = new PasteCommand(CopyOf(score, GuitarTrack, 5), new BeatPosition(DrumTrack, 0, 0, 0, 0), Piece(Kick));

        string applied = AssertKeptByASaveAndUndoneByUndo(score, paste, song => BeatTexts(song, DrumTrack));

        Assert.Equal("36 Quarter,rest Quarter,36 Eighth,36 Eighth,36 Quarter", applied);
    }

    [Fact]
    public void AMelodicChord_BecomesOneHit()
    {
        var score = WithStandardDrumList(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 (0.6 2.5 2.4).4 r.4 r.4 r.4 | \\track \"D\" \\instrument percussion :4 42 38 42 38 |"));

        Assert.True(new PasteCommand(CopyOf(score, GuitarTrack, 4), new BeatPosition(DrumTrack, 0, 0, 0, 0), Piece(Snare)).Apply(score).Success);

        Assert.Single(score.Tracks[DrumTrack].Staves[0].Bars[0].Voices[0].Beats[0].Notes);
        Assert.Equal("38 Quarter,rest Quarter,rest Quarter,rest Quarter", BeatTexts(score, DrumTrack));
    }

    [Fact]
    public void AMelodicPasteWithNoPiece_IsRefusedWithAPlainSentence_AndChangesNothing()
    {
        var score = RhythmSong();
        var before = EditTestHelper.SavedContent(score);

        var result = new PasteCommand(CopyOf(score, GuitarTrack, 5), new BeatPosition(DrumTrack, 0, 0, 0, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Choose the drum piece for the pasted rhythm first.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void APieceTheKitLacks_IsRefusedByName()
    {
        var score = TestSongs.FromAlphaTex(Rhythm);
        var before = EditTestHelper.SavedContent(score);

        var result = new PasteCommand(CopyOf(score, GuitarTrack, 5), new BeatPosition(DrumTrack, 0, 0, 0, 0), Piece(Kick)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal("Kick is not in this drum track's kit, so nothing was pasted.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void DrumBars_PastedIntoAGuitarTrack_AreRestsOfTheSameLengths()
    {
        var score = RhythmSong();
        var paste = new PasteCommand(CopyOf(score, DrumTrack, 4), new BeatPosition(GuitarTrack, 0, 0, 0, 0));

        string applied = AssertKeptByASaveAndUndoneByUndo(score, paste, song => BeatTexts(song, GuitarTrack));

        Assert.Equal("rest Quarter,rest Quarter,rest Quarter,rest Quarter", applied);
    }

    [Fact]
    public void DrumsPastedIntoAnotherKit_KeepTheirNumbers_WhenTheKitHasThemInAnotherOrder()
    {
        var score = WithStandardDrumList(TestSongs.FromAlphaTex(TwoKits), SecondDrumTrack);
        var paste = new PasteCommand(CopyOf(score, FirstDrumTrack, 4), new BeatPosition(SecondDrumTrack, 0, 0, 0, 0));

        string applied = AssertKeptByASaveAndUndoneByUndo(score, paste, song => BeatTexts(song, SecondDrumTrack));

        Assert.Equal("36 Quarter,38 Quarter,42 Quarter,38 Quarter", applied);
    }

    [Fact]
    public void ADrumThatHasNoNumberInTheKit_IsFoundByItsName()
    {
        var score = WithStandardDrumList(TestSongs.FromAlphaTex(TwoKits), SecondDrumTrack);
        var kit = KitMap.Read(score.Tracks[SecondDrumTrack]).DistinctBy(piece => piece.Sound).Select(piece => piece.Sound == Kick ? piece with { Sound = NotInTheKit } : piece).ToList();
        var set = new SetKitMapCommand(SecondDrumTrack, kit).Apply(score);
        Assert.True(set.Success, set.Message);

        Assert.True(new PasteCommand(CopyOf(score, FirstDrumTrack, 4), new BeatPosition(SecondDrumTrack, 0, 0, 0, 0)).Apply(score).Success);

        Assert.Equal("99 Quarter,38 Quarter,42 Quarter,38 Quarter", BeatTexts(score, SecondDrumTrack));
    }

    [Fact]
    public void ADrumTheKitLacks_RefusesThePaste_NamingEveryMissingDrum_AndChangesNothing()
    {
        var score = WithStandardDrumList(TestSongs.FromAlphaTex(TwoKits), SecondDrumTrack);
        var kit = KitMap.Read(score.Tracks[SecondDrumTrack]).DistinctBy(piece => piece.Sound).Where(piece => piece.Sound is not (Kick or Closed)).ToList();
        var set = new SetKitMapCommand(SecondDrumTrack, kit).Apply(score);
        Assert.True(set.Success, set.Message);
        var before = EditTestHelper.SavedContent(score);

        var result = new PasteCommand(CopyOf(score, FirstDrumTrack, 4), new BeatPosition(SecondDrumTrack, 0, 0, 0, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.Contains("kick", result.Message);
        Assert.Contains("closed hi-hat", result.Message);
        Assert.DoesNotContain("snare", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ARimShot_KeepsItsDrumWhenPastedIntoAnotherKit()
    {
        var score = WithStandardDrumList(TestSongs.FromAlphaTex(TwoKits), FirstDrumTrack, SecondDrumTrack);
        Assert.True(new RimShotCommand(Beats(FirstDrumTrack, 1), isOn: true).Apply(score).Success);

        Assert.True(new PasteCommand(CopyOf(score, FirstDrumTrack, 4), new BeatPosition(SecondDrumTrack, 0, 0, 0, 0)).Apply(score).Success);

        Assert.True(RimShots.IsRimShotHit(NoteAt(score, SecondDrumTrack, 1)));
        Assert.False(RimShots.IsRimShotHit(NoteAt(score, SecondDrumTrack, 3)));
    }

    [Fact]
    public void ThePasteKey_AsksForThePiece_OnlyForAMelodicRhythmIntoADrumTrack()
    {
        var screen = new EditorScreen(new EditorSong(RhythmSong(), "", SongPlace.New, [], []));
        var asked = new List<int>();
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen))
        {
            Clipboard = CopyOf(screen.Score, GuitarTrack, 5),
            ChoosePiece = pieces =>
            {
                asked.Add(pieces.Count);
                return pieces.First(piece => piece.Sound == Kick);
            },
        };
        var paste = EditorKeys.All.First(row => row.Action == EditorAction.Paste);

        screen.Cursor.GoToBar(0, GuitarTrack);
        Assert.True(keys.Do(paste, "V").Success);
        Assert.Empty(asked);

        screen.Cursor.GoToBar(0, DrumTrack);
        Assert.True(keys.Do(paste, "V").Success);
        Assert.Equal([18], asked);
        Assert.Equal("36 Quarter,rest Quarter,36 Eighth,36 Eighth,36 Quarter", BeatTexts(screen.Score, DrumTrack));
        Assert.True(screen.Undo().Success);
        Assert.Equal("42 Quarter,38 Quarter,42 Quarter,38 Quarter", BeatTexts(screen.Score, DrumTrack));
    }

    [Fact]
    public void CancellingThePieceDialog_ChangesNothing_AndWithNoDialogThePasteIsRefused()
    {
        var screen = new EditorScreen(new EditorSong(RhythmSong(), "", SongPlace.New, [], []));
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen)) { Clipboard = CopyOf(screen.Score, GuitarTrack, 5), ChoosePiece = _ => null };
        var paste = EditorKeys.All.First(row => row.Action == EditorAction.Paste);
        screen.Cursor.GoToBar(0, DrumTrack);

        var cancelled = keys.Do(paste, "V");
        keys.ChoosePiece = null;
        var unasked = keys.Do(paste, "V");

        Assert.True(cancelled.Success);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.False(unasked.Success);
        Assert.Equal("Choose the drum piece for the pasted rhythm first.", unasked.Message);
    }

    [Fact]
    public void ThePieceDialog_OpensOnTheLastChoice_AndKeepsIt()
    {
        using var folder = new TempFolder("pastepiece");
        var screen = new EditorScreen(new EditorSong(RhythmSong(), "", SongPlace.New, [], []));
        var pieces = DrumKit.PiecesOf(screen.Score.Tracks[DrumTrack].Staves[0]);
        var shown = new List<string>();
        string answer = "Ride";
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            shown.Add(request.Values.Text(PastePieceChooser.PieceKey));
            return answer.Length == 0 ? null : request.Values.With(PastePieceChooser.PieceKey, answer);
        });

        var first = PastePieceChooser.Choose(pieces, runner, screen);
        answer = "Cowbell";
        var second = PastePieceChooser.Choose(pieces, runner, screen);
        answer = "";
        var cancelled = PastePieceChooser.Choose(pieces, runner, screen);

        Assert.Equal(["Snare", "Ride", "Cowbell"], shown);
        Assert.Equal("Ride", first!.Name);
        Assert.Equal("Cowbell", second!.Name);
        Assert.Null(cancelled);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    private const string BassAndDrums = "\\title \"T\" . \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 3.3 5.3 3.3 5.3 |"
        + " \\track \"Drums\" \\instrument percussion :4 36 38 36 38 |";

    private const string GuitarTrackText = "\\track \"Guitar\" \\instrument 25 :4 3.6 r r r | ";
    private const string BassTrackText = "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 r r r r | ";
    private const string PianoTrackText = "\\track \"Piano\" \\instrument 0 :4 c4 d4 e4 f4 | ";
    private const string DrumTrackText = "\\track \"Drums\" \\instrument percussion :4 r r r r | ";

    private static ClipboardContent BassAndDrumBar(string song)
    {
        var source = WithStandardDrumList(TestSongs.FromAlphaTex(song), 1);
        var items = Enumerable.Range(0, 4).SelectMany(beat => new[] { Beat(0, 0, beat), Beat(1, 0, beat) }).ToList();
        var copied = ClipboardContent.Copy(source, items, out string problem);
        Assert.Equal("", problem);
        return copied!;
    }

    private static Score Band(string tracks, int drumTrack) => WithStandardDrumList(TestSongs.FromAlphaTex("\\title \"B\" . " + tracks), drumTrack);

    private static void AssertRefused(Score score, ClipboardContent copied, int cursorTrack, string sentence)
    {
        var before = EditTestHelper.SavedContent(score);

        var result = new PasteCommand(copied, new BeatPosition(cursorTrack, 0, 0, 0, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void BassAndDrums_WhoseDrumsWouldLandOnThePiano_AreRefused()
    {
        var score = Band(GuitarTrackText + BassTrackText + PianoTrackText + DrumTrackText, 3);

        AssertRefused(score, BassAndDrumBar(BassAndDrums), 1, "The copied drums would land on track 3 (Piano) and become rests, so nothing was pasted. "
            + "Copy and paste the drums on their own, or move the drum track directly under the bass first.");
    }

    [Fact]
    public void TheAdviceNamesTheTrackBefore_WhenThatIsNoBass()
    {
        var score = Band(GuitarTrackText + PianoTrackText + DrumTrackText, 2);

        AssertRefused(score, BassAndDrumBar(BassAndDrums), 0, "The copied drums would land on track 2 (Piano) and become rests, so nothing was pasted. "
            + "Copy and paste the drums on their own, or move the drum track directly under the track before it first.");
    }

    [Fact]
    public void BassAndDrums_OntoBassAndDrums_KeepAllNotesAndHits()
    {
        var score = Band(GuitarTrackText + BassTrackText + DrumTrackText + PianoTrackText, 2);
        var paste = new PasteCommand(BassAndDrumBar(BassAndDrums), new BeatPosition(1, 0, 0, 0, 0));

        string applied = AssertKeptByASaveAndUndoneByUndo(score, paste, song => $"{BeatTexts(song, 1)};{BeatTexts(song, 2)}");

        Assert.Equal("36 Quarter,38 Quarter,36 Quarter,38 Quarter", applied.Split(';')[1]);
        Assert.DoesNotContain("rest", applied);
    }

    [Fact]
    public void BassWithDrumsThatOnlyRest_IsPasted()
    {
        var score = Band(GuitarTrackText + BassTrackText + PianoTrackText + DrumTrackText, 3);
        var silent = BassAndDrumBar(BassAndDrums.Replace("36 38 36 38", "r r r r", StringComparison.Ordinal));

        var result = new PasteCommand(silent, new BeatPosition(1, 0, 0, 0, 0)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain("drums", result.Message);
    }

    [Fact]
    public void DrumsAlone_OntoAPiano_BecomeRests_AndTheResultSaysSo()
    {
        var score = Band(GuitarTrackText + BassTrackText + PianoTrackText + DrumTrackText, 3);
        var source = WithStandardDrumList(TestSongs.FromAlphaTex(BassAndDrums), 1);
        var before = EditTestHelper.SavedContent(score);
        var paste = new PasteCommand(CopyOf(source, 1, 4), new BeatPosition(2, 0, 0, 0, 0));

        var result = paste.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal("The drums became rests, because track 3 is not a drum track.", result.Message);
        Assert.Equal("rest Quarter,rest Quarter,rest Quarter,rest Quarter", BeatTexts(score, 2));
        paste.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }
}
