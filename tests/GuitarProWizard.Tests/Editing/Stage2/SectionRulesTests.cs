using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>What happens to the markers of bars when bars are inserted, deleted, copied or rebuilt, and the read-only Section line of the Details panel.</summary>
[Collection(AlphaTabCollection.Name)]
public class SectionRulesTests
{
    private const string FourBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private static Score Song() => TestSongs.FromAlphaTex(FourBars);

    private static EditorScreen Open() => new(new EditorSong(Song(), "", SongPlace.New, [], []));

    private static string Markers(Score score) => string.Join(";", score.MasterBars.Where(bar => !SectionMarker.Of(bar).IsEmpty).Select(bar =>
    {
        var marker = SectionMarker.Of(bar);
        return $"bar {bar.Index + 1}: {marker.Letter}/{marker.Name}/{string.Join("+", marker.SignWords)}";
    }));

    private static void Mark(Score score, int bar, SectionMarker marker) => Assert.True(new SetSectionCommand(bar, marker).Apply(score).Success);

    private static List<SelectedItem> WholeBar(int bar, int beats = 4) => [.. Enumerable.Range(0, beats).Select(beat => Beat(GuitarTrack, bar, beat))];

    [Fact]
    public void InsertingABarBeforeAMarker_LeavesTheMarkerOnItsBar()
    {
        var score = Song();
        Mark(score, 1, new SectionMarker("A", "Verse"));
        var insert = new InsertBarsCommand(1, 2);

        Assert.True(insert.Apply(score).Success);

        Assert.Equal("bar 4: A/Verse/", Markers(score));
        insert.Undo(score);
        Assert.Equal("bar 2: A/Verse/", Markers(score));
    }

    [Fact]
    public void DeletingABar_TakesItsMarkerWithIt_AndUndoBringsItBack()
    {
        var score = Song();
        Mark(score, 1, new SectionMarker("A", "Verse"));
        Mark(score, 2, new SectionMarker("B", "Chorus"));
        var delete = new DeleteBarsCommand(1, 1);

        var result = delete.Apply(score);

        Assert.True(result.Success);
        Assert.Equal("", result.Message);
        Assert.Equal("bar 2: B/Chorus/", Markers(score));
        delete.Undo(score);
        Assert.Equal("bar 2: A/Verse/;bar 3: B/Chorus/", Markers(score));
    }

    [Fact]
    public void DeletingTheBarWithTheSegno_NamesTheJumpsThatNowFail_AndStillDeletes()
    {
        var score = Song();
        Mark(score, 0, new SectionMarker("", "", Segno: true));
        score.MasterBars[2].AddDirection(Direction.JumpDalSegno);
        var delete = new DeleteBarsCommand(0, 0);

        var result = delete.Apply(score);

        Assert.True(result.Success);
        Assert.Equal("The marker went with the bar. These jumps now fail: D.S. needs a Segno earlier in the song (bar 2).", result.Message);
        Assert.Equal("", Markers(score));
        delete.Undo(score);
        Assert.Equal("bar 1: //Segno", Markers(score));
    }

    [Fact]
    public void ACopiedBar_BringsItsLetterNameCodaAndDoubleCoda_ButNotFineOrSegno()
    {
        var screen = Open();
        Mark(screen.Score, 0, new SectionMarker("A", "Verse", Segno: true, Coda: true, Fine: true, DoubleCoda: true));
        var copied = ClipboardContent.Copy(screen.Score, WholeBar(0), out string problem)!;
        Assert.Equal("", problem);
        var paste = new PasteCommand(copied, new BeatPosition(GuitarTrack, 0, 2, 0, 0));

        Assert.True(screen.Apply(paste).Success);

        Assert.Equal("bar 1: A/Verse/Segno+Coda+Fine+Double Coda;bar 3: A/Verse/Coda+Double Coda", Markers(screen.Score));
        Assert.True(screen.Undo().Success);
        Assert.Equal("bar 1: A/Verse/Segno+Coda+Fine+Double Coda", Markers(screen.Score));
    }

    [Fact]
    public void APartOfABar_BringsNoMarker_AndAPasteNeverReplacesTheMarkerOfItsTargetBar()
    {
        var score = Song();
        Mark(score, 0, new SectionMarker("A", "Verse"));
        Mark(score, 2, new SectionMarker("B", "Chorus"));

        var part = ClipboardContent.Copy(score, WholeBar(0, 2), out _)!;
        Assert.True(new PasteCommand(part, new BeatPosition(GuitarTrack, 0, 1, 0, 0)).Apply(score).Success);
        var whole = ClipboardContent.Copy(score, WholeBar(0), out _)!;
        Assert.True(new PasteCommand(whole, new BeatPosition(GuitarTrack, 0, 2, 0, 0)).Apply(score).Success);

        Assert.Equal("bar 1: A/Verse/;bar 3: B/Chorus/", Markers(score));
    }

    [Fact]
    public void ANewTimeSignature_KeepsEachMarkerAtTheSameMusicalPosition_AndUndoPutsThemBack()
    {
        var score = Song();
        Mark(score, 2, new SectionMarker("B", "Chorus"));
        Mark(score, 3, new SectionMarker("C", "Outro"));
        var change = new TimeSignatureCommand(0, 2, 4);

        Assert.True(change.Apply(score).Success);

        // 4/4 bars of 4 quarters become 2/4 bars: the old bar 3 starts at quarter 8 (new bar 5), the old bar 4 at quarter 12 (new bar 7).
        Assert.Equal("bar 5: B/Chorus/;bar 7: C/Outro/", Markers(score));
        change.Undo(score);
        Assert.Equal("bar 3: B/Chorus/;bar 4: C/Outro/", Markers(score));
    }

    [Fact]
    public void TheDetailsPanel_ShowsTheMarkerOfTheBarUnderTheCursor_AsAReadOnlyLine()
    {
        var screen = Open();
        var panel = new EditorSidePanel(screen, new EditorToolbar(screen));
        Assert.Equal("", panel.SectionText);

        Mark(screen.Score, 0, new SectionMarker("A", "Verse", Segno: true));
        Assert.Equal("A Verse, Segno", panel.SectionText);
        screen.Cursor.GoToBar(1);
        Assert.Equal("", panel.SectionText);
        Mark(screen.Score, 1, new SectionMarker("", "", Fine: true, DoubleCoda: true));
        Assert.Equal("Fine, Double Coda", panel.SectionText);
    }

    /// <summary>A pickup of one quarter and four 4/4 bars, with a section name on the first and on the third full bar.</summary>
    private static Score PickupWithTwoNames()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ac :4 5.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |");
        Mark(score, 1, new SectionMarker("A", "Verse"));
        Mark(score, 3, new SectionMarker("B", "Chorus"));
        return score;
    }

    [Theory]
    [InlineData(2, "bar 2: A/Verse/;bar 6: B/Chorus/")]
    [InlineData(5, "bar 2: A/Verse/;bar 3: B/Chorus/")]
    public void ANewTimeSignatureInAPickupSong_KeepsEachNameWithItsMusic(int beats, string markers)
    {
        var score = PickupWithTwoNames();

        Assert.True(new TimeSignatureCommand(0, beats, 4).Apply(score).Success);

        Assert.Equal(markers, Markers(score));
        EditTestHelper.AssertUndoAndRedo(PickupWithTwoNames(), new TimeSignatureCommand(0, beats, 4));
    }
}
