using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

[Collection(PatternStoreCollection.Name)]
public class ProgressionToolTests
{
    private const string Song = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";

    private static ToolValues Values(params (string Key, string Value)[] changes) =>
        changes.Aggregate(ToolValues.Defaults(ProgressionTool.Fields).With("root", "C"), (values, change) => values.With(change.Key, change.Value));

    private static EditorScreen Open(int firstBar = 0, int lastBar = 3)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, firstBar, lastBar);
        return screen;
    }

    private static List<Beat> Beats(EditorScreen screen, int bar) => [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats];

    /// <summary>The length, the sorted pitch classes (C = 0) and the chord name above each beat of a bar.</summary>
    private static List<(int Ticks, string Classes, string Label)> Bar(EditorScreen screen, int bar) =>
        [.. Beats(screen, bar).Select(beat => ((int)Math.Round(beat.DisplayDuration),
            string.Join(",", beat.Notes.Select(note => MusicReader.SoundingPitch(note) % 12).Distinct().Order()),
            beat.ChordId is null ? "" : screen.Score.Tracks[0].Staves[0].Chords!.Get(beat.ChordId)!.Name))];

    [Fact]
    public void OneChordPerBar_IFollowsTheKey_EachBarHoldsItsChordWithItsNameAbove()
    {
        var screen = Open();

        var result = ProgressionTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        Assert.Equal([(3840, "0,4,7", "C")], Bar(screen, 0));
        Assert.Equal([(3840, "0,4,9", "Am")], Bar(screen, 1));
        Assert.Equal([(3840, "0,5,9", "F")], Bar(screen, 2));
        Assert.Equal([(3840, "2,7,11", "G")], Bar(screen, 3));
        Assert.Equal([(960, 40)], screen.Score.Tracks[0].Staves[0].Bars[4].Voices[0].Beats.Take(1).Select(beat => ((int)beat.DisplayDuration, MusicReader.SoundingPitch(beat.Notes[0]))));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void ABarWithTwoVoices_IsReplacedByTheChordsAlone_AndTheWindowAndMessageSaySo_AndUndoBringsBothBack()
    {
        const string twoVoices = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | \\voice :4 0.5 0.5 0.5 0.5 | r.1 |";
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(twoVoices), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        var before = EditTestHelper.SavedContent(screen.Score);
        const string VoicesGo = "The notes of voice 2 in these bars go too.";

        Assert.Contains(VoicesGo, ProgressionTool.Preview(screen, Values()), StringComparison.Ordinal);
        var result = ProgressionTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        Assert.Contains(VoicesGo, result.Message, StringComparison.Ordinal);
        Assert.All(screen.Score.Tracks[0].Staves[0].Bars[0].Voices[1].Beats, beat => Assert.Empty(beat.Notes));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void AVoicingTheTrackCannotPlay_IsSaidOnceInThePreviewAndOnceAfterOk()
    {
        var screen = Open();
        string drop3 = ChordBuilderTool.Voicings.First(voicing => voicing.Voicing == ChordVoicing.Drop3).Words;
        const string CannotBePlayed = "Drop 3 cannot be played here)";

        string preview = ProgressionTool.Preview(screen, Values(("voicing", drop3)));
        var result = ProgressionTool.Run(screen, Values(("voicing", drop3)));

        Assert.EndsWith(CannotBePlayed, preview, StringComparison.Ordinal);
        Assert.True(result.Success, result.Message);
        Assert.Equal(2, result.Message.Split(CannotBePlayed).Length);
        Assert.EndsWith("bars.", ProgressionTool.Preview(screen, Values()), StringComparison.Ordinal);
    }

    [Fact]
    public void TwoChordsPerBar_EachOnEveryBeat_LabelOnlyTheFirstBeatOfEachChord_AndTheProgressionRepeats()
    {
        var screen = Open(0, 1);

        Assert.True(ProgressionTool.Run(screen, Values(("perBar", "2"), ("rhythm", "Each beat"))).Success);

        List<(int, string, string)> firstBar = [(960, "0,4,7", "C"), (960, "0,4,7", ""), (960, "0,4,9", "Am"), (960, "0,4,9", "")];
        List<(int, string, string)> secondBar = [(960, "0,5,9", "F"), (960, "0,5,9", ""), (960, "2,7,11", "G"), (960, "2,7,11", "")];
        Assert.Equal(firstBar, Bar(screen, 0));
        Assert.Equal(secondBar, Bar(screen, 1));
    }

    [Fact]
    public void RomanLabel_NamesTheDegreeAboveTheChord_AndHalfBeatsMakeEightChordsInABar()
    {
        var screen = Open(0, 0);

        Assert.True(ProgressionTool.Run(screen, Values(("label", "Roman numeral"), ("rhythm", "Each half beat"))).Success);

        var bar = Bar(screen, 0);
        Assert.Equal(8, bar.Count);
        Assert.All(bar, beat => Assert.Equal((480, "0,4,7"), (beat.Ticks, beat.Classes)));
        Assert.Equal(["I"], bar.Select(beat => beat.Label).Where(label => label.Length > 0));
    }

    [Fact]
    public void ChordNamesInAnotherKeyScale_AndTheVoicingOfTheChordBuilder_AreUsed()
    {
        var screen = Open(0, 1);

        Assert.True(ProgressionTool.Run(screen, Values(("chords", "Am F"), ("voicing", "Close"))).Success);

        Assert.Equal(["Am", "F"], Enumerable.Range(0, 2).Select(bar => Bar(screen, bar)[0].Label));
        Assert.Equal("0,4,9", Bar(screen, 0)[0].Classes);
    }

    [Fact]
    public void Undo_RestoresTheSavedFileExactly_AndTheChordNamesGoToo()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(ProgressionTool.Run(screen, Values(("perBar", "2"), ("rhythm", "Each beat"))).Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Tool_IsInTheGenerateMenusWithCtrlF5_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("progressiontoolmenu");
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        var tool = EditorTools.Registry.ForAction(EditorAction.ChordProgression)!;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => Values());
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Chord progression…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == ProgressionTool.Group).Children!.Single(item => item.Label == "Chord progression…");

        Assert.Equal("Ctrl+F5", barLine.KeyText);
        Assert.Equal(EditorAction.ChordProgression, EditorKeys.Find("F5", true, false)!.Action);
        Assert.Equal("Ctrl+F5", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(tool, screen).Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal([(3840, "0,4,7", "C")], Bar(screen, 0));
    }

    [Fact]
    public void Refused_ForBadNumerals_OrABarThatThreeChordsCannotShare_AndNothingChanges()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.StartsWith("Not a chord in Major: X.", ProgressionTool.Run(screen, Values(("chords", "I-X-V"))).Message);
        Assert.Equal("Bar 1 cannot be shared by 3 chords of a written length: change the chords per bar or the rhythm.", ProgressionTool.Run(screen, Values(("perBar", "3"))).Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    private static EditorScreen OpenSong(string song)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    [Fact]
    public void HeldChordInABarOfFiveBeats_IsWrittenAsTwoTiedPieces()
    {
        var screen = OpenSong("\\title \"T\" . \\track \"A\" \\ts 5 4 :4 0.6 2.6 3.6 5.6 0.6 |");

        var result = ProgressionTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        Assert.Equal([(3840, "0,4,7", "C"), (960, "0,4,7", "")], Bar(screen, 0));
        Assert.True(Beats(screen, 0)[1].Notes.All(note => note.IsTieDestination));
        Assert.DoesNotContain(Beats(screen, 0)[0].Notes, note => note.IsTieDestination);
        Assert.True(screen.Undo().Success);
    }

    [Fact]
    public void EachBeatInSixEight_WritesADottedQuarterChordOnEachBeat()
    {
        var screen = OpenSong("\\title \"T\" . \\track \"A\" \\ts 6 8 :8 0.6 2.6 3.6 5.6 0.6 2.6 |");

        var result = ProgressionTool.Run(screen, Values(("rhythm", "Each beat")));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(1440, "0,4,7", "C"), (1440, "0,4,7", "")], Bar(screen, 0));
    }

    [Fact]
    public void Refused_OnADrumTrack_AndNothingChanges()
    {
        var screen = OpenSong("\\title \"T\" . \\track \"D\" \\instrument percussion :4 36 r r r |");

        var result = ProgressionTool.Run(screen, Values());

        Assert.Equal("A chord progression goes into a track with strings: select its bars.", result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    /// <summary>Two strings hold a power chord but no chord of three notes.</summary>
    private static string LeftOutMessage(string chords)
    {
        string bars = string.Join(" ", Enumerable.Repeat(":1 r |", 40));
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"A\" \\tuning A2 E2 {bars}"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 39);
        var result = ProgressionTool.Run(screen, Values(("chords", chords)));
        Assert.True(result.Success, result.Message);
        return result.Message;
    }

    [Fact]
    public void AChordTheTrackCannotPlay_IsNamedOnceWithItsFirstBar()
    {
        Assert.StartsWith("Left out, because this track cannot play them: C (bar 2).", LeftOutMessage("C5 C"));
    }

    [Fact]
    public void ManyChordsTheTrackCannotPlay_AreEightNamesAndACount()
    {
        string message = LeftOutMessage("C5 C D E F G A B Db Eb");

        Assert.StartsWith("Left out, because this track cannot play them: C (bar 2), D (bar 3), E (bar 4), F (bar 5), G (bar 6), A (bar 7), B (bar 8), Db (bar 9) and 1 more.", message);
    }
}
