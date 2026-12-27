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
            var asked = new List<(string Question, string Button, bool Removes)>();
            bool answer = false;
            // After a No the window opens again: it is filled in once and then cancelled.
            bool isFilled = false;
            var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
            {
                isFilled = !isFilled;
                return isFilled || answer ? request.Values.With("action", "Save the selection as the pattern").With("name", "Mine") : null;
            })
            {
                Confirm = (question, button, removes) =>
                {
                    asked.Add((question, button, removes));
                    return answer;
                },
            };

            answer = true;
            Assert.True(runner.Run(Tool(), screen).Success);
            Assert.Empty(asked);

            answer = false;
            isFilled = false;
            runner.Run(Tool(), screen);
            Assert.Equal([("Replace the pattern Mine?\n\nA saved pattern with this name already exists. Replacing it cannot be undone.", "Replace", false)], asked);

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
            // After a No the window opens again: it is filled in once and then cancelled.
            bool isFilled = false;
            var runner = new ToolRunner(settings, request =>
            {
                isFilled = !isFilled;
                return isFilled || answer ? request.Values.With("action", "Delete the pattern").With("name", "Mine") : null;
            })
            {
                Confirm = (question, _, removes) =>
                {
                    Assert.True(removes);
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

    [Theory]
    [InlineData("Delete the pattern", "Walking bass", "The patterns that come with ScoreShaper keep their name, folder and place; save a copy under your own name.")]
    [InlineData("Delete the pattern", "Nope", "There is no saved pattern called Nope.")]
    [InlineData("Save the selection as the pattern", "Walking bass", "The patterns that come with ScoreShaper keep their name, folder and place; save a copy under your own name.")]
    public void AChangeThatCannotBeDone_IsRefusedWithoutAQuestion(string action, string name, string sentence)
    {
        WithLibrary(_ =>
        {
            var (result, asked) = RunAndListQuestions(Open(), action, name);

            Assert.Equal(sentence, result.Message);
            Assert.False(result.Success);
            Assert.Equal(0, asked);
        });
    }

    [Fact]
    public void SaveWithNothingSelected_OverASavedName_AsksNothing()
    {
        WithLibrary(_ =>
        {
            Assert.True(Tool().Run(Open(), ToolValues.Defaults(Tool().Fields).With("action", "Save the selection as the pattern").With("name", "Mine")).Success);
            var screen = Open();
            screen.Selection.Clear();

            var (result, asked) = RunAndListQuestions(screen, "Save the selection as the pattern", "Mine");

            Assert.False(result.Success);
            Assert.NotEqual("", result.Message);
            Assert.Equal(0, asked);
        });
    }

    private static (EditResult Result, int Asked) RunAndListQuestions(EditorScreen screen, string action, string name)
    {
        using var folder = new TempFolder("patterntoolcheck");
        int asked = 0;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("action", action).With("name", name))
        {
            Confirm = (_, _, _) =>
            {
                asked++;
                return true;
            },
        };
        var result = runner.Run(Tool(), screen);
        return (result, asked);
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

    private static readonly string SaveAction = "Save the selection as the pattern";

    private static EditorScreen OpenBars(string bars, int lastBar)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 " + bars), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, lastBar);
        return screen;
    }

    private static EditResult SaveSelection(EditorScreen screen) =>
        Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("action", SaveAction).With("name", "Mine"));

    private static List<(int Length, int Pitch)> Written(EditorScreen screen, int bar) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats.Select(beat => ((int)beat.DisplayDuration, beat.Notes.Count > 0 ? (int)beat.Notes[0].RealValue : -1))];

    [Fact]
    public void Save_TakesAPatternOfTwoBars_AndTheInsertWritesBothBarsElsewhere()
    {
        WithLibrary(_ =>
        {
            var screen = OpenBars("0.6 2.6 3.6 5.6 | 7.6.2 8.6.2 | 0.6.1 | 0.6.1 |", 1);

            var saved = SaveSelection(screen);

            Assert.True(saved.Success, saved.Message);
            screen.Selection.SelectBars(screen.Score, 0, 0, 2, 2);
            Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("name", "Mine").With("key", "Leave as saved")).Success);
            Assert.Equal(Written(screen, 0), Written(screen, 2));
            Assert.Equal(Written(screen, 1), Written(screen, 3));
            Assert.True(screen.Undo().Success);
            Assert.Equal([(3840, 40)], Written(screen, 2));
        });
    }

    [Fact]
    public void Save_ANoteHeldOverTheBarLine_StaysOneStep()
    {
        WithLibrary(store =>
        {
            var screen = OpenBars("r r r 5.6 | -.6 r r r |", 1);

            Assert.True(SaveSelection(screen).Success);

            var notes = store.Find(PatternKinds.Notes, "Mine")!.Notes!;
            Assert.Equal([(2880, 1920)], notes.Steps.Select(step => (step.Start, step.Length)));
            Assert.Equal(7680, notes.LengthTicks);
        });
    }

    [Fact]
    public void Save_AnEmptyLastBar_CountsAsAWholeBar()
    {
        WithLibrary(store =>
        {
            var screen = OpenBars("0.6 0.6 0.6 0.6 |", 0);
            Assert.True(screen.Apply(new InsertBarsCommand(1, 1)).Success);
            screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);

            var saved = SaveSelection(screen);

            Assert.True(saved.Success, saved.Message);
            Assert.Equal(7680, store.Find(PatternKinds.Notes, "Mine")!.Notes!.LengthTicks);
        });
    }

    [Fact]
    public void Save_RefusesTwoTracks_TwoVoices_AndMoreThanSixteenBars()
    {
        WithLibrary(_ =>
        {
            var twoTracks = OpenBars("0.6 0.6 0.6 0.6 | \\track \"B\" :4 0.6 0.6 0.6 0.6 |", 0);
            twoTracks.Selection.SelectBars(twoTracks.Score, 0, 1, 0, 0);
            var twoVoices = OpenBars("0.6 0.6 0.6 0.6 |", 0);
            Assert.True(twoVoices.Apply(new MoveToVoiceCommand([new SelectedItem(new BeatPosition(0, 0, 0, 0, 1), null)], 2)).Success);
            twoVoices.Selection.SelectBars(twoVoices.Score, 0, 0, 0, 0);
            var tooLong = OpenBars(string.Concat(Enumerable.Repeat("0.6.1 | ", 17)), 16);

            Assert.Equal("Select the music of one track and one voice.", SaveSelection(twoTracks).Message);
            Assert.Equal("Select the music of one track and one voice.", SaveSelection(twoVoices).Message);
            Assert.Equal("The pattern is too long. It can last as long as 16 bars of 4/4.", SaveSelection(tooLong).Message);
        });
    }

    [Theory]
    [InlineData(10, "")]
    [InlineData(11, "The pattern is too long. It can last as long as 16 bars of 4/4.")]
    public void Problem_TheLongestPatternIsALength_NotACountOfBars(int barsOfTwelveEight, string problem)
    {
        const int barOfTwelveEight = 5760;
        var notes = new PatternNotes(barsOfTwelveEight * barOfTwelveEight, false, 0, "Major", [new PatternStep(0, 480, [60])]);

        Assert.Equal(problem, new LibraryPattern("P", "", PatternKinds.Notes, new Dictionary<string, string>(), notes).Problem());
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
            var outOfFolder = Values("Move the pattern to the folder").With("name", "Yours").With("folder", "");
            Assert.StartsWith("Takes Yours out of its folder.", Tool().Preview!(screen, outOfFolder), StringComparison.Ordinal);
            Assert.Equal("Moved the pattern Yours out of its folder.", Tool().Run(screen, outOfFolder).Message);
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

            var barLine = EditorMenuBar.Menus.Single(bar => bar.Title == EditorMenuBar.ToolsMenuTitle).Lines.Single(item => item.Label == "Pattern library…");
            var tools = menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle);
            var line = tools.Children!.Single(group => group.Label == PatternLibraryTool.Group).Children!.Single(item => item.Label == "Pattern library…");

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

    private static readonly int[] Motif = [52, 53, 55, 57];

    private static EditorScreen OpenInAMinor()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 2.4 3.4 5.4 7.4 | 0.6 0.6 0.6 0.6 |"), "", SongPlace.New, [], []));
        foreach (var masterBar in screen.Score.MasterBars)
        {
            masterBar.KeySignatureType = AlphaTab.Model.KeySignatureType.Minor;
        }

        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static EditResult Insert(EditorScreen screen, string name, params (string Key, string Value)[] changes)
    {
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);
        var values = changes.Aggregate(ToolValues.Defaults(Tool().Fields).With("name", name), (current, change) => current.With(change.Key, change.Value));
        return Tool().Run(screen, values);
    }

    [Fact]
    public void InAMinorSong_ASavedPatternKeepsItsNotes_AlsoOneSavedAsTheRelativeMajor()
    {
        WithLibrary(store =>
        {
            var screen = OpenInAMinor();
            Assert.True(Tool().Run(screen, ToolValues.Defaults(Tool().Fields).With("action", "Save the selection as the pattern").With("name", "Mine")).Success);
            var saved = store.Find(PatternKinds.Notes, "Mine")!.Notes!;
            Assert.Equal((9, "Natural Minor"), (saved.Root, saved.Scale));

            Assert.True(Insert(screen, "Mine").Success);
            Assert.Equal(Motif, Pitches(screen, 1));

            var earlier = new PatternNotes(3840, false, 0, "Major", [.. Motif.Select((pitch, index) => new PatternStep(index * 960, 960, [pitch]))]);
            store.Save(new LibraryPattern("Earlier", "", PatternKinds.Notes, new Dictionary<string, string>(), earlier));
            var again = OpenInAMinor();
            Assert.True(Insert(again, "Earlier").Success);
            Assert.Equal(Motif, Pitches(again, 1));
        });
    }

    [Fact]
    public void SongKeyRoot_WithNaturalMinor_IsTheMinorRootOfAMinorSong()
    {
        WithLibrary(store =>
        {
            var pattern = new PatternNotes(1920, false, 0, "Major", [new PatternStep(0, 960, [60]), new PatternStep(960, 960, [64])]);
            store.Save(new LibraryPattern("Third", "", PatternKinds.Notes, new Dictionary<string, string>(), pattern));
            var screen = OpenInAMinor();
            var scaleField = Tool().Fields.Single(field => field.Label == "Scale");

            Assert.True(Insert(screen, "Third", (scaleField.Key, "Natural Minor")).Success);

            Assert.Equal([9, 0], Pitches(screen, 1).Take(2).Select(pitch => pitch % 12));
        });
    }

    // ----- Sentences with an empty name (SS-QB10-C05-C07) -----

    private static ToolValues LibraryValues(string action, string name, string newName = "") =>
        ToolValues.Defaults(PatternLibraryTool.Fields).With("action", action).With("name", name).With("newName", newName);

    [Theory]
    [InlineData("Rename the pattern", "", "Choose the pattern first.")]
    [InlineData("Move the pattern to the folder", "", "Choose the pattern first.")]
    [InlineData("Delete the pattern", "", "Choose the pattern first.")]
    [InlineData("Rename the pattern", "Walking bass", "Type the new name.")]
    public void AMissingName_IsAskedForInThePreviewAndAfterOk(string action, string name, string sentence)
    {
        WithLibrary(_ =>
        {
            var screen = Open();
            var values = LibraryValues(action, name);

            Assert.StartsWith(sentence, PatternLibraryTool.Preview(screen, values), StringComparison.Ordinal);
            Assert.Equal(sentence, PatternLibraryTool.Run(screen, values).Message);
        });
    }

    [Theory]
    [InlineData(false, "Select the notes of the pattern first.")]
    [InlineData(true, "Select the music of one track and one voice.")]
    public void ASaveThatCannotWork_SaysWhyAlreadyInThePreview(bool hasTwoVoices, string sentence)
    {
        WithLibrary(_ =>
        {
            const string TwoVoices = "\\title \"T\" . \\track \"A\" :4 0.6 2.6 3.6 5.6 | 0.6 2.6 3.6 5.6 | \\voice :4 0.5 0.5 0.5 0.5 | r.1 |";
            var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoVoices), "", SongPlace.New, [], []));
            if (hasTwoVoices)
            {
                // Whole bars take one voice only, so a beat of each voice is picked.
                var voices = screen.Score.Tracks[0].Staves[0].Bars[0].Voices;
                screen.Selection.SelectBeat(voices[0].Beats[0]);
                screen.Selection.Toggle(voices[1].Beats[1]);
            }
            else
            {
                screen.Selection.Clear();
            }

            var values = LibraryValues("Save the selection as the pattern", "Mine");

            Assert.StartsWith(sentence, PatternLibraryTool.Preview(screen, values), StringComparison.Ordinal);
            Assert.Equal(sentence, PatternLibraryTool.Run(screen, values).Message);
        });
    }

    // ----- Patterns that come with ScoreShaper (SS-QB5-C14-C03) -----

    [Fact]
    public void ABuiltInPattern_IsNotAskedAbout_ButYourOwnStillIs()
    {
        WithLibrary(_ =>
        {
            var screen = Open();
            Assert.True(PatternLibraryTool.Run(screen, LibraryValues("Save the selection as the pattern", "Mine")).Success);

            Assert.Null(PatternLibraryTool.Question(LibraryValues("Delete the pattern", "Rock beat")));
            Assert.Null(PatternLibraryTool.Question(LibraryValues("Save the selection as the pattern", "Rock beat")));
            Assert.NotNull(PatternLibraryTool.Question(LibraryValues("Delete the pattern", "Mine")));
            Assert.NotNull(PatternLibraryTool.Question(LibraryValues("Save the selection as the pattern", "Mine")));
        });
    }

    [Fact]
    public void TheSavedRows_HaveTheSentenceForAReadyStrumBeforeAnyQuestion()
    {
        WithLibrary(_ =>
        {
            string problem = StrumTool.Saved.ProblemOfChange("Folk strum");

            Assert.NotEqual("", problem);
            Assert.Equal(StrumTool.Saved.Delete("Folk strum"), problem);
            Assert.Equal("", StrumTool.Saved.ProblemOfChange("Mine"));
            Assert.Equal(3, AppSource.File("ToolDialog.Saved.cs").Split("if (IsRefused(saved, name))").Length - 1);
        });
    }

    // ----- Ready strums and arpeggios hold every setting (SS-QB5-C08-C03) -----

    [Theory]
    [InlineData("Strum", "direction speed ring rhythm order")]
    [InlineData("Arpeggio", "pattern subdivision custom velocity velocityValue swingAmount gate octaves")]
    public void EveryReadyPattern_HoldsEverySettingItsToolSaves(string kind, string keys)
    {
        var ready = BuiltInPatterns.All.Where(pattern => string.Equals(pattern.Kind, kind, StringComparison.OrdinalIgnoreCase)).ToList();

        Assert.NotEmpty(ready);
        Assert.All(ready, pattern => Assert.Equal(keys.Split(' ').Order(), pattern.Settings.Keys.Order()));
    }

    [Fact]
    public void LoadingAReadyStrumAfterAnother_GivesWhatAFreshWindowGets()
    {
        WithLibrary(_ =>
        {
            var fresh = ToolValues.Defaults(StrumTool.Fields);
            var bassNote = StrumTool.Saved.Load("Slow folk strum", fresh).Values;

            var after = StrumTool.Saved.Load("Folk strum", bassNote).Values;
            var alone = StrumTool.Saved.Load("Folk strum", fresh).Values;

            string[] keys = ["direction", "speed", "ring", "rhythm", "order"];
            Assert.Equal(keys.Select(alone.Text), keys.Select(after.Text));
        });
    }

    [Fact]
    public void NoReadyStrumHasAStringOrder_AndSlowFolkStrumBrushesDownSlowly()
    {
        WithLibrary(_ =>
        {
            Assert.All(BuiltInPatterns.All.Where(pattern => pattern.Kind == PatternKinds.Strum), pattern => Assert.Equal("", pattern.Settings["order"]));
            var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"S\" . :1 (0.6 2.5 2.4) |"), "", SongPlace.New, [], []));
            screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
            var strum = EditorTools.Registry.ForAction(EditorAction.Strum)!;

            var result = strum.Run(screen, StrumTool.Saved.Load("Slow folk strum", ToolValues.Defaults(strum.Fields)).Values);

            Assert.True(result.Success, result.Message);
            var first = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
            Assert.Equal((AlphaTab.Model.BrushType.BrushDown, StrumSettings.SlowTicks), (first.BrushType, (int)first.BrushDuration));
        });
    }

    [Theory]
    [InlineData("Save the selection as the pattern")]
    [InlineData("Rename the pattern")]
    [InlineData("Move the pattern to the folder")]
    [InlineData("Delete the pattern")]
    public void ASearchLeftInTheHiddenBox_DoesNotNarrowTheListOfAnotherAction(string action)
    {
        WithLibrary(_ =>
        {
            var screen = Open();
            var values = LibraryValues(action, "Mine", "Other").With("search", "zzz");

            Assert.Contains("Patterns: ", Tool().Preview!(screen, values));
            Assert.EndsWith("No pattern matches the search.", Tool().Preview!(screen, values.With("action", "Insert the pattern")));
        });
    }

    [Fact]
    public void AnOwnPatternOfAnOlderVersion_StillLeavesTheSettingsItDoesNotHold()
    {
        WithLibrary(store =>
        {
            var settings = new Dictionary<string, string> { ["rhythm"] = "D-U-" };
            Assert.Equal("", store.Save(new LibraryPattern("Old", "Strums", PatternKinds.Strum, settings)));

            var loaded = StrumTool.Saved.Load("Old", ToolValues.Defaults(StrumTool.Fields).With("speed", "Slow")).Values;

            Assert.Equal(("D-U-", "Slow"), (loaded.Text("rhythm"), loaded.Text("speed")));
        });
    }

    // ----- Words of an older version (SS-QB-C08-C05) -----

    [Fact]
    public void APatternOfVersion250_LoadsItsNoteLength_AndSaysSo()
    {
        WithLibrary(store =>
        {
            var settings = new Dictionary<string, string> { ["pattern"] = "Up", ["subdivision"] = "Sixteenth" };
            Assert.Equal("", store.Save(new LibraryPattern("Old", "Arpeggios", PatternKinds.Arpeggio, settings)));

            var loaded = ArpeggioTool.Saved.Load("Old", ToolValues.Defaults(ArpeggioTool.Fields).With("subdivision", "1/8")).Values;

            Assert.Equal("1/16", loaded.Text("subdivision"));
            Assert.Equal("Loaded the pattern Old.", ArpeggioTool.Saved.LoadedSentence("Old"));
        });
    }

    [Fact]
    public void APatternWithAWordNobodyKnows_LeavesTheSetting_AndNamesIt()
    {
        WithLibrary(store =>
        {
            var settings = new Dictionary<string, string> { ["pattern"] = "Up", ["subdivision"] = "Semiquaver" };
            Assert.Equal("", store.Save(new LibraryPattern("Odd", "Arpeggios", PatternKinds.Arpeggio, settings)));

            var loaded = ArpeggioTool.Saved.Load("Odd", ToolValues.Defaults(ArpeggioTool.Fields).With("subdivision", "1/8")).Values;

            Assert.Equal("1/8", loaded.Text("subdivision"));
            Assert.Equal("Loaded the pattern Odd. Its note length is not known any more and was left as it is.", ArpeggioTool.Saved.LoadedSentence("Odd"));
            Assert.Contains("saved.LoadedSentence(name)", AppSource.File("ToolDialog.Saved.cs"), StringComparison.Ordinal);
        });
    }

    [Fact]
    public void APatternSavedNow_HoldsTheFixedKeys_AndLoadsThemAsTheWords()
    {
        WithLibrary(store =>
        {
            var values = ToolValues.Defaults(ArpeggioTool.Fields).With("subdivision", "1/32");
            Assert.Equal("", ArpeggioTool.Saved.Save("New", values));

            var saved = store.Find(PatternKinds.Arpeggio, "New")!;
            var loaded = ArpeggioTool.Saved.Load("New", ToolValues.Defaults(ArpeggioTool.Fields)).Values;

            Assert.Equal("thirty-second", saved.Settings["subdivision"]);
            Assert.Equal("1/32", loaded.Text("subdivision"));
        });
    }
}
