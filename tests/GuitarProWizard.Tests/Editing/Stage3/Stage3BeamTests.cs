using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// SS-ED3-RHY-BEAM: Break beam here (the same line again joins) and Reset beams on the selected beats; a Guitar Pro save keeps both (probe RHY-012), the page draws a broken
/// beam as two separate flagged notes, one undo step, bar length and every start time and length are unchanged. Straight beams are not built (alphaTab has no field).
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3BeamTests
{
    // Eight eighth notes in bar 1 (a second voice of quarter notes), then a bar of quarter notes.
    private const string Song =
        "\\title \"T\" . \\track \"G\" :8 5.6 6.6 7.6 8.6 5.6 6.6 7.6 8.6 | :4 5.6 6.6 7.6 8.6 | \\voice :8 7.5 7.5 7.5 7.5 7.5 7.5 7.5 7.5 | r.1 |";

    private static Beat BeatOf(Score score, int bar, int voice, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat];

    private static SelectedItem Item(int bar, int voice, int beat) => new(new BeatPosition(0, 0, bar, voice, beat), null);

    private static string Beams(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
        .Select(beat => BeamTool.Beam.Read(beat)?.Split(' ')[0] ?? "-"));

    /// <summary>Start time, written length and bar length of every beat, so a beam change that moved or cut a note would show.</summary>
    private static string Timing(Score score) => string.Join(",", score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
        .Select(beat => $"{beat.PlaybackStart}:{beat.Duration}.{beat.Dots}:{beat.PlaybackDuration}")) + $"|{string.Join(",", score.MasterBars.Select(master => master.CalculateDuration()))}";

    private static int Flags(Score score) => Stage3Drawing.Symbols(score).Count(symbol => symbol.ToString().StartsWith("Flag", StringComparison.Ordinal));

    [Fact]
    public void Break_OnTheFirstMiddleAndLastNoteAndASecondVoice_IsKeptByASave_UndoneByUndo_AndTimingIsUnchanged()
    {
        var score = TestSongs.FromAlphaTex(Song);
        var before = EditTestHelper.SavedContent(score);
        string timing = Timing(score);
        var command = new Stage3MarkCommand([Item(0, 0, 0), Item(0, 0, 3), Item(0, 0, 7), Item(0, 1, 1)], BeamTool.Beam, "broken after this note");

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        string applied = Beams(score);
        Assert.StartsWith("broken,-,-,broken,-,-,-,broken,", applied);
        Assert.Equal(applied, Beams(TestSongs.RoundTrip(score)));
        Assert.Equal(timing, Timing(TestSongs.RoundTrip(score)));
        Assert.Equal(timing, Timing(score));
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
    }

    [Fact]
    public void ABrokenBeam_IsDrawnAsTwoSeparateFlaggedNotes_AndAJoinedBeamIsKept()
    {
        var score = TestSongs.FromAlphaTex(Song);
        int plainFlags = Flags(score);
        Assert.True(new Stage3MarkCommand([Item(0, 0, 0)], BeamTool.Beam, "broken after this note").Apply(score).Success);

        Assert.Equal(plainFlags + 2, Flags(score));
        Assert.True(new Stage3MarkCommand([Item(0, 0, 1)], BeamTool.Beam, "joined to the next note").Apply(score).Success);
        Assert.Equal("broken,joined", string.Join(",", Beams(score).Split(',').Take(2)));
        Assert.Equal(Beams(score), Beams(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void TheSaveCheck_KeepsBrokenAndJoinedBeams_WithNoRefusalAndNoWarning()
    {
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(new Stage3MarkCommand([Item(0, 0, 0)], BeamTool.Beam, "broken after this note").Apply(score).Success);
        Assert.True(new Stage3MarkCommand([Item(0, 0, 1)], BeamTool.Beam, "joined to the next note").Apply(score).Success);
        var written = Stage2Marks.Read(score);

        var back = Stage2Marks.Read(TestSongs.RoundTrip(score));

        Assert.Equal("", written.LostSentence(back));
        Assert.Empty(written.RoundedParts(back));
    }

    [Fact]
    public void ASongSavedAndReopenedWithNoEdit_HasNoBeamSetting_SoImportedBeamsStayExactlyAsTheyAre()
    {
        var reopened = TestSongs.RoundTrip(TestSongs.FromAlphaTex(Song));

        Assert.All(Beams(reopened).Split(','), text => Assert.Equal("-", text));
    }

    [Fact]
    public void TheLines_AreOnTheMarksMenu_BreakThenJoinThenBreak_AndResetGoesBackInOneStep()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 0), BeatOf(screen.Score, 0, 0, 1));
        var marks = TechniqueMenu.Groups.Single(group => group.Title == "Marks").ToolIds;
        Assert.Contains("beam-break", marks);
        Assert.Contains("beam-reset", marks);
        var breakLine = EditorTools.Registry.ForId("beam-break")!;
        var reset = EditorTools.Registry.ForId("beam-reset")!;

        Assert.True(breakLine.Run(screen, ToolValues.Defaults(breakLine.Fields)).Success);
        Assert.StartsWith("broken,broken,-,-", Beams(screen.Score));
        Assert.True(breakLine.Run(screen, ToolValues.Defaults(breakLine.Fields)).Success);
        Assert.StartsWith("joined,joined,-,-", Beams(screen.Score));
        Assert.True(breakLine.Run(screen, ToolValues.Defaults(breakLine.Fields)).Success);
        Assert.StartsWith("broken,broken,-,-", Beams(screen.Score));
        Assert.True(reset.Run(screen, ToolValues.Defaults(reset.Fields)).Success);
        Assert.StartsWith("-,-,-,-", Beams(screen.Score));
        Assert.Equal("Undo Remove beam", screen.History.UndoText);
        Assert.False(reset.Run(screen, ToolValues.Defaults(reset.Fields)).Success);
    }

    [Fact]
    public void QuarterNotes_HaveNoBeamToBreak_AndAreRefusedWithTheReason()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.SelectRange(BeatOf(screen.Score, 1, 0, 0), BeatOf(screen.Score, 1, 0, 1));
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = EditorTools.Registry.ForId("beam-break")!.Run(screen, ToolValues.Defaults([]));

        Assert.False(result.Success);
        Assert.Equal("A beam joins notes shorter than a quarter note: select eighth notes or shorter.", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void TheLine_SaysJoinBeamHere_OnlyWhenEveryNoteThatCanHaveABeamIsBroken()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        var line = EditorTools.Registry.ForId("beam-break")!;
        Assert.Equal("Break beam here", line.MenuLabelFor(screen, takesCursorNote: false));
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 0), BeatOf(screen.Score, 0, 0, 1));
        Assert.Equal("Break beam here", line.MenuLabelFor(screen));

        Assert.True(line.Run(screen, ToolValues.Defaults(line.Fields)).Success);

        Assert.Equal("Join beam here", line.MenuLabelFor(screen));
        using var folder = new TempFolder("beam-words");
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), null, new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values));
        var labels = menu.Items(MenuTarget.Note).Single(entry => entry.Label == TechniqueMenu.Title).Children!.SelectMany(group => group.Children!).Select(entry => entry.Label);
        Assert.Contains("Join beam here", labels);
        screen.Selection.SelectRange(BeatOf(screen.Score, 0, 0, 0), BeatOf(screen.Score, 0, 0, 2));
        Assert.Equal("Break beam here", line.MenuLabelFor(screen));
        screen.Selection.SelectRange(BeatOf(screen.Score, 1, 0, 0), BeatOf(screen.Score, 1, 0, 1));
        Assert.Equal("Break beam here", line.MenuLabelFor(screen));
    }

    [Fact]
    public void ACopiedBeat_CarriesItsBeamBreak()
    {
        var score = TestSongs.FromAlphaTex(Song);
        Assert.True(new Stage3MarkCommand([Item(0, 0, 1)], BeamTool.Beam, "broken after this note").Apply(score).Success);
        var copied = ClipboardContent.Copy(score, [Item(0, 0, 1)], out string problem);
        Assert.Equal("", problem);

        Assert.True(new PasteCommand(copied!, new BeatPosition(0, 0, 0, 0, 4)).Apply(score).Success);

        Assert.Equal("broken after this note", BeamTool.Beam.Read(BeatOf(score, 0, 0, 4)));
    }
}
