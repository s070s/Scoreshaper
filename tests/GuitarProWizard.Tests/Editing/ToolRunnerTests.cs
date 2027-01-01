using AlphaTab.Model;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class ToolRunnerTests
{
    private const string OneGuitar = "\\title \"Tool\" . \\track \"Lead\" :4 2.6 3.6 3.6 3.6 | :4 0.6 2.5 2.4 3.5 |";

    private static readonly IReadOnlyList<ToolField> Fields = [ToolField.Number("bar", "Bar", 1, 1, 2)];

    // The sample tool puts an empty bar before the bar the setting names: one command, so one undo step.
    private static readonly EditorTool Sample = new("sample", "Sample", "Test", new EditorKey("F5", false, false, EditorAction.Rest, "Tools", "Sample"),
        (screen, values) => screen.Apply(new InsertBarsCommand(values.Int("bar") - 1, 1)))
    {
        Fields = Fields,
        Preview = (_, values) => $"A bar goes in before bar {values.Int("bar")}.",
    };

    private static EditorScreen OpenSelected()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(OneGuitar), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 1);
        return screen;
    }

    private static int BarCount(EditorScreen screen) => screen.Score.MasterBars.Count;

    [Fact]
    public void RowsThatMatterOnlyForSomeSettings_AreShownOnlyThen_InTheRealTools()
    {
        static ToolField Field(string toolId, string key) => EditorTools.Registry.ForId(toolId)!.Fields.Single(field => field.Key == key);
        static ToolValues Defaults(string toolId) => ToolValues.Defaults(EditorTools.Registry.ForId(toolId)!.Fields);

        var custom = Field("transpose-diatonically", "custom");
        Assert.False(custom.IsShown(Defaults("transpose-diatonically")));
        Assert.True(custom.IsShown(Defaults("transpose-diatonically").With("scale", GuitarProWizard.Core.Pitch.ScaleTable.CustomName)));
        Assert.Equal("Custom notes: pick at least one note.", custom.Problem("0"));
        Assert.False(Field("bend-vibrato", "attack").IsShown(Defaults("bend-vibrato")));
        Assert.True(Field("bend-vibrato", "attack").IsShown(Defaults("bend-vibrato").With("shape", "Envelope")));
        Assert.True(Field("strum", "direction").IsShown(Defaults("strum")));
        Assert.False(Field("strum", "direction").IsShown(Defaults("strum").With("rhythm", "D-DU")));

        static bool IsShown(string toolId, string key, params (string Key, string Text)[] settings) =>
            Field(toolId, key).IsShown(settings.Aggregate(Defaults(toolId), (values, setting) => values.With(setting.Key, setting.Text)));

        foreach (string key in new[] { "noteName", "octave", "lowestPitch", "highestPitch", "lowestVelocity", "highestVelocity", "interval", "technique", "keyswitch" })
        {
            Assert.True(IsShown("select-by-criteria", key));
            Assert.False(IsShown("select-by-criteria", key, ("target", "Rests")));
        }

        Assert.False(IsShown("select-by-criteria", "smallestInterval", ("target", "Rests"), ("interval", "Up")));
        Assert.False(IsShown("select-by-criteria", "largestInterval"));
        Assert.True(IsShown("select-by-criteria", "largestInterval", ("interval", "Up")));
        Assert.False(IsShown("select-by-criteria", "keyswitchNote", ("target", "Rests"), ("keyswitch", "This note")));
        Assert.True(IsShown("select-by-criteria", "shortest", ("target", "Rests")));
        Assert.True(IsShown("select-by-criteria", "scope", ("target", "Rests")));

        foreach (string key in new[] { "notesA", "pitchA", "drumA" })
        {
            Assert.True(IsShown("polyrhythm", key));
            Assert.False(IsShown("polyrhythm", key, ("lines", "Line B only")));
        }

        foreach (string key in new[] { "notesB", "pitchB", "drumB" })
        {
            Assert.False(IsShown("polyrhythm", key));
            Assert.True(IsShown("polyrhythm", key, ("lines", "Line B only")));
            Assert.True(IsShown("polyrhythm", key, ("lines", "Both lines: two voices of the track")));
        }

        Assert.False(IsShown("chord-progression", "octave"));
        Assert.True(IsShown("chord-progression", "octave", ("voicing", "Close")));
        Assert.True(IsShown("pattern-library", "targetScale"));
        Assert.False(IsShown("pattern-library", "targetScale", ("key", "Leave as saved")));
        foreach (string key in new[] { "letter", "name", "segno", "coda", "fine", "double-coda" })
        {
            Assert.True(IsShown("section", key));
            Assert.False(IsShown("section", key, ("delete", "true")));
        }

        Assert.True(IsShown("section", "bar", ("delete", "true")));
    }

    [Fact]
    public void AStepPattern_ReadsItsStepsLongestFirst_AndAnOrderList_ItsNumbers_AndBothWriteTheSameTextBack()
    {
        var rhythm = ToolField.StepPattern("rhythm", "Rhythm", "", ["D", "U", "-", "D>", "U>"], 32);
        var order = ToolField.OrderList("order", "Order", "", 6);

        Assert.Equal(["D>", "-", "D", "U"], rhythm.SlotsOf("d>-DU"));
        Assert.Equal("D>-DU", rhythm.TextOfSlots(rhythm.SlotsOf("D> - D U")));
        Assert.Equal(["1", "2", "3", "4", "5", "6"], order.SlotChoices);
        Assert.Equal("6 5 4", order.TextOfSlots(order.SlotsOf("6, 5  4")));
        Assert.Empty(order.SlotsOf(""));
        var tuning = ToolField.NoteList("tuning", "Tuning", "", 12);
        Assert.Equal("D2 A2 D3", tuning.TextOfSlots(tuning.SlotsOf("D2, A2  D3")));
        Assert.Equal([("Palm mute", "C1"), ("Staccato", "D1")], ToolField.NamedNotesOf("Palm mute=C1; Staccato = D1, broken"));
    }

    [Fact]
    public void OpenedWindow_IsTrueAfterARunThatAsked_AndFalseAfterARunWithoutAWindow()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values);

        Assert.True(runner.Run(Sample, screen).Success);
        Assert.True(runner.OpenedWindow);
        Assert.True(runner.RunSaved(Sample, screen).Success);
        Assert.False(runner.OpenedWindow);
        runner.Run(Sample, screen);
        runner.Run(Sample with { Fields = [] }, screen);
        Assert.False(runner.OpenedWindow);
    }

    [Fact]
    public void AChangeShownInTheDialog_IsKeptOnOk_AsTheOneUndoStep_WithoutRunningTheToolAgain()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            var values = request.Values.With("bar", "2");
            request.Trial!.Try(values);
            return values;
        });

        Assert.True(runner.Run(Sample, screen).Success);

        Assert.Equal(3, BarCount(screen));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal("sample", runner.Last.Last!.ToolId);
    }

    [Fact]
    public void AQuestionAnsweredNo_OpensTheWindowAgainWithWhatWasSet_AndCancelThereChangesNothing()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        var startedWith = new List<int>();
        var asks = Sample with { QuestionAbout = (_, _) => ("Sure?", "Do it", false) };
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            startedWith.Add(request.Values.Int("bar"));
            return startedWith.Count == 1 ? request.Values.With("bar", "2") : null;
        })
        {
            Confirm = (_, _, _) => false,
        };

        var result = runner.Run(asks, screen);

        Assert.True(result.Success, result.Message);
        Assert.Equal([1, 2], startedWith);
        Assert.Equal(2, BarCount(screen));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void AChangeShownInTheDialog_IsTakenBackOnCancel()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            request.Trial!.Try(request.Values);
            return null;
        });

        runner.Run(Sample, screen);

        Assert.Equal(2, BarCount(screen));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void AFieldShownOnlyForSomeSettings_IsNotCheckedWhileHidden_AndIsWhenShown()
    {
        var mode = ToolField.Choice("mode", "Mode", "Plain", "Plain", "Custom");
        var custom = ToolField.Number("custom", "Custom amount", 5, 1, 9).ShownOnlyWhen("mode", "Custom");
        ToolField[] fields = [mode, custom];
        var plain = new ToolValues(new Dictionary<string, string> { ["mode"] = "Plain", ["custom"] = "99" });

        Assert.False(custom.IsShown(plain));
        Assert.Equal("", plain.Problem(fields));
        Assert.True(custom.IsShown(plain.With("mode", "Custom")));
        Assert.Equal("Custom amount: type a whole number from 1 to 9.", plain.With("mode", "Custom").Problem(fields));
    }

    [Fact]
    public void ASavedNameField_ListsTheNamesOfItsSourceEachTimeItIsAsked()
    {
        var names = new List<string> { "Riff" };
        var field = ToolField.SavedName("name", "Name", () => names);

        Assert.Equal(["Riff"], field.CurrentChoices());
        names.Add("Fill");
        Assert.Equal(["Riff", "Fill"], field.CurrentChoices());
        Assert.Equal("", field.Problem("anything typed"));
    }

    [Fact]
    public void Ok_RunsTheToolAsOneUndoStep_AndUndoRestoresTheSong()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("bar", "2"));

        var result = runner.Run(Sample, screen);

        Assert.True(result.Success);
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.Equal(3, BarCount(screen));
        screen.Undo();
        Assert.Equal(2, BarCount(screen));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void Cancel_ChangesNothing_AndRemembersNothing()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        var store = new ToolSettingsStore(folder.Path);
        var runner = new ToolRunner(store, _ => null);

        var result = runner.Run(Sample, screen);

        Assert.True(result.Success);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(2, BarCount(screen));
        Assert.Equal(1, store.Load(Sample).Int("bar"));
    }

    [Fact]
    public void Dialog_OpensWithTheRememberedSettings_AndShowsThePreview()
    {
        using var folder = new TempFolder("tools");
        var store = new ToolSettingsStore(folder.Path);
        store.Save("sample", new ToolValues(new Dictionary<string, string> { ["bar"] = "2" }));
        ToolRequest? seen = null;
        var runner = new ToolRunner(store, request =>
        {
            seen = request;
            return null;
        });

        runner.Run(Sample, OpenSelected());

        Assert.Equal(2, seen!.Values.Int("bar"));
        Assert.Equal("A bar goes in before bar 2.", seen.Preview(seen.Values));
    }

    [Fact]
    public void Ok_RemembersTheChosenSettingsForTheNextRun()
    {
        using var folder = new TempFolder("tools");
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("bar", "2"));

        runner.Run(Sample, OpenSelected());

        Assert.Equal(2, new ToolSettingsStore(folder.Path).Load(Sample).Int("bar"));
    }

    [Fact]
    public void NothingSelected_IsRefusedWithoutAskingOrChanging()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        screen.Selection.Clear();
        bool wasAsked = false;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            wasAsked = true;
            return request.Values;
        });

        var result = runner.Run(Sample, screen);

        Assert.False(result.Success);
        Assert.False(wasAsked);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void ToolWithoutSettings_RunsAtOnce_WithNoDialog()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        var tool = Sample with { Fields = [], Run = (target, _) => target.Apply(new InsertBarsCommand(0, 1)) };
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), _ => throw new InvalidOperationException("no dialog expected"));

        var result = runner.Run(tool, screen);

        Assert.True(result.Success);
        Assert.Equal(1, screen.History.UndoSteps);
    }

    [Fact]
    public void StartNextRunWith_OpensOnlyTheNextDialogWithThoseSettings_AndTheSavedOnesAfterwards()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        var opened = new List<int>();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            opened.Add(request.Values.Int("bar"));
            return null;
        });

        runner.StartNextRunWith([("bar", "2")]);
        runner.Run(Sample, screen);
        runner.Run(Sample, screen);

        Assert.Equal([2, 1], opened);
    }

    [Fact]
    public void FocusNextRunOn_NamesTheActiveSettingOfOnlyTheNextDialog()
    {
        using var folder = new TempFolder("tools");
        var screen = OpenSelected();
        var focus = new List<string?>();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            focus.Add(request.FocusKey);
            return null;
        });

        runner.FocusNextRunOn("bar");
        runner.Run(Sample, screen);
        runner.Run(Sample, screen);
        runner.FocusNextRunOn("bar");
        runner.FocusNextRunOn();
        runner.Run(Sample, screen);

        Assert.Equal(["bar", null, null], focus);
    }

    // Ten bars of four quarter notes at 120 beats per minute (2000 ms a bar).
    private static readonly string TenBars = "\\title \"Ten\" . \\tempo 120 :4 " + string.Join(" | ", Enumerable.Repeat("3.6 3.6 3.6 3.6", 10)) + " |";

    private const double InBarNine = 8 * 2000 + 10;

    /// <summary>A playing song of ten bars with the cursor in bar 3 and nothing selected.</summary>
    private static (EditorScreen Screen, EditorTransport Transport) PlayingWithTheCursorInBarThree()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TenBars), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var transport = new EditorTransport(screen);
        transport.Begin();
        screen.Cursor.GoToBar(2);
        return (screen, transport);
    }

    private static Beat FirstBeatOfBar(EditorScreen screen, int bar) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0];

    [Fact]
    public void TheTextWindow_WritesWhereItWasOpened_WhileTheSongPlays()
    {
        using var folder = new TempFolder("toolhold");
        var (screen, transport) = PlayingWithTheCursorInBarThree();
        using var playing = transport;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request =>
        {
            transport.Tick(InBarNine);
            return request.Values.With("text", "Here");
        })
        {
            HoldCursor = transport.HoldCursor,
        };

        var result = runner.Run(EditorTools.Registry.ForId("beat-text")!, screen);

        Assert.True(result.Success, result.Message);
        Assert.Equal("Here", FirstBeatOfBar(screen, 2).Text);
        Assert.Null(FirstBeatOfBar(screen, 8).Text);
    }

    [Fact]
    public void TheChordBoxWindow_WritesWhereItWasOpened_WhileTheSongPlays()
    {
        using var folder = new TempFolder("chordhold");
        var (screen, transport) = PlayingWithTheCursorInBarThree();
        using var playing = transport;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null)
        {
            HoldCursor = transport.HoldCursor,
            ShowChordBox = state =>
            {
                state.Name = "G5";
                transport.Tick(InBarNine);
                return true;
            },
        };

        var result = runner.Run(EditorTools.Registry.ForId(ChordBoxTool.Id)!, screen);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(FirstBeatOfBar(screen, 2).Chord);
        Assert.Null(FirstBeatOfBar(screen, 8).Chord);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheCursorFollowsAgain_AfterAWindowWasCancelledOrFailed(bool fails)
    {
        using var folder = new TempFolder("toolrelease");
        var (screen, transport) = PlayingWithTheCursorInBarThree();
        using var playing = transport;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), _ => fails ? throw new InvalidOperationException("window") : null)
        {
            HoldCursor = transport.HoldCursor,
        };

        Record.Exception(() => runner.Run(Sample, screen));
        transport.Tick(InBarNine);

        Assert.Equal(8, screen.Cursor.Bar);
    }

    [Fact]
    public void BeforeTrial_RunsBeforeTheDialog_AndNotForAToolThatShowsNoChange()
    {
        using var folder = new TempFolder("toolsbefore");
        var screen = OpenSelected();
        var order = new List<string>();
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), _ =>
        {
            order.Add("dialog");
            return null;
        })
        {
            BeforeTrial = () => order.Add("before"),
        };

        runner.Run(Sample, screen);
        runner.Run(Sample with { NoTrial = true }, screen);

        Assert.Equal(["before", "dialog", "dialog"], order);
    }
    // ----- The marks of the Technique menu work on the note under the cursor -----

    // Bar 1: a chord on three strings, a note, a rest, a note.
    private const string Marked = "\\title \"Tool\" . \\track \"Lead\" :4 (2.6 2.5 2.4) 3.6 r 3.6 |";

    private static EditorScreen OpenOnString(int beat, int note)
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(Marked), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        var target = BeatOf(screen, beat);
        screen.Cursor.MoveTo(target, StaffKind.Tab, target.Notes.Count > note ? (int)target.Notes[note].String : null, null);
        return screen;
    }

    private static Beat BeatOf(EditorScreen screen, int beat) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat];

    private static EditorTool ToolOf(string id) => EditorTools.Registry.ForId(id)!;

    private static ToolRunner RunnerIn(TempFolder folder, bool answersOk = true) =>
        new(new ToolSettingsStore(folder.Path), request => answersOk ? request.Values : null);

    [Fact]
    public void ATypedFret_ThenPalmMute_MarksThatNote_AndOneUndoTakesItOff()
    {
        using var folder = new TempFolder("cursormark");
        var screen = OpenOnString(1, 0);
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        Assert.True(keys.Do(EditorAction.Fret).Success);

        var result = RunnerIn(folder).Run(ToolOf("palm-mute"), screen);

        Assert.True(result.Success, result.Message);
        Assert.True(BeatOf(screen, 1).Notes[0].IsPalmMute);
        screen.History.Undo();
        Assert.False(BeatOf(screen, 1).Notes[0].IsPalmMute);
    }

    [Fact]
    public void OnAChord_OnlyTheNoteOfTheCursorsStringGetsTheMark()
    {
        using var folder = new TempFolder("cursorchord");
        var screen = OpenOnString(0, 1);

        var result = RunnerIn(folder).Run(ToolOf("palm-mute"), screen);

        Assert.True(result.Success, result.Message);
        Assert.Equal([false, true, false], BeatOf(screen, 0).Notes.Select(note => note.IsPalmMute));
    }

    [Fact]
    public void RepeatLastTool_WorksOnTheNoteUnderTheCursor()
    {
        using var folder = new TempFolder("cursorrepeat");
        var screen = OpenOnString(1, 0);
        var runner = RunnerIn(folder);
        Assert.True(runner.Run(ToolOf("palm-mute"), screen).Success);
        screen.Selection.Clear();
        screen.Cursor.MoveTo(BeatOf(screen, 3), StaffKind.Tab, (int)BeatOf(screen, 3).Notes[0].String, null);

        var result = runner.RepeatLast(screen, EditorTools.Registry);

        Assert.True(result.Success, result.Message);
        Assert.True(BeatOf(screen, 3).Notes[0].IsPalmMute);
    }

    [Fact]
    public void ABendThatIsCancelled_LeavesTheSongAndTheEmptySelection()
    {
        using var folder = new TempFolder("cursorbend");
        var screen = OpenOnString(1, 0);
        bool wasAsked = false;
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), _ =>
        {
            wasAsked = true;
            return null;
        });

        var result = runner.Run(ToolOf("guitar-bend"), screen);

        Assert.True(result.Success, result.Message);
        Assert.True(wasAsked);
        Assert.True(screen.Selection.IsEmpty);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void AMarkOfABeat_AlsoTakesARestUnderTheCursor()
    {
        using var folder = new TempFolder("cursorrest");
        var screen = OpenOnString(2, 0);

        var result = RunnerIn(folder).Run(ToolOf("fermata"), screen);

        Assert.True(result.Success, result.Message);
        Assert.NotNull(BeatOf(screen, 2).Fermata);
    }

    [Fact]
    public void BehindTheLastNote_TheSentenceStays()
    {
        using var folder = new TempFolder("cursorend");
        var screen = OpenOnString(3, 0);
        screen.Cursor.NextBeat();

        var result = RunnerIn(folder).Run(ToolOf("guitar-bend"), screen);

        Assert.False(result.Success);
        Assert.Equal("Select some music first.", result.Message);
    }

    [Fact]
    public void WithTheKeyboardInThePianoRoll_NothingChanges()
    {
        using var folder = new TempFolder("cursorroll");
        var screen = OpenOnString(1, 0);
        var runner = RunnerIn(folder);
        runner.IsKeyboardInRoll = () => true;

        var result = runner.Run(ToolOf("palm-mute"), screen);

        Assert.False(result.Success);
        Assert.False(BeatOf(screen, 1).Notes[0].IsPalmMute);
        Assert.True(screen.Selection.IsEmpty);
    }

    [Fact]
    public void TheViewModel_TellsTheRunnerAndTheMenu_WhetherTheKeyboardIsInTheRoll()
    {
        Assert.Contains("toolRunner.IsKeyboardInRoll = () => IsRollTheMusicPart;", AppSource.File("ViewModels", "EditorViewModel.cs"));
        Assert.Contains("!IsRollTheMusicPart && TechniqueMenu.HasItemUnderCursor(screen.Cursor)", AppSource.File("ViewModels", "EditorViewModel.Actions.cs"));
        Assert.Contains("RememberMusicPart(MusicPart.Roll)", AppSource.File("EditorView.xaml.cs"));
    }
}
