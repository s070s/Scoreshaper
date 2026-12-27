using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Editing;

[Collection(PatternStoreCollection.Name)]
public class PolymeterToolTests
{
    private const string Song = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 46 | 49 45 47 50 | 36 42 38 42 |";

    private static ToolValues Values(params (string Key, string Value)[] changes) =>
        changes.Aggregate(ToolValues.Defaults(PolymeterTool.Fields), (values, change) => values.With(change.Key, change.Value));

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
    public void SeedShowsOnlyForARandomRhythm_AndPitchAndDrumRowsOnlyWhereTheCycleIsMadeHere()
    {
        var seed = PolymeterTool.Fields.Single(field => field.Key == "seed");
        var pitch = PolymeterTool.Fields.Single(field => field.Key == "pitch");
        var drum = PolymeterTool.Fields.Single(field => field.Key == "drum");
        var euclid = Values(("source", "Euclidean rhythm"));
        var random = Values(("source", "Random rhythm"));
        var selection = Values(("source", "First selected bar"));

        Assert.Equal([false, true, false], new[] { euclid, random, selection }.Select(seed.IsShown));
        Assert.Equal([true, true, false], new[] { euclid, random, selection }.Select(pitch.IsShown));
        Assert.Equal([true, true, false], new[] { euclid, random, selection }.Select(drum.IsShown));
    }

    [Fact]
    public void FiveStepCycleOverFourFour_Euclidean_WrapsAcrossTheBarLine()
    {
        var screen = Open();

        var result = PolymeterTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        // The cycle x.x.x (3 hits in 5 eighth notes) starts again at step 5, so bar 2 starts at its fourth step.
        Assert.Equal([(480, 40), (480, -1), (480, 40), (480, -1), (480, 40), (480, 40), (480, -1), (480, 40)], Bar(screen, 0, 0));
        Assert.Equal([(480, -1), (480, 40), (480, 40), (480, -1), (480, 40), (480, -1), (480, 40), (480, 40)], Bar(screen, 0, 1));
        Assert.Equal([(960, 40), (960, 42), (960, 43), (960, 45)], Bar(screen, 0, 2));
    }

    [Fact]
    public void Random_FollowsTheSeed_AndTheSameSeedGivesTheSameCycle()
    {
        var random = new Random(7);
        string expected = string.Concat(Enumerable.Range(0, 5).Select(_ => random.Next(100) < 50 ? 'x' : '.'));
        var settings = Values(("source", "Random rhythm"), ("seed", "7"), ("density", "50"));

        Assert.StartsWith(expected, PolymeterTool.Preview(Open(), settings));

        var first = Open();
        var second = Open();
        Assert.True(PolymeterTool.Run(first, settings).Success);
        Assert.True(PolymeterTool.Run(second, settings).Success);
        Assert.Equal(Bar(first, 0, 0), Bar(second, 0, 0));
        Assert.Equal(Bar(first, 0, 1), Bar(second, 0, 1));
    }

    [Fact]
    public void FirstSelectedBar_RepeatsItsFirstStepsWithTheirPitches()
    {
        var screen = Open();

        // Quarter steps 0-4 of bar 1 are E2 F#2 G2 A2 and a rest (the bar has four); the cycle of 5 runs on over the bar line.
        var result = PolymeterTool.Run(screen, Values(("source", "First selected bar"), ("grid", "1/4")));
        Assert.True(result.Success, result.Message);

        Assert.Equal([(960, 40), (960, 42), (960, 43), (960, 45)], Bar(screen, 0, 0));
        Assert.Equal([(960, -1), (960, 40), (960, 42), (960, 43)], Bar(screen, 0, 1));
    }

    [Fact]
    public void FirstSelectedBar_KeepsItsStringsAndBothNotesOfOnePitch()
    {
        var screen = Open("\\title \"T\" . \\track \"A\" :4 5.2 (5.2 0.1) 8.2 r | r.1 |");

        var result = PolymeterTool.Run(screen, Values(("source", "First selected bar"), ("grid", "1/4")));

        Assert.True(result.Success, result.Message);
        Assert.Equal([[(2, 5)], [(1, 0), (2, 5)], [(2, 8)], []], PatternInsertTests.Places(screen.Score, 0, 0));
        Assert.Equal([[], [(2, 5)], [(1, 0), (2, 5)], [(2, 8)]], PatternInsertTests.Places(screen.Score, 0, 1));
    }

    [Fact]
    public void Drums_WriteTheChosenSoundAtTheHits()
    {
        var screen = Open(Drums, 0, 0);

        Assert.True(PolymeterTool.Run(screen, Values(("cycle", "3"), ("hits", "1"), ("drum", "Snare"))).Success);

        Assert.Equal([(480, 38), (960, -1), (480, 38), (960, -1), (480, 38), (480, -1)], Bar(screen, 0, 0));
    }

    [Fact]
    public void Undo_RestoresTheSavedFileExactly()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(PolymeterTool.Run(screen, Values()).Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void TwoTracks_WriteTheCycleOnANewTrack_LeaveTheFirstAsItWas_AndUndoRestoresTheFile()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(PolymeterTool.Run(screen, Values(("tracks", "Two tracks (cycle on a new track)"))).Success);

        Assert.Equal(2, screen.Score.Tracks.Count);
        Assert.Equal([(960, 40), (960, 42), (960, 43), (960, 45)], Bar(screen, 0, 0));
        Assert.Equal([(480, 40), (480, -1), (480, 40), (480, -1), (480, 40), (480, 40), (480, -1), (480, 40)], Bar(screen, 1, 0));
        Assert.Equal([(480, -1), (480, 40), (480, 40), (480, -1), (480, 40), (480, -1), (480, 40), (480, 40)], Bar(screen, 1, 1));
        Assert.Equal([(3840, -1)], Bar(screen, 1, 2));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Tool_IsInTheGenerateMenusWithCtrlF2_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("polymetertoolmenu");
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        var tool = EditorTools.Registry.ForAction(EditorAction.Polymeter)!;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => Values());
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Polymeter…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == PolymeterTool.Group).Children!.Single(item => item.Label == "Polymeter…");

        Assert.Equal("Ctrl+F2", barLine.KeyText);
        Assert.Equal(EditorAction.Polymeter, EditorKeys.Find("F2", true, false)!.Action);
        Assert.Equal("Ctrl+F2", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(tool, screen).Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal([(480, 40), (480, -1), (480, 40), (480, -1), (480, 40), (480, 40), (480, -1), (480, 40)], Bar(screen, 0, 0));
    }

    [Fact]
    public void Refused_ForMoreHitsThanTheCycle_OrAPitchTheTrackCannotPlay_AndNothingChanges()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.Equal("The hits cannot be more than the cycle length.", PolymeterTool.Run(screen, Values(("hits", "6"))).Message);
        Assert.Equal("The pitch E0 cannot be played on the strings of this track.", PolymeterTool.Run(screen, Values(("pitch", "E0"))).Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void FirstSelectedBar_ThatBeginsWithALongerRestThanTheCycle_IsRefused()
    {
        var screen = Open("\\title \"T\" . \\track \"A\" :2 r 0.6 | 0.6 r |");
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = PolymeterTool.Run(screen, Values(("source", "First selected bar"), ("grid", "1/16"), ("cycle", "5")));

        Assert.False(result.Success);
        Assert.Equal("The first 5 steps of the bar have no notes: choose a longer cycle.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void FirstSelectedBar_BeginsAtTheBarLine_WhenTheSelectionBeginsOnTheFirstNote()
    {
        var screen = Open("\\title \"T\" . \\track \"A\" :8 r 0.6 2.6 3.6 5.6 3.6 2.6 0.6 | :1 r |");
        var bars = screen.Score.Tracks[0].Staves[0].Bars;
        screen.Selection.SelectBeat(bars[0].Voices[0].Beats[1]);
        screen.Selection.ExtendTo(bars[1].Voices[0].Beats[0]);

        var result = PolymeterTool.Run(screen, Values(("source", "First selected bar"), ("grid", "1/8"), ("cycle", "8")));

        Assert.True(result.Success, result.Message);
        (int, int)[] riff = [(480, -1), (480, 40), (480, 42), (480, 43), (480, 45), (480, 43), (480, 42), (480, 40)];
        Assert.Equal(riff, Bar(screen, 0, 0));
        Assert.Equal(riff, Bar(screen, 0, 1));
    }

    // ----- The other voice of the selected bars -----

    private const string TwoVoices = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | \\voice :4 0.5 0.5 0.5 0.5 | r.1 |";

    private static int NotesOfVoiceTwo(EditorScreen screen) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats.Sum(beat => beat.Notes.Count);

    [Fact]
    public void ACycleMadeHere_ReplacesTheSelectedOtherVoice_AndSaysSo_AndUndoBringsItBack()
    {
        var screen = Open(TwoVoices, 0, 0);
        var before = EditTestHelper.SavedContent(screen.Score);
        const string Sentence = "The notes of voice 2 in these bars go too.";

        Assert.Contains(Sentence, PolymeterTool.Preview(screen, Values()), StringComparison.Ordinal);
        var result = PolymeterTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        Assert.Contains(Sentence, result.Message, StringComparison.Ordinal);
        Assert.Equal(0, NotesOfVoiceTwo(screen));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ACycleFromTheFirstBar_LeavesTheOtherVoice_AndSaysSo()
    {
        var screen = Open(TwoVoices, 0, 0);
        var values = Values(("source", "First selected bar"), ("grid", "1/4"));
        const string Sentence = "Voice 2 of these bars stays as it is.";

        Assert.Contains(Sentence, PolymeterTool.Preview(screen, values), StringComparison.Ordinal);
        var result = PolymeterTool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Contains(Sentence, result.Message, StringComparison.Ordinal);
        Assert.Equal(4, NotesOfVoiceTwo(screen));
    }

    [Fact]
    public void AVoiceThatWasNotSelected_AndTwoTracks_KeepTheNotesOfVoiceTwo()
    {
        var oneVoice = Open(TwoVoices, 0, 0);
        oneVoice.Selection.SelectBeat(oneVoice.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0]);
        var twoTracks = Open(TwoVoices, 0, 0);

        var first = PolymeterTool.Run(oneVoice, Values());
        var second = PolymeterTool.Run(twoTracks, Values(("tracks", "Two tracks (cycle on a new track)")));

        Assert.True(first.Success, first.Message);
        Assert.True(second.Success, second.Message);
        Assert.DoesNotContain("oice 2", first.Message + second.Message, StringComparison.Ordinal);
        Assert.Equal(4, NotesOfVoiceTwo(oneVoice));
        Assert.Equal(4, NotesOfVoiceTwo(twoTracks));
    }
}
