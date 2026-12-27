using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Editing;

[Collection(PatternStoreCollection.Name)]
public class PolyrhythmToolTests
{
    private const string Song = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 |";
    private const string Drums = "\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 46 | 49 45 47 50 | 36 42 38 42 |";
    private const int LowE = 40;
    private const int HighB = 47;

    private static ToolValues Values(params (string Key, string Value)[] changes) =>
        changes.Aggregate(ToolValues.Defaults(PolyrhythmTool.Fields), (values, change) => values.With(change.Key, change.Value));

    private static EditorScreen Open(string song = Song, int firstBar = 0, int lastBar = 0)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, firstBar, lastBar);
        return screen;
    }

    /// <summary>The written note value (4 = quarter), the tuplet (notes:in time of, 1:1 = none), the real length in ticks and the sounding pitch (-1 = rest) of each beat of a bar and voice.</summary>
    private static List<(int Value, string Tuplet, int Ticks, int Pitch)> Bar(EditorScreen screen, int track, int bar, int voice = 0) =>
        [.. screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[voice].Beats.Select(beat =>
            ((int)beat.Duration, $"{Math.Max((int)beat.TupletNumerator, 1)}:{Math.Max((int)beat.TupletDenominator, 1)}", (int)Math.Round(beat.DisplayDuration), beat.Notes.Count > 0 ? MusicReader.SoundingPitch(beat.Notes[0]) : -1))];

    private static List<(int, string, int, int)> Notes(int count, int value, string tuplet, int ticks, int pitch) =>
        [.. Enumerable.Repeat((value, tuplet, ticks, pitch), count)];

    [Fact]
    public void ABarOfSevenEighths_IsNamedByItsTimeSignature_WhenTheSpanIsOneBeat()
    {
        var screen = Open("\\title \"T\" . \\track \"A\" \\ts 7 8 :8 0.6 2.6 3.6 5.6 0.6 2.6 3.6 |");

        Assert.Equal("A 7/8 bar is not a whole number of beats: choose one bar as the span.", PolyrhythmTool.Preview(screen, Values(("span", "One beat"))));
    }

    [Fact]
    public void ThePreviewOfOneLine_NamesOnlyThatLine()
    {
        var screen = Open();

        Assert.Equal("Line A, 3 in one beat over 1 bar: 12 notes go into the selected bars.", PolyrhythmTool.Preview(screen, Values()));
        Assert.Equal("Line B, 2 in one beat over 1 bar: 8 notes go into the selected bars.", PolyrhythmTool.Preview(screen, Values(("lines", "Line B only"))));
    }

    [Theory]
    [InlineData(6, "3", 6, 480)]
    [InlineData(6, "2", 4, 720)]
    [InlineData(6, "4", 8, 360)]
    [InlineData(9, "3", 9, 480)]
    [InlineData(9, "2", 6, 720)]
    [InlineData(9, "4", 12, 360)]
    [InlineData(12, "3", 12, 480)]
    [InlineData(12, "2", 8, 720)]
    [InlineData(12, "4", 16, 360)]
    public void OneBeat_InCompoundTime_IsADottedQuarter(int eighths, string perBeat, int count, int ticks)
    {
        var screen = Open($"\\title \"T\" . \\track \"A\" \\ts {eighths} 8 :8 {string.Join(" ", Enumerable.Repeat("0.6", eighths))} |");

        var result = PolyrhythmTool.Run(screen, Values(("notesA", perBeat)));

        Assert.True(result.Success, result.Message);
        Assert.Equal(Enumerable.Repeat(("1:1", ticks), count), Bar(screen, 0, 0).Select(beat => (beat.Tuplet, beat.Ticks)));
    }

    [Theory]
    [InlineData("3", "2", "One beat", 12, "3:2", 320, 8, "1:1", 480)]
    [InlineData("4", "3", "One beat", 16, "1:1", 240, 12, "3:2", 320)]
    [InlineData("5", "4", "One beat", 20, "5:4", 192, 16, "1:1", 240)]
    [InlineData("3", "2", "One bar", 3, "3:2", 1280, 2, "1:1", 1920)]
    [InlineData("4", "3", "One bar", 4, "1:1", 960, 3, "3:2", 1280)]
    [InlineData("5", "4", "One bar", 5, "5:4", 768, 4, "1:1", 960)]
    public void Ratio_WritesLineAAndLineBAsPlainOrTupletBeats_FillingTheBarExactly(
        string notesA, string notesB, string span, int countA, string tupletA, int ticksA, int countB, string tupletB, int ticksB)
    {
        var lineA = Open();
        var lineB = Open();

        Assert.True(PolyrhythmTool.Run(lineA, Values(("notesA", notesA), ("notesB", notesB), ("span", span))).Success);
        Assert.True(PolyrhythmTool.Run(lineB, Values(("notesA", notesA), ("notesB", notesB), ("span", span), ("lines", "Line B only"))).Success);

        Assert.Equal(Enumerable.Repeat((tupletA, ticksA, LowE), countA), Bar(lineA, 0, 0).Select(beat => (beat.Tuplet, beat.Ticks, beat.Pitch)));
        Assert.Equal(Enumerable.Repeat((tupletB, ticksB, HighB), countB), Bar(lineB, 0, 0).Select(beat => (beat.Tuplet, beat.Ticks, beat.Pitch)));
        Assert.Equal([(960, 40), (960, 42), (960, 43), (960, 45)], Bar(lineA, 0, 1).Select(beat => (beat.Ticks, beat.Pitch)));
    }

    [Fact]
    public void ThreeAgainstTwoOverABeat_LineAIsEighthTriplets_AndLineBIsTwoEighths_NoteByNote()
    {
        var lineA = Open();
        var lineB = Open();

        Assert.True(PolyrhythmTool.Run(lineA, Values()).Success);
        Assert.True(PolyrhythmTool.Run(lineB, Values(("lines", "Line B only"))).Success);

        Assert.Equal(Notes(12, 8, "3:2", 320, LowE), Bar(lineA, 0, 0));
        Assert.Equal(Notes(8, 8, "1:1", 480, HighB), Bar(lineB, 0, 0));
    }

    [Fact]
    public void FiveAgainstFourOverABar_LineAIsFiveQuarterNotesInTheTimeOfFour()
    {
        var screen = Open();

        Assert.True(PolyrhythmTool.Run(screen, Values(("notesA", "5"), ("notesB", "4"), ("span", "One bar"))).Success);

        Assert.Equal(Notes(5, 4, "5:4", 768, LowE), Bar(screen, 0, 0));
    }

    [Fact]
    public void TwoVoices_KeepBothLinesInOneTrack_LineAInTheFirstVoiceAndLineBInTheSecond_AndUndoRestoresTheFile()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = PolyrhythmTool.Run(screen, Values(("lines", "Both lines: two voices of the track")));

        Assert.True(result.Success, result.Message);
        Assert.Single(screen.Score.Tracks);
        Assert.Equal(Notes(12, 8, "3:2", 320, LowE), Bar(screen, 0, 0));
        Assert.Equal(Notes(8, 8, "1:1", 480, HighB), Bar(screen, 0, 0, 1));
        Assert.Equal([(960, 40), (960, 42), (960, 43), (960, 45)], Bar(screen, 0, 1).Select(beat => (beat.Ticks, beat.Pitch)));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.All(screen.Score.Tracks[0].Staves[0].Bars, bar => Assert.Single(bar.Voices));
    }

    [Fact]
    public void TwoVoices_SurviveAGuitarProSave_WithTheirTuplets()
    {
        var screen = Open();
        Assert.True(PolyrhythmTool.Run(screen, Values(("lines", "Both lines: two voices of the track"))).Success);

        var reopened = TestSongs.RoundTrip(screen.Score);

        var bar = reopened.Tracks[0].Staves[0].Bars[0];
        Assert.Equal(12, bar.Voices[0].Beats.Count(beat => beat.TupletNumerator == 3));
        Assert.Equal(8, bar.Voices[1].Beats.Count(beat => beat.Notes.Count > 0));
    }

    [Fact]
    public void TwoTracks_WriteLineAInTheSelectedBars_AndLineBOnANewTrack_AndUndoRestoresTheFile()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = PolyrhythmTool.Run(screen, Values(("lines", "Both lines: line B on a new track")));

        Assert.True(result.Success, result.Message);
        Assert.Equal(2, screen.Score.Tracks.Count);
        Assert.Equal(Notes(12, 8, "3:2", 320, LowE), Bar(screen, 0, 0));
        Assert.Equal(Notes(8, 8, "1:1", 480, HighB), Bar(screen, 1, 0));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Drums_WriteTheDrumSoundOfTheLine()
    {
        var screen = Open(Drums);

        Assert.True(PolyrhythmTool.Run(screen, Values(("drumA", "Snare"))).Success);

        Assert.Equal(Notes(12, 8, "3:2", 320, 38), Bar(screen, 0, 0));
    }

    [Fact]
    public void Undo_RestoresTheSavedFileExactly()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        Assert.True(PolyrhythmTool.Run(screen, Values()).Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);

        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void GuitarProSave_KeepsTheTupletsOfTheWrittenLine()
    {
        var screen = Open();
        Assert.True(PolyrhythmTool.Run(screen, Values(("notesA", "5"), ("notesB", "4"))).Success);

        var reopened = TestSongs.RoundTrip(screen.Score);

        var beats = reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(20, beats.Count);
        Assert.All(beats, beat => Assert.Equal((5, 4, Duration.Sixteenth), ((int)beat.TupletNumerator, (int)beat.TupletDenominator, beat.Duration)));
    }

    [Fact]
    public void Tool_IsInTheGenerateMenusWithCtrlF3_OkRunsAndCancelChangesNothing()
    {
        using var folder = new TempFolder("polyrhythmtoolmenu");
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);
        var tool = EditorTools.Registry.ForAction(EditorAction.Polyrhythm)!;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => Values());
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Polyrhythm…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == PolyrhythmTool.Group).Children!.Single(item => item.Label == "Polyrhythm…");

        Assert.Equal("Ctrl+F3", barLine.KeyText);
        Assert.Equal(EditorAction.Polyrhythm, EditorKeys.Find("F3", true, false)!.Action);
        Assert.Equal("Ctrl+F3", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(tool, screen).Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(Notes(12, 8, "3:2", 320, LowE), Bar(screen, 0, 0));
    }

    [Fact]
    public void Refused_ForARatioNoTupletCanWrite_ABarOfOddBeats_OrAPitchTheTrackCannotPlay_AndNothingChanges()
    {
        var screen = Open();
        var before = EditTestHelper.SavedContent(screen.Score);

        var seven = Open("\\title \"T\" . \\track \"A\" \\ts 7 8 :8 0.6 2.6 3.6 5.6 0.6 2.6 3.6 |");
        Assert.Equal("Line A: 3 notes in the bar cannot be written: change the ratio.", PolyrhythmTool.Run(seven, Values(("span", "One bar"))).Message);
        Assert.Equal("The pitch E0 cannot be played on the strings of this track.", PolyrhythmTool.Run(screen, Values(("pitchA", "E0"))).Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Theory]
    [InlineData("Line A only", "pitchB")]
    [InlineData("Line B only", "pitchA")]
    public void OnlyTheLineTheWriteChoiceUses_IsChecked(string lines, string unusedPitchKey)
    {
        var screen = Open();

        Assert.True(PolyrhythmTool.Run(screen, Values(("lines", lines), (unusedPitchKey, "E0"))).Success);
    }

    [Theory]
    [InlineData(3, 5, "One bar", "5:3", 4)]
    [InlineData(3, 7, "One bar", "7:6", 8)]
    [InlineData(3, 9, "One bar", "9:6", 8)]
    [InlineData(3, 10, "One bar", "10:6", 8)]
    [InlineData(3, 11, "One bar", "11:6", 8)]
    [InlineData(4, 10, "One bar", "10:8", 8)]
    [InlineData(4, 11, "One bar", "11:8", 8)]
    [InlineData(4, 12, "One bar", "12:8", 8)]
    [InlineData(4, 11, "One beat", "11:8", 32)]
    public void ARatioOfTheOtherTupletWindow_IsWritten_AndTheSongCheckFindsNothing(int beats, int notes, string span, string ratio, int value)
    {
        var screen = Open($"\\title \"T\" . \\track \"A\" \\ts {beats} 4 r.1 |");

        var result = PolyrhythmTool.Run(screen, Values(("notesA", notes.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("span", span)));

        Assert.True(result.Success, result.Message);
        var first = Bar(screen, 0, 0)[0];
        Assert.Equal((value, ratio), (first.Value, first.Tuplet));
        Assert.Empty(SongCheck.Run(screen.Score));
    }

    [Fact]
    public void OneLine_OverABarWithTwoVoices_ReplacesBoth_AndSaysSo_AndUndoBringsThemBack()
    {
        var screen = Open("\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | \\voice :4 0.5 0.5 0.5 0.5 | r.1 |");
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = PolyrhythmTool.Run(screen, Values());

        Assert.True(result.Success, result.Message);
        Assert.Contains("The notes of voice 2 in these bars go too.", result.Message, StringComparison.Ordinal);
        Assert.All(Bar(screen, 0, 0, 1), beat => Assert.Equal(-1, beat.Pitch));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void TwoVoices_OverBarsWithTwoVoices_WritesBothLines()
    {
        const string twoVoices = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | \\voice :4 0.5 0.5 0.5 0.5 | r.1 |";
        var screen = Open(twoVoices);

        var result = PolyrhythmTool.Run(screen, Values(("lines", PolyrhythmTool.TwoVoices)));

        Assert.True(result.Success, result.Message);
        Assert.Equal(12, Bar(screen, 0, 0).Count);
        Assert.Equal(8, Bar(screen, 0, 0, 1).Count);
    }

    [Fact]
    public void ABarOfElevenEighths_IsNamedWithAn()
    {
        var screen = Open("\\title \"T\" . \\track \"A\" \\ts 11 8 :8 0.6 2.6 3.6 5.6 0.6 2.6 3.6 0.6 2.6 3.6 5.6 |");

        Assert.Equal("An 11/8 bar is not a whole number of beats: choose one bar as the span.", PolyrhythmTool.Preview(screen, Values(("span", "One beat"))));
    }
}
