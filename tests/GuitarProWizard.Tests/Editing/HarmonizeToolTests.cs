using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class HarmonizeToolTests
{
    // Standard tuning: G2 A2 B2 C3 in the first bar (C major, so the song key is C), then C3 B2 A2 G2.
    private const string InC = "\\title \"H\" . :4 3.6 5.6 7.6 8.6 | 8.6 7.6 5.6 3.6 |";
    private const string WithChord = "\\title \"H\" . :4 (0.6 2.5 2.4) 3.6 5.6 7.6 |";

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.Harmonize)!;

    private static Beat BeatOf(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static int[] PitchesOf(Beat beat) => beat.Notes.Select(note => (int)note.RealValue).Order().ToArray();

    private static void SelectBar(EditorScreen screen, int bar) => screen.Selection.SelectBars(screen.Score, 0, 0, bar, bar);

    [Fact]
    public void Dialog_StartsOnAThirdAboveInTheSongKey_LeavingChords_AndEveryDefaultIsGood()
    {
        Assert.All(HarmonizeTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        var defaults = ToolValues.Defaults(Tool().Fields);
        Assert.Equal("Third", defaults.Text("add"));
        Assert.Equal("Above", defaults.Text("direction"));
        Assert.Equal("Leave them", defaults.Text("chords"));
        Assert.Equal("Song key", defaults.Text("root"));
    }

    [Fact]
    public void Run_AddsAThirdInTheSongKeyToEveryNote_InOneUndoStep()
    {
        var screen = Open(InC);
        SelectBar(screen, 0);
        var values = ToolValues.Defaults(Tool().Fields);

        Assert.Equal("4 beats get a third above in C/Am.", Tool().Preview!(screen, values));
        var result = Tool().Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal([[43, 47], [45, 48], [47, 50], [48, 52]], Enumerable.Range(0, 4).Select(beat => PitchesOf(BeatOf(screen, 0, beat))));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([43], PitchesOf(BeatOf(screen, 0, 0)));
    }

    [Fact]
    public void Run_OnATiedNote_HoldsTheHarmonyNoteWithATie_ButOnlyWhenTheBeatBeforeGotIt()
    {
        var screen = Open("\\title \"H\" . :4 3.6 -.6 5.6 5.6 |");
        var source = BeatOf(screen, 0, 0).Notes.Single();
        var values = ToolValues.Defaults(Tool().Fields);
        SelectBar(screen, 0);

        var result = Tool().Run(screen, values);

        Assert.True(result.Success, result.Message);
        var first = BeatOf(screen, 0, 0).Notes.Single(note => note.String != source.String);
        var held = BeatOf(screen, 0, 1).Notes.Single(note => note.String == first.String);
        Assert.True(held.IsTieDestination);
        Assert.Same(first, held.TieOrigin);
        Assert.DoesNotContain(BeatOf(screen, 0, 2).Notes, note => note.IsTieDestination);

        Assert.True(screen.Undo().Success);
        screen.Selection.SelectBeat(BeatOf(screen, 0, 1));
        Assert.True(Tool().Run(screen, values).Success);
        Assert.Single(BeatOf(screen, 0, 1).Notes, note => note.IsTieDestination);
        Assert.Equal(2, BeatOf(screen, 0, 1).Notes.Count);
    }

    [Fact]
    public void Run_WithTheDefaultScale_InASongWrittenInAMinor_HarmonizesInTheMinorKey()
    {
        var screen = Open(InC);
        screen.Score.MasterBars[0].KeySignatureType = KeySignatureType.Minor;
        SelectBar(screen, 0);

        Assert.Equal("Song key", ToolValues.Defaults(Tool().Fields).Text("scale"));
        var result = Tool().Run(screen, ToolValues.Defaults(Tool().Fields));

        // A2 (45) gets C3 (48) in A minor, not C sharp (49) from A major.
        Assert.True(result.Success, result.Message);
        Assert.Equal([45, 48], PitchesOf(BeatOf(screen, 0, 1)));
    }

    [Fact]
    public void Run_UsesTheChosenScaleKindAndChordChoice_AndThePreviewCountsTheChordsLeft()
    {
        var screen = Open(WithChord);
        SelectBar(screen, 0);
        var values = ToolValues.Defaults(Tool().Fields);
        Assert.Equal("3 beats get a third above in G/Em, 1 chord is left as it is.", Tool().Preview!(screen, values));

        var rebuild = values.With("chords", "Rebuild them").With("add", "Fifth").With("direction", "Below").With("scale", "Natural Minor").With("root", "A");
        // A fifth below the three low notes is under the open low string, so the run leaves them and the sentence says so.
        Assert.StartsWith("1 beat gets a fifth below. Skipped 3 beats with a note that cannot be played there:", Tool().Preview!(screen, rebuild));
        Assert.True(Tool().Run(screen, rebuild).Success);

        // E3 (52) is the chord's highest note; a fifth below it in A minor is A2 (45).
        Assert.Equal([45, 52], PitchesOf(BeatOf(screen, 0, 0)));
    }

    [Fact]
    public void Tool_IsInTheHarmonyMenusWithCtrlShiftX_OkHarmonizesAndCancelChangesNothing()
    {
        using var folder = new TempFolder("harmonizetool");
        var screen = Open(InC);
        SelectBar(screen, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Harmonize…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Harmony").Children!.Single(item => item.Label == "Harmonize…");

        Assert.Equal("Ctrl+Shift+X", barLine.KeyText);
        Assert.Equal(EditorAction.Harmonize, EditorKeys.Find("X", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+X", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal([43], PitchesOf(BeatOf(screen, 0, 0)));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal([43, 47], PitchesOf(BeatOf(screen, 0, 0)));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void SongKey_InARiffThatFitsThreeKeys_IsTheOneItCentresOn_AndThePreviewNamesIt()
    {
        // E G A B D: C, D and G hold them all.
        var screen = Open("\\title \"H\" . :8 7.5 10.5 12.5 14.5 17.5 r r r |");
        SelectBar(screen, 0);
        var values = ToolValues.Defaults(Tool().Fields);

        Assert.Equal("5 beats get a third above in G/Em.", Tool().Preview!(screen, values));
        Assert.True(Tool().Run(screen, values).Success);

        // Over D4 (62) comes F sharp (66), not F.
        Assert.Equal([62, 66], PitchesOf(BeatOf(screen, 0, 4)));
    }
}
