using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Editing;

[Collection(PatternStoreCollection.Name)]
public class EuclidToolTests
{
    private const string Song = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 46 | 49 45 47 50 | 36 42 38 42 |";

    private static ToolValues Values(params (string Key, string Value)[] changes) =>
        changes.Aggregate(ToolValues.Defaults(EuclidTool.Fields), (values, change) => values.With(change.Key, change.Value));

    private static EditorScreen Open(string song = Song, int firstBar = 0, int lastBar = 1)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, firstBar, lastBar);
        return screen;
    }

    /// <summary>The length and the sounding pitch (-1 for a rest) of each beat of a bar.</summary>
    private static List<(int Ticks, int Pitch)> Bar(EditorScreen screen, int track, int bar) =>
        [.. screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats.Select(beat => ((int)beat.DisplayDuration, beat.Notes.Count > 0 ? MusicReader.SoundingPitch(beat.Notes[0]) : -1))];

    [Fact]
    public void InAThreeFourSong_EveryBarStartsThePatternAgain_SoTheBarsAreAlike()
    {
        var screen = Open("\\title \"T\" . \\track \"A\" \\ts 3 4 :4 0.6 2.6 3.6 | 0.6 2.6 3.6 | 0.6 2.6 3.6 |", 0, 2);

        Assert.True(EuclidTool.Run(screen, Values(("hits", "3"), ("steps", "8"))).Success);

        var first = Bar(screen, 0, 0);
        Assert.Equal(first, Bar(screen, 0, 1));
        Assert.Equal(first, Bar(screen, 0, 2));
        Assert.Equal([(480, 40), (960, -1), (480, 40), (960, -1)], first);
    }

    [Fact]
    public void ThreeInEight_WritesEighthNotesAtTheHits_RestsBetween_RepeatedOverEveryBar()
    {
        var screen = Open();

        var result = EuclidTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        List<(int, int)> expected = [(480, 40), (960, -1), (480, 40), (960, -1), (480, 40), (480, -1)];
        Assert.Equal(expected, Bar(screen, 0, 0));
        Assert.Equal(expected, Bar(screen, 0, 1));
        Assert.Equal([(960, 40), (960, 42), (960, 43), (960, 45)], Bar(screen, 0, 2));
    }

    [Fact]
    public void Rotation_MovesTheHits_AndAStepLengthOfASixteenthShortensTheNotes()
    {
        var screen = Open(Song, 0, 0);

        Assert.True(EuclidTool.Run(screen, Values(("rotation", "1"), ("grid", "1/16"), ("hits", "5"), ("steps", "8"), ("pitch", "A2"))).Success);

        // 5 in 8 rotated by one is .x.xx.xx: a sixteenth note on steps 1, 3, 4, 6 and 7, and the pattern starts again for steps 8-15.
        var bar = Bar(screen, 0, 0);
        List<(int, int)> cycle = [(240, -1), (240, 45), (240, -1), (240, 45), (240, 45), (240, -1), (240, 45), (240, 45)];
        Assert.Equal([.. cycle, .. cycle], bar);
    }

    [Fact]
    public void Undo_RestoresTheSavedFileExactly_ForBarsAndForANewTrack()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(EuclidTool.Run(screen, Values()).Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));

        Assert.True(EuclidTool.Run(screen, Values(("target", "New track"))).Success);
        Assert.Equal(2, screen.Score.Tracks.Count);
        Assert.Equal([(480, 40), (960, -1), (480, 40), (960, -1), (480, 40), (480, -1)], Bar(screen, 1, 0));
        Assert.Equal([(3840, -1)], Bar(screen, 1, 2));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Drums_WriteTheChosenDrumSoundAtTheHits_InTheDrumTrack_OrIntoANewDrumTrack()
    {
        var screen = Open(Drums, 0, 0);

        Assert.True(EuclidTool.Run(screen, Values(("drum", "Snare"), ("hits", "4"), ("steps", "8"))).Success);

        Assert.Equal([(480, 38), (480, -1), (480, 38), (480, -1), (480, 38), (480, -1), (480, 38), (480, -1)], Bar(screen, 0, 0));

        var newTrack = Open(Drums, 0, 0);
        Assert.True(EuclidTool.Run(newTrack, Values(("drum", "Snare"), ("hits", "4"), ("steps", "8"), ("target", "New track"))).Success);
        Assert.True(newTrack.Score.Tracks[^1].Staves[0].IsPercussion);
        Assert.Equal(Bar(screen, 0, 0), Bar(newTrack, newTrack.Score.Tracks.Count - 1, 0));
    }

    [Fact]
    public void Refused_ForMoreHitsThanSteps_OrAPitchTheTrackCannotPlay_AndNothingChanges()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.Equal("The hits cannot be more than the steps.", EuclidTool.Run(screen, Values(("hits", "9"), ("steps", "8"))).Message);
        Assert.Equal("The pitch E0 cannot be played on the strings of this track.", EuclidTool.Run(screen, Values(("pitch", "E0"))).Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal("x..x..x. repeats over 2 bars: 6 notes go into the selected bars.", EuclidTool.Preview(screen, Values()));
    }

    [Fact]
    public void Tool_IsInTheGenerateMenusWithCtrlShiftF11_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("euclidtoolmenu");
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        var tool = EditorTools.Registry.ForAction(EditorAction.EuclidPattern)!;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => Values());
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Euclidean pattern…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == EuclidTool.Group).Children!.Single(item => item.Label == "Euclidean pattern…");

        Assert.Equal("Ctrl+Shift+F11", barLine.KeyText);
        Assert.Equal(EditorAction.EuclidPattern, EditorKeys.Find("F11", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+F11", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(tool, screen).Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal([(480, 40), (960, -1), (480, 40), (960, -1), (480, 40), (480, -1)], Bar(screen, 0, 1));
    }

    [Fact]
    public void HitsThatAllFallPastTheEndOfTheBars_AreRefused_AndThePreviewSaysWhy()
    {
        var screen = Open("\\title \"T\" . \\track \"A\" \\ts 3 4 :4 0.6 2.6 3.6 | 0.6 2.6 3.6 |", 0, 0);
        var values = Values(("hits", "1"), ("steps", "16"), ("rotation", "13"), ("grid", "1/16"));
        var before = EditTestHelper.SavedContent(screen.Score);
        const string sentence = "The settings give no notes in these bars, so nothing was changed.";

        var result = EuclidTool.Run(screen, values);

        Assert.False(result.Success);
        Assert.Equal(sentence, result.Message);
        Assert.Equal(sentence, EuclidTool.Preview(screen, values));
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    // ----- Other voices of the replaced bars (SS-QB17-C05-C03) -----

    // Cymbals in voice 1, kick and snare in voice 2.
    private const string TwoVoiceDrums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 49 42 42 42 | 49 42 42 42 | \\voice :4 36 36 38 36 | r.1 |";

    private static int NotesOfVoice(EditorScreen screen, int voice) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[voice].Beats.Sum(beat => beat.Notes.Count);

    [Fact]
    public void AWholeBarWithTwoVoices_IsReplacedByThePatternAlone_AndTheWindowAndMessageSaySo_AndUndoBringsBothBack()
    {
        var screen = Open(TwoVoiceDrums, 0, 0);
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.EndsWith("The notes of voice 2 in these bars go too.", EuclidTool.Preview(screen, Values()), StringComparison.Ordinal);
        var result = EuclidTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        Assert.Contains("The notes of voice 2 in these bars go too.", result.Message, StringComparison.Ordinal);
        Assert.Equal(0, NotesOfVoice(screen, 1));
        Assert.Equal(3, NotesOfVoice(screen, 0));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AVoiceThatIsNotSelected_KeepsItsNotes_AndANewTrackLeavesTheBarsAsTheyWere()
    {
        var onlyCymbals = Open(TwoVoiceDrums, 0, 0);
        onlyCymbals.Selection.SelectBeat(onlyCymbals.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0]);
        var newTrack = Open(TwoVoiceDrums, 0, 0);

        Assert.True(EuclidTool.Run(onlyCymbals, Values()).Success);
        Assert.True(EuclidTool.Run(newTrack, Values(("target", "New track"))).Success);

        Assert.Equal(4, NotesOfVoice(onlyCymbals, 1));
        Assert.Equal((4, 4), (NotesOfVoice(newTrack, 0), NotesOfVoice(newTrack, 1)));
    }
}
