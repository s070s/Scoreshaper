using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>A hammer-on the Guitar Pro file cannot keep is never built: the tool skips those notes, so a save is never refused for it (the walk of 2.7.0: Hammer-on/pull-off on a whole bar, then Save).</summary>
[Collection(AlphaTabCollection.Name)]
public class HammerOnSaveTests
{
    // The same song as the shift slide test: bar 1 holds 11 notes on changing strings; the last notes reach past the barline.
    private const string Song =
        "\\title \"T\" . \\track \"G\" :8 5.6 5.5 7.5 7.4 :16 5.3 7.3 5.3 7.3 5.3 7.3 5.4 r | :4 5.6 5.5 7.4 r | :4 7.4 5.4 r r |";

    private static string Hammers(Score score) =>
        string.Join(",", ScoreFacts.AllNotes(score).Select(note => note.IsHammerPullOrigin ? "H" : "-"));

    [Fact]
    public void HammerOnOnAWholeBar_SavesWithoutRefusal_AndTheMarksSurviveReopening()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectBars(score, GuitarTrack, GuitarTrack, 0, 0);

        var result = EditorTools.Registry.ForId("hammer-pull-off")!.Run(screen, ToolValues.Defaults([]));

        Assert.True(result.Success, result.Message);
        string hammers = Hammers(score);
        Assert.Contains("H", hammers);
        using var folder = new TempFolder("hammersave");
        string problem = new SongSaver(isDemo: false).Save(score, Path.Combine(folder.Path, "song.gp"), null, out _);
        Assert.True(problem.Length == 0, problem);
        Assert.Equal(hammers, Hammers(TestSongs.RoundTrip(score)));
    }

    private const string TooFar = "Skipped 1 beat whose next note on the same string is too far on for a hammer-on or pull-off in a Guitar Pro file: bar 1, beat 4.";

    private static RollTechniqueCommand HammerOnLastBeat() => new([new SelectedItem(Beat(0, 3), null)], RollTechnique.HammerOnPullOff, true);

    private static Note NoteAt(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];

    private static void AssertSaves(Score score)
    {
        using var folder = new TempFolder("hammersave");
        string problem = new SongSaver(isDemo: false).Save(score, Path.Combine(folder.Path, "song.gp"), null, out _);
        Assert.True(problem.Length == 0, problem);
    }

    [Theory]
    [InlineData("r r r 5.4 | 7.4 r r r |", true)]
    [InlineData("r r r 5.4 | r r 7.4 r |", false)]
    [InlineData("r r r 5.4 | r r r r | 7.4 r r r |", false)]
    public void TheTargetMustBeInTheSameBarOrOnTheFirstBeatOfTheNext(string bars, bool isKept)
    {
        var score = TestSongs.FromAlphaTex(Song(bars));

        var result = HammerOnLastBeat().Apply(score);

        Assert.Equal(isKept, result.Success);
        Assert.Equal(isKept, NoteAt(score, 0, 3).IsHammerPullOrigin);
        if (!isKept)
        {
            Assert.StartsWith(TooFar, result.Message);
        }

        AssertSaves(score);
    }

    [Fact]
    public void TheToolOnTwoBars_PressedAgain_TakesItsMarksOffAgain()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        screen.Selection.SelectBars(score, GuitarTrack, GuitarTrack, 0, 1);
        var tool = EditorTools.Registry.ForId("hammer-pull-off")!;
        Assert.True(tool.Run(screen, ToolValues.Defaults([])).Success);
        AssertSaves(score);

        var again = tool.Run(screen, ToolValues.Defaults([]));

        Assert.True(again.Success, again.Message);
        Assert.DoesNotContain("H", Hammers(score));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARollMoveOfTheSecondNoteTooFarOn_DropsTheMark_SoTheSongSaves(bool isHammer)
    {
        var score = TestSongs.FromAlphaTex(Song("r r r 5.4 | 7.4 r r r |"));
        IEditCommand mark = isHammer ? HammerOnLastBeat() : SlideCommandTests.Slide(SlideKind.Shift, (0, 3));
        Assert.True(mark.Apply(score).Success);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        var before = EditTestHelper.SavedContent(score);
        var second = new SelectedItem(Beat(1, 0), 3);
        const int Quarter = 960;
        var move = new RollChangeCommand(0, 0, 0, [second], [new RollNoteChange(6 * Quarter, Quarter, Quarter, (int)NoteAt(score, 1, 0).RealValue, second, 3)], "Move");

        var result = screen.Apply(move);

        Assert.True(result.Success, result.Message);
        Assert.False(NoteAt(score, 0, 3).IsHammerPullOrigin);
        Assert.Equal(SlideOutType.None, NoteAt(score, 0, 3).SlideOutType);
        Assert.StartsWith(isHammer ? "Dropped 1 hammer-on or pull-off" : "Dropped 1 slide", move.Notice);
        AssertSaves(score);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InsertingAnEmptyBarBetweenTheNotes_TakesTheMarkOff_AndUndoBringsItBack(bool isHammer)
    {
        var score = TestSongs.FromAlphaTex(Song("r r r 5.4 | 7.4 r r r |"));
        IEditCommand mark = isHammer ? HammerOnLastBeat() : SlideCommandTests.Slide(SlideKind.Shift, (0, 3));
        Assert.True(mark.Apply(score).Success);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        var before = EditTestHelper.SavedContent(score);
        var values = ToolValues.Defaults(RollBarTools.InsertFields).With(RollBarTools.InsertFields[0].Key, "2");

        var result = RollBarTools.InsertBars(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Contains("taken off", result.Message);
        AssertSaves(score);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 1)]
    [InlineData(true, 3)]
    [InlineData(false, 3)]
    public void DuplicateSection_KeepsTheMarkOfTheCopy_AndTheSongSaves(bool isHammer, int bars)
    {
        string section = "\\section \"A\" :4 " + string.Concat(Enumerable.Repeat("r r r r | ", bars - 1)) + "r r r 5.4 | \\section \"B\" 7.4 r r r |";
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + section);
        IEditCommand mark = isHammer
            ? new RollTechniqueCommand([new SelectedItem(Beat(bars - 1, 3), null)], RollTechnique.HammerOnPullOff, true)
            : SlideCommandTests.Slide(SlideKind.Shift, (bars - 1, 3));
        Assert.True(mark.Apply(score).Success);
        var before = EditTestHelper.SavedContent(score);
        var duplicate = new DuplicateSectionCommand(0);

        Assert.True(duplicate.Apply(score).Success);

        var copy = NoteAt(score, (2 * bars) - 1, 3);
        Assert.Equal(isHammer, copy.IsHammerPullOrigin);
        Assert.Equal(isHammer ? SlideOutType.None : SlideOutType.Shift, copy.SlideOutType);
        AssertSaves(score);
        duplicate.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SplitBar_KeepsTheMarkIntoTheNextBar(bool isHammer)
    {
        var score = TestSongs.FromAlphaTex(Song("r r r 5.4 | 7.4 r r r |"));
        IEditCommand mark = isHammer ? HammerOnLastBeat() : SlideCommandTests.Slide(SlideKind.Shift, (0, 3));
        Assert.True(mark.Apply(score).Success);

        var result = new SplitBarCommand(new BeatPosition(0, 0, 0, 0, 2)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(isHammer, NoteAt(score, 1, 1).IsHammerPullOrigin);
        Assert.Equal(isHammer ? SlideOutType.None : SlideOutType.Shift, NoteAt(score, 1, 1).SlideOutType);
        AssertSaves(score);
    }
}
