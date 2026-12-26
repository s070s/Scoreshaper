using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A grace note or flam belongs to the note behind it: it goes when that note goes, and nothing moves the note away from it.</summary>
public class GraceGoesWithNoteTests
{
    private const string OneGrace = "1.6.4 3.6.32{gr} 5.6.8 6.6.8 7.6.2 |";
    private const string Chord = "1.6.4 3.6.32{gr} (5.6 5.5).8 6.6.8 7.6.2 |";
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 :32 38{gr} :4 (36 38) 42 42 |";
    private const string TwoVoices = "\\title \"T\" . :4 1.1 1.1 1.1.2 | r.1 | \\voice 3.6.32{gr} 3.6.4 r.4 r.2 | r.1 |";
    private const string Refusal = "The first selected note has a grace note before it: delete the grace note first.";

    private static IList<Beat> Beats(Score score, int bar = 0, int voice = 0) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats;

    private static int Graces(Score score, int voice = 0) => Beats(score, 0, voice).Count(beat => beat.GraceType != GraceType.None);

    private static SelectedItem Whole(int beat, int voice = 0) => new(new BeatPosition(0, 0, 0, voice, beat), null);

    private static EditorScreen Screen(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    [Theory]
    [InlineData("1.6.4 3.6.32{gr} 5.6.4 6.6.4 7.6.4 |", 2)]
    [InlineData("1.6.4 3.6.32{gr} 4.6.32{gr} 5.6.4 6.6.4 7.6.4 |", 3)]
    [InlineData("1.6.4 3.6.32{gr ob} 5.6.4 6.6.4 7.6.4 |", 2)]
    public void Delete_TakesTheGraceNotesAlong_AndUndoGivesTheSameSong(string bars, int main)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));

        var result = new DeleteSelectionCommand([Whole(main)]).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, Graces(score));
        Assert.Equal(4, Beats(score).Count);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song(bars)), new DeleteSelectionCommand([Whole(main)]));
    }

    [Fact]
    public void Delete_OfOneNoteOfAChord_KeepsTheGraceNote()
    {
        var score = TestSongs.FromAlphaTex(Song(Chord));

        Assert.True(new DeleteSelectionCommand([new SelectedItem(Beat(0, 2), LowestString)]).Apply(score).Success);

        Assert.Equal(1, Graces(score));
    }

    [Fact]
    public void ANewFretOverTheNote_KeepsTheGraceNote()
    {
        var score = TestSongs.FromAlphaTex(Song(OneGrace));

        Assert.True(new SetFretCommand(Beat(0, 2), LowestString, 9).Apply(score).Success);

        Assert.Equal(1, Graces(score));
    }

    [Fact]
    public void CutAndPasteOfTheMainNote_BringsTheGraceNoteAlong()
    {
        var score = TestSongs.FromAlphaTex(Song("1.6.4 3.6.32{gr} 5.6.4 6.6.4 7.6.4 | r.1 |"));
        var cut = new CutCommand([Whole(2)]);

        Assert.True(cut.Apply(score).Success);
        Assert.Equal(0, Graces(score));
        var pasted = new PasteCommand(cut.Clipboard!, Beat(1, 0)).Apply(score);

        Assert.True(pasted.Success, pasted.Message);
        Assert.Single(Beats(score, 1), beat => beat.GraceType != GraceType.None);
    }

    [Fact]
    public void TheRestButtonWithASelection_TakesTheGraceNoteAlong()
    {
        var screen = Screen(Song(OneGrace));
        screen.Selection.SelectBeat(Beats(screen.Score)[2]);

        var result = new EditorToolbar(screen).Rest();

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, Graces(screen.Score));
    }

    // With the length 1/4 the eighth is silenced where it stands; the quarter is replaced by a typed rest.
    [Theory]
    [InlineData("1.6.4 3.6.32{gr} 5.6.8 6.6.8 7.6.2 |", 2)]
    [InlineData("1.6.4 3.6.32{gr} 4.6.32{gr} 5.6.8 6.6.8 7.6.2 |", 3)]
    [InlineData("1.6.4 3.6.32{gr} 5.6.4 7.6.2 |", 2)]
    public void TheRestKey_TakesTheGraceNotesAlong_AndGoesToTheNextBeat_InOneUndoStep(string bars, int main)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));
        var history = new EditHistory(score);
        var cursor = new EditorCursor(score, 0, StaffKind.Tab, 0, main, LowestString, 45);
        var entry = new NoteEntry(score, history, cursor, TimeProvider.System);
        var before = EditTestHelper.SavedContent(score);

        var result = entry.EnterRest();

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, Graces(score));
        Assert.Empty(Beats(score)[1].Notes);
        Assert.Equal(2, cursor.Beat);
        history.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData(38, 0)]
    [InlineData(36, 1)]
    public void TheDrumPane_TakesTheFlamAlongOnlyWithItsDrum(int sound, int gracesLeft)
    {
        var screen = Screen(Drums);
        screen.Cursor.NextBeat();
        screen.Cursor.NextBeat();

        var result = PaneEntry.ToggleDrum(screen, sound);

        Assert.True(result.Success, result.Message);
        Assert.Equal(gracesLeft, Graces(screen.Score));
    }

    [Fact]
    public void Soloize_TakesTheGraceNoteOfANoteItTakesAway_AndUndoGivesItBack()
    {
        static SoloizeCommand Command() => new([Whole(0), Whole(1, voice: 1)], SoloizeKeep.Highest);
        var score = TestSongs.FromAlphaTex(TwoVoices);

        var result = Command().Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(0, Graces(score, voice: 1));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(TwoVoices), Command());
    }

    [Fact]
    public void MergeVoices_LeavesABeatWithAGraceNoteInItsVoice()
    {
        var score = TestSongs.FromAlphaTex(TwoVoices);

        new MergeVoicesCommand([Whole(0), Whole(1, voice: 1)]).Apply(score);

        Assert.Single(Beats(score)[0].Notes);
        Assert.Single(Beats(score, 0, voice: 1)[1].Notes);
    }

    [Fact]
    public void DisplaceAndRetrograde_FromTheNoteBehindAGraceNote_AreRefused()
    {
        List<SelectedItem> fromTheMainNote = [Whole(2), Whole(3)];

        AssertRefused(Song(OneGrace), new DisplaceCommand(fromTheMainNote, 480, DisplaceEdge.Wrap), Refusal);
        AssertRefused(Song(OneGrace), new RetrogradeCommand(fromTheMainNote), Refusal);
    }

    [Fact]
    public void CloseGaps_FromTheNoteBehindAGraceNote_IsNotRefusedForIt()
    {
        var score = TestSongs.FromAlphaTex(Song(OneGrace));

        var result = new CloseGapsCommand([Whole(2), Whole(3)]).Apply(score);

        Assert.NotEqual(Refusal, result.Message);
    }
}
