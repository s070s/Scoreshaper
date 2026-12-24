using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Validation;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class ClipboardTests
{
    private const string Header = "\\title \"T\" . ";
    private const string TrackA = "\\track \"A\" :4 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 | ";
    private const string TrackB = "\\track \"B\" :4 2.6.4 2.6.4 2.6.4 2.6.4 | r.4 r.4 r.4 r.4 | ";
    private const string TrackC = "\\track \"C\" :4 3.6.4 3.6.4 3.6.4 3.6.4 | r.4 r.4 r.4 r.4 | ";
    private const string TwoBars = "0.6.4 2.6.8 3.6.8 5.6.4 0.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
    private const string Chords = "\\title \"T\" . :4 (0.6 2.5) 3.6 5.6 0.6 | 7.6 7.6 7.6 7.6 |";
    private static readonly int[] Ukulele = [67, 60, 64, 69];
    private static readonly int[] DropD = [38, 45, 50, 55, 59, 64];

    private static SelectedItem Whole(int track, int bar, int beat) => new(new BeatPosition(track, 0, bar, 0, beat), null);

    private static List<SelectedItem> WholeBar(int track, int bar, int beats) => Enumerable.Range(0, beats).Select(beat => Whole(track, bar, beat)).ToList();

    private static PasteCommand PasteOf(string song, List<SelectedItem> items, BeatPosition cursor)
    {
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(song), items, out string problem);
        Assert.Equal("", problem);
        return new PasteCommand(copied!, cursor);
    }

    private static void ProvePaste(string song, List<SelectedItem> items, BeatPosition cursor, string expectedSong)
    {
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), PasteOf(song, items, cursor), expectedSong);
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(song), PasteOf(song, items, cursor));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), PasteOf(song, items, cursor));
    }

    private static void AssertRefusedWith(string song, PasteCommand command, string startOfSentence)
    {
        var score = TestSongs.FromAlphaTex(song);
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.False(result.Success);
        Assert.StartsWith(startOfSentence, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Paste_InOneTrack_KeepsNotesAndLengthsOverTheBeatsItCovers()
    {
        const string song = "\\title \"T\" . :4 0.6.4 2.6.8 3.6.8 5.6.4 0.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
        ProvePaste(song, [Whole(0, 0, 1), Whole(0, 0, 2)], new BeatPosition(0, 0, 1, 0, 1),
            Song("0.6.4 2.6.8 3.6.8 5.6.4 0.6.4 | 7.6.4 2.6.8 3.6.8 7.6.4 7.6.4 |"));
    }

    [Fact]
    public void Paste_LeavesRestsWhenTheCopyIsShorterThanTheBeatsItCovers()
    {
        // One eighth over a quarter: the other eighth of the quarter becomes a rest, so later notes keep their time.
        const string song = "\\title \"T\" . :4 0.6.8 2.6.8 3.6.4 5.6.2 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
        ProvePaste(song, [Whole(0, 0, 0)], new BeatPosition(0, 0, 1, 0, 2), Song("0.6.8 2.6.8 3.6.4 5.6.2 | 7.6.4 7.6.4 0.6.8 r.8 7.6.4 |"));
    }

    [Fact]
    public void Paste_PastTheEnd_AddsBarsAndUndoTakesThemAway()
    {
        const string song = "\\title \"T\" . :4 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
        ProvePaste(song, [.. WholeBar(0, 0, 4), .. WholeBar(0, 1, 4)], new BeatPosition(0, 0, 1, 0, 0),
            Song("0.6.4 2.6.4 3.6.4 5.6.4 | 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |"));
    }

    [Fact]
    public void Paste_AcrossTracks_PutsEachCopiedTrackOnTheNextTrack()
    {
        const string song = Header + TrackA + TrackB + TrackC;
        const string expected = Header + TrackA + "\\track \"B\" :4 2.6.4 2.6.4 2.6.4 2.6.4 | 0.6.4 2.6.4 3.6.4 5.6.4 | "
            + "\\track \"C\" :4 3.6.4 3.6.4 3.6.4 3.6.4 | 2.6.4 2.6.4 2.6.4 2.6.4 | ";
        var items = new List<SelectedItem>([.. WholeBar(0, 0, 4), .. WholeBar(1, 0, 4)]);

        ProvePaste(song, items, new BeatPosition(1, 0, 1, 0, 0), expected);
    }

    [Fact]
    public void Paste_IntoOtherStrings_KeepsEveryPitchAndSavesTheSame()
    {
        const string song = Header + TrackA + "\\track \"B\" :4 r.4 r.4 r.4 r.4 | r.4 r.4 r.4 r.4 | ";
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(new SetTuningCommand(1, DropD, 0, TuningKeep.Sound).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(song), WholeBar(0, 0, 4), out _);

        var command = new PasteCommand(copied!, new BeatPosition(1, 0, 1, 0, 0));
        Assert.True(command.Apply(score).Success);

        var pitches = score.Tracks[1].Staves[0].Bars[1].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue);
        Assert.Equal([40, 42, 43, 45], pitches);
        var content = new ExpectedContent(score.MasterBars.Count, score.Tracks.Count, ScoreFacts.CountNotes(score));
        Assert.Equal("", OutputValidator.CheckGuitarPro(GuitarProWriter.ToBytes(score), content, out _));
        Assert.Equal(EditTestHelper.NoteFacts(score), EditTestHelper.NoteFacts(ScoreReader.Load(GuitarProWriter.ToBytes(score))));

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Paste_ANoteTheTrackCannotPlay_IsRefusedNamingTheBarAndChangesNothing()
    {
        const string song = Header + TrackA + "\\track \"B\" :4 r.4 r.4 r.4 r.4 | r.4 r.4 r.4 r.4 | ";
        var score = TestSongs.FromAlphaTex(song);
        Assert.True(new SetTuningCommand(1, Ukulele, 0, TuningKeep.Sound).Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(song), WholeBar(0, 0, 4), out _);

        var result = new PasteCommand(copied!, new BeatPosition(1, 0, 1, 0, 0)).Apply(score);

        Assert.False(result.Success);
        Assert.StartsWith("Bar 2: the note", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Paste_MoreThanTheBarHolds_IsRefusedAndChangesNothing()
    {
        const string song = "\\title \"T\" . :4 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
        AssertRefused(song, PasteOf(song, WholeBar(0, 0, 4), new BeatPosition(0, 0, 1, 0, 2)), "Bar 2 is full: shorten a note first.");
    }

    [Fact]
    public void Paste_OnTheTrackAfterTheLastOne_IsRefused()
    {
        const string song = "\\title \"T\" . :4 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
        AssertRefusedWith(song, PasteOf(song, WholeBar(0, 0, 2), new BeatPosition(1, 0, 1, 0, 0)), "There is no such beat");
    }

    [Fact]
    public void Copy_KeepsTheSelectedBeatsAcrossBars()
    {
        var items = new List<SelectedItem> { new(new BeatPosition(0, 0, 0, 0, 0), 1), Whole(0, 0, 1), Whole(0, 1, 0) };

        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(Chords), items, out string problem);

        Assert.Equal("", problem);
        Assert.Equal((1, 2, 3), (copied!.TrackCount, copied.BarCount, copied.BeatCount));
    }

    [Fact]
    public void Copy_WithNothingSelected_GivesNoClipboardAndAPlainSentence()
    {
        var copied = ClipboardContent.Copy(TestSongs.FromAlphaTex(Song(TwoBars)), [], out string problem);

        Assert.Null(copied);
        Assert.Equal("Select notes or rests to copy first.", problem);
    }

    [Fact]
    public void Cut_LeavesRestsKeepsTheCopyAndUndoGivesTheSongBack()
    {
        const string song = "\\title \"T\" . :4 0.6.4 2.6.4 3.6.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |";
        var items = new List<SelectedItem> { Whole(0, 0, 1), Whole(0, 0, 2) };
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), new CutCommand(items), Song("0.6.4 r.4 r.4 5.6.4 | 7.6.4 7.6.4 7.6.4 7.6.4 |"));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new CutCommand(items));

        var score = TestSongs.FromAlphaTex(song);
        var notesBefore = EditTestHelper.NoteFacts(score);
        var cut = new CutCommand(items);
        Assert.Null(cut.Clipboard);
        Assert.True(cut.Apply(score).Success);
        Assert.Equal(2, cut.Clipboard!.BeatCount);
        Assert.True(new PasteCommand(cut.Clipboard!, new BeatPosition(0, 0, 0, 0, 1)).Apply(score).Success);
        Assert.Equal(notesBefore, EditTestHelper.NoteFacts(score));
    }

    [Fact]
    public void Delete_TurnsBeatsIntoRestsAndTakesSingleNotesOutOfChords()
    {
        const string song = "\\title \"T\" . :4 (0.6 2.5) 3.6 5.6 0.6 | 7.6 7.6 7.6 7.6 |";
        var items = new List<SelectedItem> { new(new BeatPosition(0, 0, 0, 0, 0), 1), Whole(0, 0, 2) };

        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), new DeleteSelectionCommand(items), Song("2.5 3.6 r 0.6 | 7.6 7.6 7.6 7.6 |"));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new DeleteSelectionCommand(items));
    }

    [Fact]
    public void Delete_ARestBecomesEmptySpace_TheLaterNotesOfTheBarKeepTheirStart()
    {
        const string song = Header + ":4 0.6 r 2.6 3.6 | 7.6 7.6 7.6 7.6 |";

        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), new DeleteSelectionCommand([Whole(0, 0, 1)]), Song("0.6 r 2.6 3.6 | 7.6 7.6 7.6 7.6 |"));
        // A note and a rest together: the note becomes a rest where it is, the rest becomes empty space.
        EditTestHelper.AssertSavedAs(TestSongs.FromAlphaTex(song), new DeleteSelectionCommand([Whole(0, 0, 0), Whole(0, 0, 1)]),
            Song("r r 2.6 3.6 | 7.6 7.6 7.6 7.6 |"));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), new DeleteSelectionCommand([Whole(0, 0, 0), Whole(0, 0, 1)]));
    }

    [Fact]
    public void Delete_OneNoteOfADrumChord_LeavesTheOtherHit()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"Drums\" \\instrument percussion :4 (36 42) 38 42 38 |");
        var beat = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        var kept = beat.Notes[0];
        var removed = beat.Notes[1];
        var command = new DeleteSelectionCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), (int)removed.RealValue)]);

        Assert.True(command.Apply(score).Success);

        var after = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        Assert.Equal([(int)kept.RealValue], after.Notes.Select(note => (int)note.RealValue));
    }

    private const string Plain = "0.6 2.6 3.6 0.6 |";

    private static SelectedItem OnString(int beat) => new(new BeatPosition(0, 0, 0, 0, beat), 1);

    [Theory]
    [InlineData("{gr}")]
    [InlineData("{gr ob}")]
    public void Delete_AGraceNote_TakesItsBeatOut_ByBeatByNoteAndByEveryDelete(string grace)
    {
        string song = Song($"0.6 2.6 1.6.8{grace} 3.6.4 0.6 |");
        Func<IEditCommand>[] deletes =
        [
            () => new DeleteSelectionCommand([Whole(0, 0, 2)]),
            () => new DeleteSelectionCommand([OnString(2)]),
            () => new CutCommand([Whole(0, 0, 2)]),
            () => new RemoveNoteCommand(new BeatPosition(0, 0, 0, 0, 2), 1),
            () => DeleteBeatsCommand.LeaveRests([new BeatPosition(0, 0, 0, 0, 2)]),
        ];

        foreach (var delete in deletes)
        {
            AssertProven(song, delete, Plain);
        }
    }

    [Fact]
    public void Delete_OneOrBothOfTwoGraceNotes_AndTheBeatsBehindKeepTheirPlaces()
    {
        string song = Song("0.6 2.6 1.6.8{gr} 4.6.8{gr} 3.6.4 0.6 |");

        AssertProven(song, () => new DeleteSelectionCommand([Whole(0, 0, 2), Whole(0, 0, 3)]), Plain);
        AssertProven(song, () => new DeleteSelectionCommand([OnString(2), OnString(3)]), Plain);
        AssertProven(song, () => new DeleteSelectionCommand([Whole(0, 0, 2)]), "0.6 2.6 4.6.8{gr} 3.6.4 0.6 |");
        AssertProven(song, () => new DeleteSelectionCommand([OnString(2), OnString(5)]), "0.6 2.6 4.6.8{gr} 3.6.4 r |");
    }

    [Fact]
    public void Delete_AGraceNoteThenCloseGapsWorks()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 r 1.6.8{gr} 3.6.4 0.6 |"));
        Assert.True(new DeleteSelectionCommand([Whole(0, 0, 2)]).Apply(score).Success);

        var result = new CloseGapsCommand([Whole(0, 0, 0), Whole(0, 0, 1), Whole(0, 0, 2)]).Apply(score);

        Assert.True(result.Success, result.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Delete_AnEmptyGraceBeatOfAnOpenedSong_TakesItOut(bool isEmpty)
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 1.6.8{gr} 3.6.4 0.6 |"));
        var grace = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2];
        grace.RemoveNote(grace.Notes[0]);
        grace.IsEmpty = isEmpty;
        var before = EditTestHelper.SavedContent(score);
        var delete = new DeleteSelectionCommand([Whole(0, 0, 2)]);

        var result = delete.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(4, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count);
        delete.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void Delete_AGraceNoteWithATextAndASoundChange_HandsThemToTheNoteBehind()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 1.6.8{gr} 3.6.4 0.6 |"));
        var grace = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2];
        grace.Text = "soft";
        grace.Automations.Add(new Automation { Type = AutomationType.Instrument, Value = 27, IsVisible = true, RatioPosition = 0.5 });
        var before = EditTestHelper.SavedContent(score);
        var delete = new DeleteSelectionCommand([OnString(2)]);

        var result = delete.Apply(score);

        Assert.True(result.Success, result.Message);
        var main = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2];
        Assert.Equal("soft", main.Text);
        Assert.Equal(27, main.Automations.Single(automation => automation.Type == AutomationType.Instrument).Value);
        delete.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void NewPartOfAMainNoteWithoutItsGraceNote_HasNoEmptyGraceBeat()
    {
        var score = TestSongs.FromAlphaTex(Song("0.6 2.6 1.6.8{gr} 3.6.4 0.6 |"));

        var part = NewPart.Build(score, [Whole(0, 0, 3)], out string problem);

        Assert.Equal("", problem);
        Assert.DoesNotContain(part!.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => beat.GraceType != GraceType.None);
        Assert.Contains(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats, beat => beat.GraceType != GraceType.None);
    }
}
