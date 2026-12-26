using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public sealed class PitchRemapToolTests : IDisposable
{
    // Standard tuning: E2 A2 D3 G3 in the first bar, then the same four notes backwards.
    private const string FourNotes = "\\title \"R\" . :4 0.6 0.5 0.4 0.3 | 0.3 0.4 0.5 0.6 |";

    private readonly TempFolder folder = new("remaptool");

    public PitchRemapToolTests() => PitchRemapTool.Store = new RemapTableStore(folder.Path);

    public void Dispose() => folder.Dispose();

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.RemapPitches)!;

    private static int[] PitchesOfBar(EditorScreen screen, int bar) =>
        screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToArray();

    private static void SelectBar(EditorScreen screen, int bar) => screen.Selection.SelectBars(screen.Score, 0, 0, bar, bar);

    private static ToolValues Values(string rules) => ToolValues.Defaults(Tool().Fields).With("rules", rules);

    [Fact]
    public void DrumNotesOnly_TheToolChangesTheirDrums_ByTheExactRules_AndUndoPutsThemBack()
    {
        var screen = Open("\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |");
        SelectBar(screen, 0);
        int[] Sounds() => [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(GuitarProWizard.Core.Music.MusicReader.SoundingPitch)];

        Assert.Equal([36, 38, 42], RemapDrumsCommand.FoundSounds(screen.Score, screen.Selection.Items));
        Assert.Empty(RemapRows.FoundPitches(screen.Score, screen.Selection.Items));
        Assert.True(Tool().Run(screen, Values("D2>C2, F#2>D2, D>G")).Success);

        Assert.Equal([36, 38, 36, 38], Sounds());
        screen.Undo();
        Assert.Equal([36, 42, 38, 42], Sounds());
        Assert.Equal("No selected drum hit changes with this table.", Tool().Run(screen, Values("D>G")).Message);
        Assert.StartsWith("Skipped 1 drum hit: bar 1 (Snare). The track's kit has no such drum", Tool().Run(screen, Values("D2>C#1")).Message);
    }

    [Fact]
    public void TheDialogStartsWithNoRule_SoOkWithNoRowChangedChangesNothing()
    {
        var screen = Open(FourNotes);
        SelectBar(screen, 0);
        var defaults = ToolValues.Defaults(Tool().Fields);

        Assert.Equal("", defaults.Text("rules"));
        Assert.StartsWith("0 notes change pitch.", Tool().Preview!(screen, defaults));
        var result = Tool().Run(screen, defaults);

        Assert.False(result.Success);
        Assert.Equal("No selected note changes with this table.", result.Message);
        Assert.Equal([40, 45, 50, 55], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void GuitarAndDrumsSelectedTogether_BothChangeInOneUndoStep_WithoutASkippedMessage()
    {
        var screen = Open("\\title \"T\" . \\track \"Guitar\" :4 0.6 0.5 0.4 0.3 | \\track \"Drums\" \\instrument percussion :4 36 42 38 42 |");
        screen.Selection.SelectBars(screen.Score, 0, 1, 0, 0);
        int[] DrumSounds() => [.. screen.Score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(GuitarProWizard.Core.Music.MusicReader.SoundingPitch)];
        int[] GuitarPitches() => [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue)];

        var result = Tool().Run(screen, Values("D3>E3, drum 38>36"));

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal([40, 45, 52, 55], GuitarPitches());
        Assert.Equal([36, 42, 36, 42], DrumSounds());
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([40, 45, 50, 55], GuitarPitches());
        Assert.Equal([36, 42, 38, 42], DrumSounds());
        Assert.Equal("No selected note or drum hit changes with this table.", Tool().Run(screen, Values("C>C")).Message);
    }

    [Fact]
    public void Rows_OnePerPitchFound_ShowWhatTheTableGivesThem_AndKeepTheRulesNoRowShows()
    {
        var (rows, kept) = RemapRows.Read("D>G, D2>A2, M3>P4, B5>C6", [38, 40, 50]);

        Assert.Equal([new RemapRow(38, 45), new RemapRow(40, 40), new RemapRow(50, 55)], rows);
        Assert.Equal("D>G, M3>P4, B5>C6", kept);
        Assert.Equal("D2>A2, E2>F2, D>G, M3>P4, B5>C6", RemapRows.Write([rows[0], new RemapRow(40, 41), rows[2]], kept));
        Assert.Equal("D3>D3, D>G", RemapRows.Write([new RemapRow(50, 50)], "D>G"));
        Assert.Equal("", RemapRows.Write([new RemapRow(50, 50)], ""));
    }

    // Drop D: the open low string is D2, the number of the snare. The second drum bar puts the electric snare (40) in the kit.
    private const string DropDAndSnare = "\\title \"T\" . \\track \"Guitar\" \\tuning E4 B3 G3 D3 A2 D2 :4 0.6 0.6 0.6 0.6 | \\track \"Drums\" \\instrument percussion :4 38 38 38 38 | 40 40 40 40 |";

    private static int[] DrumsOfSecondTrack(EditorScreen screen) =>
        [.. screen.Score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(GuitarProWizard.Core.Music.MusicReader.SoundingPitch)];

    [Theory]
    [InlineData("D2>E2", 40, 38)]
    [InlineData("drum 38>40", 38, 40)]
    public void GuitarAndSnareOfOneNumber_EachHasItsOwnRules(string rules, int guitar, int snare)
    {
        var screen = Open(DropDAndSnare);
        screen.Selection.SelectBars(screen.Score, 0, 1, 0, 0);

        var result = Tool().Run(screen, Values(rules));

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message);
        Assert.Equal([guitar, guitar, guitar, guitar], PitchesOfBar(screen, 0));
        Assert.Equal([snare, snare, snare, snare], DrumsOfSecondTrack(screen));
        Assert.True(screen.Undo().Success);
        Assert.Equal([38, 38, 38, 38], PitchesOfBar(screen, 0));
        Assert.Equal([38, 38, 38, 38], DrumsOfSecondTrack(screen));
    }

    [Fact]
    public void Rows_DrumsHaveRowsOfTheirOwn_WithExactRulesOnly()
    {
        // A rule for every octave leaves the kick row as it is, as the run does.
        Assert.Equal([new RemapRow(36, 36, true)], RemapRows.Read("C>D", [], [36]).Rows);

        var (rows, kept) = RemapRows.Read("D2>E2", [38], [38]);
        Assert.Equal([new RemapRow(38, 40), new RemapRow(38, 38, true)], rows);
        Assert.Equal("D2>E2", RemapRows.Write(rows, kept));
        Assert.Equal("drum 38>40", RemapRows.Write([new RemapRow(38, 38), new RemapRow(38, 40, true)], ""));
    }

    [Fact]
    public void Rows_AnOldTableOnDrumsAlone_ShowsInTheDrumRows_AndIsWrittenWithTheDrumMark()
    {
        var (rows, kept) = RemapRows.Read("D2>C2", [], [38]);

        Assert.Equal([new RemapRow(38, 36, true)], rows);
        Assert.Equal("drum 38>36", RemapRows.Write(rows, kept));
        Assert.Equal("", RemapRows.Write([new RemapRow(38, 38, true)], kept));
    }

    [Fact]
    public void Rows_DrumRulesOfSoundsNotInTheSelection_AreKept()
    {
        var (rows, kept) = RemapRows.Read("drum 36>38, drum 42>44", [], [42]);

        Assert.Equal([new RemapRow(42, 44, true)], rows);
        Assert.Equal("drum 36>38", kept);
    }

    [Fact]
    public void Hint_AsksForNoWrittenRule() =>
        Assert.Equal("Pick what each note or drum becomes; a row left as it is changes nothing.", PitchRemapTool.Fields[0].Explanation);

    [Fact]
    public void ASelectionOfRests_OpensNoWindow_AndSaysWhy()
    {
        var screen = Open("\\title \"R\" . :4 r r r r |");
        SelectBar(screen, 0);
        bool wasAsked = false;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            wasAsked = true;
            return null;
        });

        var result = runner.Run(Tool(), screen);

        Assert.False(wasAsked);
        Assert.Equal("The selection has no notes.", result.Message);
    }

    [Fact]
    public void Guide_SaysNothingOfRulesWrittenAsText()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "GuitarProWizard.sln")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        string guide = File.ReadAllText(Path.Combine(root.FullName, "docs", "manual", "guide.md")).ReplaceLineEndings("\n");
        int start = guide.IndexOf("- **Remap pitches**", StringComparison.Ordinal);
        string part = guide[start..guide.IndexOf("\n- **", start + 1, StringComparison.Ordinal)];

        Assert.DoesNotContain("written as text", part);
        Assert.DoesNotContain("**Rules**", part);
    }

    [Fact]
    public void Rows_FoundPitches_AreTheSelectedNotesLowestFirst_EachOnce()
    {
        var screen = Open(FourNotes);
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

        Assert.Equal([40, 45, 50, 55], RemapRows.FoundPitches(screen.Score, screen.Selection.Items));
    }

    [Fact]
    public void SavedTables_TheButtonsSaveLoadRenameAndDelete_AndTheOldActionRowsAreReplaced()
    {
        var saved = Tool().SavedItems!;

        Assert.Equal(["tableAction", "tableName", "newName"], saved.ReplacedKeys);
        Assert.Equal("", saved.Save("Drop D", Values("E>D")));
        Assert.NotEqual("", saved.Save("Bad", Values("X>D")));
        Assert.DoesNotContain("Bad", saved.Names);
        var (loaded, problem) = saved.Load("drop d", Values("D>G"));
        Assert.Equal("", problem);
        Assert.Equal("E>D", loaded.Text("rules"));
        Assert.Equal("", saved.Rename("Drop D", "Low"));
        Assert.Equal(["Low"], saved.Names);
        Assert.Equal("", saved.Delete("Low"));
        Assert.Empty(saved.Names);
        Assert.Equal("There is no saved table called Low.", saved.Delete("Low"));
        Assert.Equal("There is no saved table called Low.", saved.Load("Low", Values("D>G")).Problem);
    }

    [Fact]
    public void Dialog_EveryDefaultIsGood_AndABadRuleSaysWhy()
    {
        Assert.All(PitchRemapTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        Assert.NotEqual("", PitchRemapTool.Fields[0].Problem("D>"));
        Assert.Equal("", PitchRemapTool.Fields[0].Problem(""));
    }

    [Fact]
    public void Run_RemapsInOneUndoStep_ChainedRulesNeverMerge_AndUndoPutsTheNotesBack()
    {
        var screen = Open(FourNotes);
        SelectBar(screen, 0);

        Assert.Equal("2 notes change pitch.", Tool().Preview!(screen, Values("D3>G3, G3>A3")));
        var result = Tool().Run(screen, Values("D3>G3, G3>A3"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([40, 45, 55, 57], PitchesOfBar(screen, 0));
        Assert.Equal([55, 50, 45, 40], PitchesOfBar(screen, 1));
        Assert.Equal(1, screen.History.UndoSteps);

        Assert.True(screen.Undo().Success);
        Assert.Equal([40, 45, 50, 55], PitchesOfBar(screen, 0));
    }

    [Fact]
    public void Tool_IsInTheToolsMenuAndTheRightClickWithCtrlShiftR_OkRemapsAndCancelChangesNothing()
    {
        var screen = Open(FourNotes);
        SelectBar(screen, 0);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("rules", "E2>F2"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Remap pitches…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Pitch").Children!.Single(item => item.Label == "Remap pitches…");

        Assert.Equal("Ctrl+Shift+R", barLine.KeyText);
        Assert.Equal(EditorAction.RemapPitches, EditorKeys.Find("R", true, true)!.Action);
        Assert.Equal("Ctrl+Shift+R", line.Shortcut);

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(Tool(), screen).Success);
        Assert.Equal([40, 45, 50, 55], PitchesOfBar(screen, 0));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal([41, 45, 50, 55], PitchesOfBar(screen, 0));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void SavedTable_SaveThenLoadThenRename_AndNamesTheBeatsItSkips()
    {
        var screen = Open(FourNotes);
        SelectBar(screen, 0);
        var save = Values("A2>B2").With("tableAction", "Save the rules as the table").With("tableName", "Up a step");
        Assert.True(Tool().Run(screen, save).Success);
        Assert.Equal("A2>B2", PitchRemapTool.Store.Find("Up a step"));

        var load = Values("").With("tableAction", "Load the saved table").With("tableName", "up a step");
        Assert.DoesNotContain("Saved tables", Tool().Preview!(screen, load));
        Assert.Equal("There is no saved table called Nope.", Tool().Run(screen, load.With("tableName", "Nope")).Message);

        Assert.True(Tool().Run(screen, Values("").With("tableAction", "Rename the table").With("tableName", "Up a step").With("newName", "Step")).Success);
        Assert.Equal(["Step"], PitchRemapTool.Store.Names);

        // D2 is below the lowest string: the only beat that would change is skipped and named.
        var skipped = Tool().Run(screen, Values("E2>D2"));
        Assert.False(skipped.Success);
        Assert.Equal("Skipped 1 beat with a note that cannot be played there: bar 1, beat 1. Choose a smaller step or another octave, or a track whose strings reach that pitch.", skipped.Message);
    }

    private const string InTheBeatAlready = "because its new drum is played in the same beat already";

    private static EditorScreen OpenDrums(string beat)
    {
        var score = Stage2.Stage2MarkHelper.WithStandardDrumList(TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"Drums\" \\instrument percussion :4 {beat} r r r |"));
        return new(new EditorSong(score, "", SongPlace.New, [], []));
    }

    private static int[] DrumsOfTheFirstBeat(EditorScreen screen) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes.Select(GuitarProWizard.Core.Music.MusicReader.SoundingPitch).Order()];

    [Theory]
    [InlineData("(49 36 36)", "drum 49>51", new[] { 36, 36, 51 })]
    [InlineData("(36 36 42)", "drum 36>35", new[] { 35, 35, 42 })]
    [InlineData("(36 38)", "drum 36>38, drum 38>36", new[] { 36, 38 })]
    public void DrumRemap_ADoubledDrum_DoesNotHoldItsBeatBack(string beat, string rules, int[] drums)
    {
        var screen = OpenDrums(beat);
        SelectBar(screen, 0);
        var before = DrumsOfTheFirstBeat(screen);

        var result = Tool().Run(screen, Values(rules));

        Assert.True(result.Success, result.Message);
        Assert.Equal("", result.Message ?? "");
        Assert.Equal(drums, DrumsOfTheFirstBeat(screen));
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, DrumsOfTheFirstBeat(screen));
    }

    [Fact]
    public void DrumRemap_OnlyTheHitThatWouldDoubleADrumStays()
    {
        var screen = OpenDrums("(35 36 40)");
        SelectBar(screen, 0);

        var result = Tool().Run(screen, Values("drum 40>38, drum 35>36"));

        Assert.True(result.Success, result.Message);
        Assert.Equal([35, 36, 38], DrumsOfTheFirstBeat(screen));
        Assert.StartsWith($"Skipped 1 drum hit, {InTheBeatAlready}: bar 1 ({DrumKit.NameOf(35)}).", result.Message);
        Assert.DoesNotContain("has no such drum", result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("(36 38 40)", "drum 36>38, drum 38>40", "Skipped 2 drum hits, because their new drum is played in the same beat already")]
    [InlineData("(45 47)", "drum 47>45", "Skipped 1 drum hit, because its new drum is played in the same beat already")]
    public void DrumRemap_WhenEveryChangeWouldDoubleADrum_NothingChanges_AndTheSentenceSaysWhy(string beat, string rules, string start)
    {
        var screen = OpenDrums(beat);
        SelectBar(screen, 0);
        var before = DrumsOfTheFirstBeat(screen);

        var result = Tool().Run(screen, Values(rules));

        Assert.False(result.Success);
        Assert.StartsWith(start, result.Message);
        Assert.Equal(before, DrumsOfTheFirstBeat(screen));
    }
}
