using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-RHY-CLEANUP: Clean up resets the beams, stems and written spelling of the selected bars in one undo step and leaves note timing and pitch unchanged.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3CleanUpTests
{
    private const string TwoBars =
        "\\title \"T\" . \\track \"G\" :8 5.6 6.6 7.6 8.6 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 5.6 6.6 7.6 8.6 |";

    private static IEnumerable<Beat> AllBeats(Score score) => score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats);

    private static SelectedItem Item(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), null);

    /// <summary>Timing and pitch of every note: what the song plays.</summary>
    private static string Playing(Score score) => string.Join(",", AllBeats(score).Select(beat => $"{beat.Duration}.{beat.Dots}:{beat.Notes.Sum(note => note.RealValue)}"));

    private static string Looks(Score score) => string.Join(",", AllBeats(score).Select(beat => $"{beat.BeamingMode}/{beat.PreferredBeamDirection}/{string.Join("", beat.Notes.Select(note => (int)note.AccidentalMode))}"));

    private static Score Messy()
    {
        var score = TestSongs.FromAlphaTex(TwoBars);
        var beats = AllBeats(score).ToList();
        beats[0].BeamingMode = BeatBeamingMode.ForceSplitToNext;
        beats[2].PreferredBeamDirection = AlphaTab.Rendering.Utils.BeamDirection.Down;
        beats[3].Notes[0].AccidentalMode = NoteAccidentalMode.ForceSharp;
        beats[9].BeamingMode = BeatBeamingMode.ForceMergeWithNext;
        return score;
    }

    private static List<SelectedItem> FirstBars(int count) =>
        [.. Enumerable.Range(0, count).Select(bar => new SelectedItem(new BeatPosition(0, 0, bar, 0, 0), null))];

    [Fact]
    public void CleanUp_ResetsBeamsStemsAndSpelling_KeepsTimingAndPitch_AndUndoesInOneStep()
    {
        var score = Messy();
        var before = EditTestHelper.SavedContent(score);
        string playing = Playing(score);
        var command = new CleanUpCommand(FirstBars(2));

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.All(AllBeats(score), beat =>
        {
            Assert.Equal(BeatBeamingMode.Auto, beat.BeamingMode);
            Assert.Null(beat.PreferredBeamDirection);
            Assert.All(beat.Notes, note => Assert.Equal(NoteAccidentalMode.Default, note.AccidentalMode));
        });
        Assert.Equal(playing, Playing(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(playing, Playing(score));
    }

    [Fact]
    public void CleanUp_OnlyTouchesTheSelectedBars()
    {
        var score = Messy();
        string looks = Looks(score);
        var secondBarBefore = Looks(score).Split(',')[8..];

        var result = new CleanUpCommand(FirstBars(1)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.NotEqual(looks, Looks(score));
        Assert.Equal(secondBarBefore, Looks(score).Split(',')[8..]);
    }

    [Fact]
    public void TheLine_IsInTheBarMenu_RunsOnTheSelection_IsOneUndoStep_AndRefusesACleanSong()
    {
        var screen = new EditorScreen(new EditorSong(Messy(), "", SongPlace.New, [], []));
        var barMenu = EditorMenuBar.Menus.Single(menu => menu.Title == "Bar");
        Assert.Contains(barMenu.Items, item => item.Action == EditorAction.CleanUp);
        var tool = EditorTools.Registry.ForId("clean-up")!;

        Assert.False(tool.Run(screen, ToolValues.Defaults(tool.Fields)).Success);
        screen.Selection.SelectRange(AllBeats(screen.Score).First(), AllBeats(screen.Score).Last());
        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields)).Success);
        Assert.Equal("Undo Clean up", screen.History.UndoText);
        Assert.False(tool.Run(screen, ToolValues.Defaults(tool.Fields)).Success);
        Assert.True(screen.Undo().Success);
        Assert.Contains("ForceSplitToNext", Looks(screen.Score));
    }
}
