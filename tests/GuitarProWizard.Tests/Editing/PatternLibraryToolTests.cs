using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

[Collection(PatternStoreCollection.Name)]
public class PatternLibraryToolTests
{
    private const string Song = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 |";

    private static EditorTool Tool() => EditorTools.Registry.ForAction(EditorAction.PatternLibrary)!;

    private static EditorScreen Open()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Song), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static List<int> Pitches(EditorScreen screen, int bar) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat => beat.Notes.Count > 0 ? (int)beat.Notes[0].RealValue : -1)];

    /// <summary>Runs the body with a library in a folder of its own.</summary>
    private static void WithLibrary(Action<PatternLibraryStore> body)
    {
        using var folder = new TempFolder("patterntool");
        var old = PatternLibraryTool.Store;
        PatternLibraryTool.Store = new PatternLibraryStore(folder.Path);
        try
        {
            body(PatternLibraryTool.Store);
        }
        finally
        {
            PatternLibraryTool.Store = old;
        }
    }

    [Fact]
    public void Dialog_EveryDefaultIsGood_AndThePreviewListsTheMatchingPatterns()
    {
        WithLibrary(_ =>
        {
            var screen = Open();
            Assert.All(Tool().Fields, field => Assert.Equal("", field.Problem(field.Default)));
            var values = ToolValues.Defaults(Tool().Fields).With("name", "Folk arpeggio").With("search", "walk");

            Assert.Equal("Inserts Folk arpeggio at the selection, moved into the key. Patterns: Walking bass (Built-in).", Tool().Preview!(screen, values));
        });
    }

    [Fact]
    public void SaveOverAnExistingName_AsksToReplaceFirst_AndAFreshNameAsksNothing()
    {
        WithLibrary(store =>
        {
            using var folder = new TempFolder("patterntoolreplace");
            var screen = Open();
            var asked = new List<(string Question, string Button)>();
            bool answer = false;
            var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("action", "Save the selection as the pattern").With("name", "Mine"))
            {
                Confirm = (question, button) =>
                {
                    asked.Add((question, button));
                    return answer;
                },
            };

            Assert.True(runner.Run(Tool(), screen).Success);
            Assert.Empty(asked);

            runner.Run(Tool(), screen);
            Assert.Equal([("Replace the pattern Mine?\n\nA saved pattern with this name already exists.", "Replace")], asked);

            answer = true;
            Assert.True(runner.Run(Tool(), screen).Success);
            Assert.NotNull(store.Find(PatternKinds.Notes, "Mine"));
        });
    }

    [Fact]
    public void Delete_AsksFirstAndKeepsThePatternOnNo_AndTheActionIsNeverRemembered_NorRepeated()
    {
        WithLibrary(store =>
        {
            using var folder = new TempFolder("patterntoolsettings");
            var screen = Open();
            Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("action", "Save the selection as the pattern").With("name", "Mine")).Success);
            var asked = new List<string>();
            bool answer = false;
            var settings = new ToolSettingsStore(folder.Path);
            var runner = new ToolRunner(settings, request => request.Values.With("action", "Delete the pattern").With("name", "Mine"))
            {
                Confirm = (question, _) =>
                {
                    asked.Add(question);
                    return answer;
                },
            };

            runner.Run(Tool(), screen);
            Assert.Equal(["Delete the pattern Mine?\n\nThis cannot be undone."], asked);
            Assert.NotNull(store.Find(PatternKinds.Notes, "Mine"));

            answer = true;
            Assert.True(runner.Run(Tool(), screen).Success);
            Assert.Null(store.Find(PatternKinds.Notes, "Mine"));

            // The next opening, in this run or after a restart, starts on Insert; Repeat last tool has nothing to repeat.
            Assert.Equal("Insert the pattern", settings.Load(Tool()).Text("action"));
            Assert.Equal("Insert the pattern", new ToolSettingsStore(folder.Path).Load(Tool()).Text("action"));
            Assert.False(runner.RepeatLast(screen, EditorTools.Registry).Success);
        });
    }

    [Fact]
    public void AnActionSavedByAnEarlierVersion_IsIgnored_ButTheOtherSettingsAreKept()
    {
        using var folder = new TempFolder("patterntoolold");
        var settings = new ToolSettingsStore(folder.Path);
        settings.Save(Tool().Id, ToolValues.Defaults(Tool().Fields).With("action", "Delete the pattern").With("name", "Old"));

        var loaded = settings.Load(Tool());

        Assert.Equal("Insert the pattern", loaded.Text("action"));
        Assert.Equal("Old", loaded.Text("name"));
    }

    [Fact]
    public void Insert_WritesTheSavedPatternIntoTheSongKeyAsOneUndoStep()
    {
        WithLibrary(_ =>
        {
            var screen = Open();
            var before = Pitches(screen, 0);
            var values = ToolValues.Defaults(Tool().Fields).With("name", "Walking bass").With("key", "Leave as saved");

            var result = Tool().Run(screen, values);

            Assert.True(result.Success, result.Message);
            Assert.Equal([48, 50, 52, 55], Pitches(screen, 0));
            Assert.Equal(1, screen.History.UndoSteps);
            Assert.True(screen.Undo().Success);
            Assert.Equal(before, Pitches(screen, 0));
        });
    }

    [Fact]
    public void Insert_MovesIntoTheChosenKey_DegreeByDegree()
    {
        WithLibrary(_ =>
        {
            var screen = Open();
            var values = ToolValues.Defaults(Tool().Fields).With("name", "walking bass").With("key", "D");

            Assert.True(Tool().Run(screen, values).Success);

            Assert.Equal([50, 52, 54, 57], Pitches(screen, 0));
        });
    }

    [Fact]
    public void Save_StoresTheSelectionInAFolder_ThenRenameMoveAndDeleteChangeOnlyTheLibrary()
    {
        WithLibrary(store =>
        {
            var screen = Open();
            var save = ToolValues.Defaults(Tool().Fields).With("action", "Save the selection as the pattern").With("name", "Mine").With("folder", "Riffs");

            Assert.True(Tool().Run(screen, save).Success);
            Assert.Equal([40, 42, 43, 45], store.Find(PatternKinds.Notes, "Mine")!.Notes!.Steps.Select(step => step.Pitches[0]));
            Assert.Equal("Riffs", store.Find(PatternKinds.Notes, "Mine")!.Folder);

            Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("action", "Rename the pattern").With("name", "Mine").With("newName", "Yours")).Success);
            Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("action", "Move the pattern to the folder").With("name", "Yours").With("folder", "Other")).Success);
            Assert.Equal("Other", store.Find(PatternKinds.Notes, "Yours")!.Folder);
            Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("action", "Delete the pattern").With("name", "Yours")).Success);
            Assert.Null(store.Find(PatternKinds.Notes, "Yours"));
            Assert.Equal(0, screen.History.UndoSteps);

            var missing = Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("name", "Nope"));
            Assert.False(missing.Success);
            Assert.Equal("There is no saved pattern called Nope.", missing.Message);
        });
    }

    [Fact]
    public void SaveRenameMoveAndDelete_EachSayWhatWasDone()
    {
        WithLibrary(_ =>
        {
            var screen = Open();
            ToolValues Values(string action) => ToolValues.Defaults(Tool().Fields).With("action", action);

            Assert.Equal("Saved the pattern Mine in the folder Riffs.", Tool().Run(screen, Values("Save the selection as the pattern").With("name", "Mine").With("folder", "Riffs")).Message);
            Assert.Equal("Renamed the pattern Mine to Yours.", Tool().Run(screen, Values("Rename the pattern").With("name", "Mine").With("newName", "Yours")).Message);
            Assert.Equal("Moved the pattern Yours to the folder Other.", Tool().Run(screen, Values("Move the pattern to the folder").With("name", "Yours").With("folder", "Other")).Message);
            Assert.Equal("Deleted the pattern Yours.", Tool().Run(screen, Values("Delete the pattern").With("name", "Yours")).Message);
        });
    }

    [Fact]
    public void Tool_IsInTheGenerateMenusWithCtrlShiftF9_OkRunsAndCancelChangesNothing()
    {
        WithLibrary(_ =>
        {
            using var folder = new TempFolder("patterntoolmenu");
            var screen = Open();
            var chosen = ToolValues.Defaults(Tool().Fields).With("name", "Walking bass").With("key", "Leave as saved");
            var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => chosen);
            var menu = new EditorMenu(screen, new EditorToolbar(screen), new EditorKeyActions(screen, new EditorToolbar(screen)), null, runner);

            var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Pattern library...");
            var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
            var line = tools.Children!.Single(group => group.Label == PatternLibraryTool.Group).Children!.Single(item => item.Label == "Pattern library...");

            Assert.Equal("Ctrl+Shift+F9", barLine.KeyText);
            Assert.Equal(EditorAction.PatternLibrary, EditorKeys.Find("F9", true, true)!.Action);
            Assert.Equal("Ctrl+Shift+F9", line.Shortcut);

            var cancelled = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
            Assert.True(cancelled.Run(Tool(), screen).Success);
            Assert.Equal([40, 42, 43, 45], Pitches(screen, 0));
            Assert.Equal(0, screen.History.UndoSteps);

            Assert.True(line.Run!().Success);
            Assert.Equal([48, 50, 52, 55], Pitches(screen, 0));
            Assert.Equal(1, screen.History.UndoSteps);
        });
    }
}
