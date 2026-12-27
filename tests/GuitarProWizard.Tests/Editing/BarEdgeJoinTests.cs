using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Delete bars and Duplicate section, where a slide or hammer-on leads over the edge of the bars that go out or come in.</summary>
[Collection(AlphaTabCollection.Name)]
public class BarEdgeJoinTests
{
    private const string One = "Dropped 1 slide or hammer-on that lost its next note.";
    private const string Plain = "1.6 1.6 1.6 1.6";

    private static Score Song(params string[] bars) => TestSongs.FromAlphaTex($"\\title \"T\" . :4 {string.Join(" | ", bars)} |");

    private static Note NoteAt(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];

    private static bool IsMarked(Note note) => note.IsHammerPullOrigin || note.SlideOutType is SlideOutType.Shift or SlideOutType.Legato;

    private static void AssertSaves(Score score)
    {
        using var folder = new TempFolder("baredgejoins");
        string problem = new SongSaver(isDemo: false).Save(score, Path.Combine(folder.Path, "song.gp"), null, out _);
        Assert.Equal("", problem);
    }

    /// <summary>Applies the command, checks the message and the mark of one note (also after a save and open), then Undo.</summary>
    private static void AssertMark(Score score, IEditCommand command, int bar, int beat, bool isKept, string message)
    {
        var before = EditTestHelper.SavedContent(score);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(message, result.Message);
        Assert.Equal(isKept, IsMarked(NoteAt(score, bar, beat)));
        AssertSaves(score);
        Assert.Equal(isKept, IsMarked(NoteAt(TestSongs.RoundTrip(score), bar, beat)));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    public static TheoryData<string, string, bool> AfterTheDeletedBar()
    {
        var data = new TheoryData<string, string, bool>();
        foreach (string mark in new[] { "h", "ss", "sl" })
        {
            data.Add(mark, "7.3 r r r", true);
            data.Add(mark, "0.3 r r r", false);
            data.Add(mark, "r r 7.3 r", false);
            data.Add(mark, "r r r r", false);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AfterTheDeletedBar))]
    public void DeleteBars_KeepsTheMarkOnlyForTheSameFretOnTheFirstBeat(string mark, string nextBar, bool isKept)
    {
        var score = Song($"r r r 5.3{{{mark}}}", "7.3 r r r", nextBar);

        AssertMark(score, new DeleteBarsCommand(1, 1), 0, 3, isKept, isKept ? "" : One);
    }

    [Theory]
    [InlineData("h")]
    [InlineData("ss")]
    [InlineData("sl")]
    public void DeleteBars_WithNoBarBehind_TakesTheMarkOff(string mark) =>
        AssertMark(Song($"r r r 5.3{{{mark}}}", "7.3 r r r"), new DeleteBarsCommand(1, 1), 0, 3, false, One);

    [Fact]
    public void DeleteBars_CountsEveryDroppedMark() =>
        AssertMark(Song("r r r (5.3{h} 5.2{h})", "(7.3 7.2) r r r", Plain), new DeleteBarsCommand(1, 1), 0, 3, false,
            "Dropped 2 slides or hammer-ons that lost their next note.");

    private static Score Sections(string mark, string firstBar)
    {
        var score = Song(firstBar, Plain, Plain, $"r r r 5.3{{{mark}}}", "7.3 r r r");
        Assert.True(new SetSectionCommand(0, new SectionMarker("A", "")).Apply(score).Success);
        Assert.True(new SetSectionCommand(4, new SectionMarker("B", "")).Apply(score).Success);
        return score;
    }

    [Theory]
    [InlineData("h")]
    [InlineData("ss")]
    [InlineData("sl")]
    public void DuplicateSection_DropsTheMarkOfTheOriginal_AndTheCopyKeepsItsOwn(string mark)
    {
        var score = Sections(mark, Plain);

        AssertMark(score, new DuplicateSectionCommand(0), 3, 3, false, One);
        Assert.True(new DuplicateSectionCommand(0).Apply(score).Success);
        Assert.True(IsMarked(NoteAt(score, 7, 3)));
        Assert.True(IsMarked(NoteAt(TestSongs.RoundTrip(score), 7, 3)));
    }

    /// <summary>Apply, Undo, Redo, Undo: the note behind has the links it had, and the song plays the same.</summary>
    private static void AssertUndoLeavesNoLink(Score score, IEditCommand command, Note behind)
    {
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], []));
        var links = (behind.HammerPullOrigin, behind.SlideOrigin);
        var played = MidiWriter.ToBytes(score);

        Assert.True(screen.Apply(command).Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(links, (behind.HammerPullOrigin, behind.SlideOrigin));
        Assert.Equal(played, MidiWriter.ToBytes(score));

        Assert.True(screen.Redo().Success);
        Assert.True(screen.Undo().Success);
        Assert.Equal(links, (behind.HammerPullOrigin, behind.SlideOrigin));
        Assert.Equal(played, MidiWriter.ToBytes(score));
    }

    [Theory]
    [InlineData("h")]
    [InlineData("ss")]
    [InlineData("sl")]
    public void DeleteBars_UndoOfAKeptMark_LeavesNoLinkOnTheNoteBehind(string mark)
    {
        var score = Song($"r r r 5.3{{{mark}}}", "7.3 r r r", "7.3 r r r");

        AssertUndoLeavesNoLink(score, new DeleteBarsCommand(1, 1), NoteAt(score, 2, 0));
    }

    [Theory]
    [InlineData("h")]
    [InlineData("ss")]
    [InlineData("sl")]
    public void DuplicateSection_UndoLeavesTheLinksOfTheNoteBehind(string mark)
    {
        var score = Sections(mark, "7.3 r r r");

        AssertUndoLeavesNoLink(score, new DuplicateSectionCommand(0), NoteAt(score, 4, 0));
    }

    [Theory]
    [InlineData("h")]
    [InlineData("ss")]
    [InlineData("sl")]
    public void DuplicateSection_KeepsTheMarkWhenTheCopyStartsWithTheSameFret(string mark) =>
        AssertMark(Sections(mark, "7.3 r r r"), new DuplicateSectionCommand(0), 3, 3, true, "");
}
