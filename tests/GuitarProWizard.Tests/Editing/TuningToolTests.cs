using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>These tests swap the one static saved-tunings store, so they never run beside another test of it (TuningWindowStateTests).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class TuningToolTests : IDisposable
{
    // Standard tuning sounds E2 A2 D3 G3 B3 E4; alphaTex writes strings from the highest (6 = the lowest).
    private const string Header = "\\title \"T\" . ";
    private const string Song = Header + ":4 0.6 2.6 (0.6 2.5) 0.1 | 5.6 3.5 0.1 r |";
    private const string LowSong = Header + ":4 0.6 0.6 2.5 5.5 |";

    private readonly TempFolder folder = new("tuningtool");

    public TuningToolTests() => TuningTool.Store = new TuningStore(folder.Path);

    public void Dispose() => folder.Dispose();

    private static EditorScreen Open(string song) => new(new EditorSong(TestSongs.FromAlphaTex(song), "", SongPlace.New, [], []));

    private static List<int> Pitches(Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToList();

    private static ToolValues Values(string strings = "0", string tuning = "", string keep = "Keep the sound", string end = "Low end") =>
        ToolValues.Defaults(TuningTool.Fields).With("strings", strings).With("tuning", tuning).With("keep", keep).With("end", end);

    private static ToolValues Saved(string action, string name, string newName = "") =>
        ToolValues.Defaults(TuningTool.Fields).With("savedAction", action).With("savedName", name).With("newName", newName);

    [Fact]
    public void Dialog_StringsIsADropDownOfAsNowAnd3To10_KeepsItsNumbersAsKeys_AndTheRowsHaveShortLabelsWithTheirExplanationInATooltip()
    {
        var strings = TuningTool.Fields.Single(field => field.Key == "strings");
        var tuning = TuningTool.Fields.Single(field => field.Key == "tuning");

        Assert.Equal(["As now", "3", "4", "5", "6", "7", "8", "9", "10"], strings.Choices);
        Assert.Equal(["0", "3", "4", "5", "6", "7", "8", "9", "10"], strings.ChoiceKeys);
        Assert.Equal("As now", strings.ShownTextOf("0"));
        Assert.Equal("Strings", strings.Label);
        Assert.Equal("Tuning", tuning.Label);
        Assert.Contains("lowest string first", tuning.Explanation);
        Assert.DoesNotContain(TuningTool.Fields, field => field.Label.Contains("= as now") || field.Label.Contains("none ="));
    }

    [Fact]
    public void SavedTunings_TheButtonsSaveTheTypedNotes_LoadThemIntoTheTuningRow_RenameAndDelete()
    {
        var saved = EditorTools.Registry.ForId("tuning")!.SavedItems!;

        Assert.Equal("Add the strings with + first, then save.", saved.Save("My D", Values()));
        Assert.Equal("", saved.Save("My D", Values(tuning: "D2 A2 D3 G3 B3 E4")));
        var (loaded, problem) = saved.Load("my d", Values(strings: "7"));
        Assert.Equal("", problem);
        Assert.Equal("D2 A2 D3 G3 B3 E4", loaded.Text("tuning"));
        Assert.Equal("As now", loaded.Text("strings"));
        Assert.Equal("", saved.Rename("My D", "Low Mine"));
        Assert.Equal("", saved.Delete("Low Mine"));
        Assert.Empty(saved.Names);
    }

    [Fact]
    public void Dialog_EveryDefaultIsGood_AndABadTuningSaysWhy()
    {
        Assert.All(TuningTool.Fields, field => Assert.Equal("", field.Problem(field.Default)));
        Assert.NotEqual("", TuningTool.Fields[2].Problem("D2 banana"));
        Assert.NotEqual("", TuningTool.Fields[0].Problem("11"));
    }

    [Fact]
    public void Run_SetsEveryStringsPitch_TheNotesKeepTheirSoundNoteByNote_AndUndoGivesTheSongBackExactly()
    {
        var screen = Open(Song);
        var before = EditTestHelper.SavedContent(screen.Score);
        var sounds = Pitches(screen.Score);

        var result = TuningTool.Run(screen, Values(tuning: "D2 A2 D3 G3 B3 E4"));

        Assert.True(result.Success, result.Message);
        Assert.Equal(sounds, Pitches(screen.Score));
        var first = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.Equal((1, 2), ((int)first.String, (int)first.Fret));
        Assert.Equal("Drop D", screen.Score.Tracks[0].Staves[0].StringTuning.Name);
        Assert.Equal(1, screen.History.UndoSteps);

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(screen.Score));
        Assert.Equal(screen.Score.Tracks[0].Staves[0].Tuning, reopened.Tracks[0].Staves[0].Tuning);

        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Run_ANewStringCountAtTheChosenEnd_KeepsTheSound_AndAnythingOutsideThreeToTenIsRefused()
    {
        var screen = Open(Song);
        var sounds = Pitches(screen.Score);

        Assert.True(TuningTool.Run(screen, Values(strings: "7", end: "Low end")).Success);
        Assert.Equal([35, 40, 45, 50, 55, 59, 64], Tunings.LowToHigh(screen.Score.Tracks[0].Staves[0]));
        Assert.Equal(sounds, Pitches(screen.Score));

        Assert.Equal("A track has 3 to 10 strings.", TuningTool.Run(screen, Values(strings: "2")).Message);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void Preview_ContinuesInLowerCaseAfterTheSemicolon_AndTheRowIsCalledExistingNotes()
    {
        var screen = Open(Song);

        string preview = TuningTool.Preview(screen, Values(strings: "7", end: "Low end"));

        Assert.Contains("); the notes keep their sound.", preview);
        Assert.Equal("Existing notes", TuningTool.Fields.Single(field => field.Key == "keep").Label);
    }

    [Fact]
    public void Run_NotesThatFitNoStringAreListedAndNothingChanges_KeepTheFretsWritesThemAnyway()
    {
        var screen = Open(LowSong);
        var before = EditTestHelper.SavedContent(screen.Score);

        var refused = TuningTool.Run(screen, Values(tuning: "A2 D3 G3 C4 E4 A4"));

        Assert.False(refused.Success);
        Assert.Equal("2 notes cannot keep their sound (bar 1, beat 1; bar 1, beat 2). Nothing was changed; choose Keep the frets to write them anyway.", refused.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(TuningTool.Run(screen, Values(tuning: "A2 D3 G3 C4 E4 A4", keep: "Keep the frets")).Success);
        Assert.Equal([45, 45, 52, 55], Pitches(screen.Score));
    }

    [Fact]
    public void RunAsking_AsksTheWindowsQuestion_YesKeepsTheFrets_NoChangesNothing()
    {
        string asked = "";
        var screen = Open(LowSong);

        var no = TuningTool.RunAsking(screen, Values(tuning: "A2 D3 G3 C4 E4 A4"), question => { asked = question; return false; });

        Assert.False(no.Success);
        Assert.StartsWith("Keep the frets instead?", asked);
        Assert.Equal(0, screen.History.UndoSteps);

        var yes = TuningTool.RunAsking(screen, Values(tuning: "A2 D3 G3 C4 E4 A4"), _ => true);

        Assert.True(yes.Success);
        Assert.Equal([45, 45, 52, 55], Pitches(screen.Score));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void ToolRunner_RunOfTheTuningTool_AsksThroughItsConfirm()
    {
        var screen = Open(LowSong);
        string button = "";
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("tuning", "A2 D3 G3 C4 E4 A4"))
        {
            Confirm = (_, buttonText, removes) => { Assert.False(removes); button = buttonText; return true; },
        };

        Assert.True(runner.Run(EditorTools.Registry.ForId("tuning")!, screen).Success);

        Assert.Equal("Keep the frets", button);
        Assert.Equal([45, 45, 52, 55], Pitches(screen.Score));
    }

    [Fact]
    public void Run_RefusesAStringCountThatDisagreesWithTheTypedNotes_AndAnInstrumentWithoutStrings()
    {
        var screen = Open(Song);
        Assert.Equal("Strings says 7, but the tuning lists 6 notes.", TuningTool.Run(screen, Values(strings: "7", tuning: "D2 A2 D3 G3 B3 E4")).Message);
        Assert.Equal(0, screen.History.UndoSteps);

        var drums = Open(Header + "\\track \"Drums\" \\instrument percussion :4 36 42 38 46 |");
        Assert.Equal("This track has no strings, so it has no tuning.", TuningTool.Run(drums, Values(strings: "7")).Message);
    }

    [Fact]
    public void SavedTuning_IsSavedFromTheSettings_LoadedIntoATrackKeepingTheSound_RenamedAndDeleted()
    {
        var screen = Open(Song);
        var sounds = Pitches(screen.Score);

        var saved = TuningTool.Run(screen, Saved("Save the tuning", "My drop").With("tuning", "C2 G2 C3 F3 A3 D4"));
        Assert.True(saved.Success, saved.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal([36, 43, 48, 53, 57, 62], TuningTool.Store.Find("my drop")!);

        Assert.True(TuningTool.Run(screen, Saved("Load the saved tuning", "My drop")).Success);
        Assert.Equal([36, 43, 48, 53, 57, 62], Tunings.LowToHigh(screen.Score.Tracks[0].Staves[0]));
        Assert.Equal(sounds, Pitches(screen.Score));

        Assert.True(TuningTool.Run(screen, Saved("Rename the saved tuning", "My drop", "Low C")).Success);
        Assert.Equal(["Low C"], TuningTool.Store.Names);
        Assert.True(TuningTool.Run(screen, Saved("Delete the saved tuning", "Low C")).Success);
        Assert.Empty(TuningTool.Store.Names);
        Assert.Equal("There is no saved tuning called Low C.", TuningTool.Run(screen, Saved("Load the saved tuning", "Low C")).Message);
    }

    [Fact]
    public void Tool_IsInTheInstrumentMenusWithCtrlF7_OkChangesTheTuningAndCancelChangesNothing()
    {
        var screen = Open(Song);
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("tuning", "D2 A2 D3 G3 B3 E4"));
        var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

        var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Tuning…");
        var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
        var line = tools.Children!.Single(group => group.Label == "Strings and tuning").Children!.Single(item => item.Label == "Tuning…");

        Assert.Equal("Ctrl+F7", barLine.KeyText);
        Assert.Equal(EditorAction.Tuning, EditorKeys.Find("F7", true, false)!.Action);
        Assert.Equal("Ctrl+F7", line.Shortcut);
        Assert.True(EditorMenuBar.IsEnabled(barLine, new EditorMenuState(true, true, true, true, true, true, true, true, true)));

        var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        Assert.True(cancelled.Run(EditorTools.Registry.ForAction(EditorAction.Tuning)!, screen).Success);
        Assert.Equal(0, screen.History.UndoSteps);

        Assert.True(line.Run!().Success);
        Assert.Equal([38, 45, 50, 55, 59, 64], Tunings.LowToHigh(screen.Score.Tracks[0].Staves[0]));
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void TheWindow_OpensWithNoStringsAndNoNotes_AfterARunOnAnotherTrack_AndKeepsTheTwoTastes()
    {
        var screen = Open("\\track \"One\" :4 0.6 2.5 0.1 0.1 | \\track \"Two\" :4 0.6 2.5 0.1 0.1 |");
        var tool = EditorTools.Registry.ForId("tuning")!;
        ToolValues? opened = null;
        ToolValues? chosen = Values(tuning: "D2 A2 D3 G3 B3 E4", keep: "Keep the frets", end: "High end").With("savedName", "Drop D");
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            opened = request.Values;
            return chosen;
        });
        Assert.True(runner.Run(tool, screen).Success);
        screen.Cursor.NextTrack();
        chosen = null;

        runner.Run(tool, screen);

        Assert.Equal(ToolValues.Defaults(tool.Fields).Text("strings"), opened!.Text("strings"));
        Assert.Equal("", opened.Text("tuning"));
        Assert.Equal("", opened.Text("savedName"));
        Assert.Equal("Keep the frets", opened.Text("keep"));
        Assert.Equal("High end", opened.Text("end"));
    }
}
