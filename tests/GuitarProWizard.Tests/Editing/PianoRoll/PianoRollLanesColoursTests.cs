using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Settings;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// SS-PR-S2-10: the dynamics lane (FR-K06), copy and paste of lane values (FR-K19), the note colour modes (FR-K24, FR-Q02), ghost notes (FR-L02) and the faint
/// notes of before a tool's change (FR-L07).
/// </summary>
public class PianoRollLanesColoursTests
{
    private const int Quarter = 960;
    private const double SheetDistance = 60;
    private const double ReadableContrast = 3;
    private const float QuietShare = 0.6f;
    private const int CornerInset = 4;
    private const string NoneSelected = "Select notes first.";
    private const string Header = "\\title \"T\" . ";
    private const string Guitar = Header + ":4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | r r r r |";
    private const string FourStrings = Header + ":4 0.6 0.5 0.4 0.3 | r r r r |";
    private const string Bent = Header + ":4 0.6{b (0 4)} 0.6 0.6 0.6 | r r r r |";
    private const string Dynamics = Header + ":4 0.6 {dy pp} 2.6 3.6 {dy ff} 0.6 | r r r r |";

    private static readonly RollColours[] Sheets =
    [
        RollColours.Light,
        RollColours.Dark,
        RollColours.Light with { Sheet = SKColors.White },
        RollColours.Dark with { Sheet = SKColors.Black },
    ];

    private static EditorScreen Open(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static Beat BeatAt(EditorScreen screen, int bar, int beat) => screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static void Select(EditorScreen screen, int bar, params int[] beats) =>
        screen.Selection.SelectNotes(beats.Select(beat => BeatAt(screen, bar, beat).Notes[0]));

    private static EditResult Run(EditorScreen screen, string toolId, params (string Key, string Text)[] settings)
    {
        var tool = EditorTools.Registry.ForId(toolId)!;
        var values = settings.Aggregate(ToolValues.Defaults(tool.Fields), (current, setting) => current.With(setting.Key, setting.Text));
        return tool.Run(screen, values);
    }

    private static int[] Velocities(EditorScreen screen) => [.. ScoreFacts.AllNotes(screen.Score).Select(NoteFilter.VelocityOf)];

    private static double Distance(SKColor first, SKColor second) =>
        Math.Sqrt(Math.Pow(first.Red - second.Red, 2) + Math.Pow(first.Green - second.Green, 2) + Math.Pow(first.Blue - second.Blue, 2));

    private static double Luminance(SKColor colour)
    {
        static double Channel(byte value)
        {
            double share = value / 255.0;
            return share <= 0.03928 ? share / 12.92 : Math.Pow((share + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(colour.Red)) + (0.7152 * Channel(colour.Green)) + (0.0722 * Channel(colour.Blue));
    }

    private static double Contrast(SKColor first, SKColor second)
    {
        double lighter = Math.Max(Luminance(first), Luminance(second));
        double darker = Math.Min(Luminance(first), Luminance(second));
        return (lighter + 0.05) / (darker + 0.05);
    }

    private static SKColor Mix(SKColor from, SKColor to, float amount) => new(
        (byte)Math.Round(from.Red + ((to.Red - from.Red) * amount)),
        (byte)Math.Round(from.Green + ((to.Green - from.Green) * amount)),
        (byte)Math.Round(from.Blue + ((to.Blue - from.Blue) * amount)));

    private static RollNote NoteOf(RollModel model, int number) => RollKeyEdits.EditedNotes(model)[number];

    /// <summary>The roll's notes as the painter gets them, in a viewport that shows all of them, with a lane under them.</summary>
    private sealed class PaintRig
    {
        public PaintRig(Score score, params RollModel[] alsoShown)
        {
            Model = RollModel.Build(score, 0, 0);
            View = new RollViewport { Width = 848, Height = 424, LaneHeight = RollLane.DefaultHeight };
            View.FitTo([.. new[] { Model }.Concat(alsoShown).SelectMany(model => Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar))], Model.Time);
        }

        public RollModel Model { get; }

        public RollViewport View { get; }

        public RollPaintInput Input(RollColours? colours = null) =>
            new(Model, View, colours ?? RollColours.Light, new HashSet<SelectedItem>(), 0, RollRulerMarks.None);

        /// <summary>A pixel inside the bar near its top left corner, above the label and clear of any curve drawn through the middle.</summary>
        public SKColor CornerOf(SKBitmap bitmap, RollNote note) =>
            bitmap.GetPixel((int)(View.XOf(note.Start) + CornerInset), (int)(View.YOf(note.Pitch) + CornerInset));
    }

    /// <summary>A roll host that remembers what the view tools asked it; the other commands do nothing.</summary>
    private sealed class AskedRoll : IRollViewHost
    {
        public List<string> Asked { get; } = [];

        public EditResult LoopTimeSelection() => EditResult.Done([]);

        public EditResult ClearLoop() => EditResult.Done([]);

        public EditResult StopAllSound() => EditResult.Done([]);

        public EditResult ToggleHideEmptyDrumRows() => EditResult.Done([]);

        public EditResult ShowKeyGuesses() => EditResult.Done([]);

        public EditResult ShowOutOfScaleList() => EditResult.Done([]);

        public EditResult ToggleFoldToScale() => EditResult.Done([]);

        public EditResult SetNoteColourMode(string name)
        {
            Asked.Add("colour " + name);
            return EditResult.Done([]);
        }

        public EditResult SetLaneKind(string name)
        {
            Asked.Add("lane " + name);
            return EditResult.Done([]);
        }
    }

    // ----- The colour modes (FR-K24, FR-Q02) -----

    [Fact]
    public void ColourModes_StartOnVelocity_AndTheirWordsFindThemBack()
    {
        Assert.Equal(RollNoteColourMode.Velocity, RollNoteColours.Default);
        Assert.Equal("Velocity", ToolValues.Defaults(EditorTools.Registry.ForId("note-colour-by")!.Fields).Text(RollViewTools.ColourByKey));
        Assert.Equal(RollNoteColourMode.Velocity, new EditorSettings().RollNoteColourMode);
        foreach (var (mode, name) in RollNoteColours.Choices)
        {
            Assert.Equal(mode, RollNoteColours.Named(name));
            Assert.Equal(name, RollNoteColours.NameOf(mode));
        }

        Assert.Equal(RollNoteColourMode.Velocity, RollNoteColours.Named("not a mode"));
        Assert.Equal(RollNoteColourMode.Velocity, RollNoteColours.Named(null));
    }

    [Fact]
    public void PitchColours_AreTheSameInEveryOctave_AndTwelveNotesHaveTwelveColours()
    {
        foreach (var theme in Sheets)
        {
            var colours = Enumerable.Range(0, 12).Select(pitch => RollNoteColours.PitchColour(pitch, theme)).ToList();

            Assert.Equal(12, colours.Distinct().Count());
            Assert.All(Enumerable.Range(0, 12), pitch => Assert.Equal(colours[pitch], RollNoteColours.PitchColour(pitch + 12, theme)));
            Assert.Equal(RollNoteColours.PitchColour(0, theme), RollNoteColours.PitchColour(-12, theme));
        }
    }

    [Fact]
    public void AllModeColours_StayApartFromTheSheet_AndKeepTheLabelReadable_OnLightDarkAndHighContrastSheets()
    {
        var notes = RollKeyEdits.EditedNotes(RollModel.Build(TestSongs.FromAlphaTex(Bent), 0, 0));
        var stringNotes = RollKeyEdits.EditedNotes(RollModel.Build(TestSongs.FromAlphaTex(FourStrings), 0, 0));
        foreach (var theme in Sheets)
        {
            var fullStrength = new List<SKColor>();
            fullStrength.AddRange(Enumerable.Range(0, 12).Select(pitch => RollNoteColours.PitchColour(pitch, theme)));
            fullStrength.AddRange(stringNotes.Select(note => RollNoteColours.Of(RollNoteColourMode.String, note, theme)!.Value));
            fullStrength.AddRange(notes.Select(note => RollNoteColours.Of(RollNoteColourMode.Controller, note, theme)!.Value));

            foreach (var colour in fullStrength)
            {
                // The quietest note is drawn at 60 % of its colour (BR-GF8): it must still be clearly apart from the sheet.
                var quiet = Mix(theme.Sheet, colour, QuietShare);
                Assert.True(Distance(quiet, theme.Sheet) > SheetDistance, $"{colour} on sheet {theme.Sheet} is too faint at {quiet}.");
                Assert.True(Contrast(colour, theme.NoteText) >= ReadableContrast, $"The label {theme.NoteText} is hard to read on {colour}.");
                Assert.NotEqual(theme.Selected, colour);
                Assert.NotEqual(theme.OutOfRange, colour);
            }
        }
    }

    [Fact]
    public void StringColours_GiveEveryStringItsOwn_AndAStringlessNoteKeepsTheUsualColour()
    {
        var model = RollModel.Build(TestSongs.FromAlphaTex(FourStrings), 0, 0);
        var colours = RollKeyEdits.EditedNotes(model).Select(note => RollNoteColours.Of(RollNoteColourMode.String, note, RollColours.Light)).ToList();

        Assert.Equal(4, colours.Distinct().Count());
        Assert.All(colours, colour => Assert.NotNull(colour));
        var withoutString = NoteOf(model, 0) with { StringNumber = null };
        Assert.Null(RollNoteColours.Of(RollNoteColourMode.String, withoutString, RollColours.Light));
        Assert.Null(RollNoteColours.Of(RollNoteColourMode.Velocity, NoteOf(model, 0), RollColours.Light));
    }

    [Fact]
    public void ControllerColour_GrowsWithTheBend_AndAStraightNoteHasNone()
    {
        var model = RollModel.Build(TestSongs.FromAlphaTex(Bent), 0, 0);
        var bent = NoteOf(model, 0);
        var straight = NoteOf(model, 1);

        Assert.True(RollNoteColours.ControllerShare(bent) > 0);
        Assert.Equal(0, RollNoteColours.ControllerShare(straight));
        Assert.Equal(RollColours.Light.Note, RollNoteColours.Of(RollNoteColourMode.Controller, straight, RollColours.Light));
        Assert.NotEqual(RollColours.Light.Note, RollNoteColours.Of(RollNoteColourMode.Controller, bent, RollColours.Light));
    }

    [Fact]
    public void Paint_ByPitchStringAndController_ColoursTheNotes_AndVelocityStaysTheUsualPicture()
    {
        var rig = new PaintRig(TestSongs.FromAlphaTex(FourStrings));
        var input = rig.Input();
        using var usual = RollPainter.Render(input);
        using var velocityMode = RollPainter.Render(input with { ColourMode = RollNoteColourMode.Velocity });
        using var byString = RollPainter.Render(input with { ColourMode = RollNoteColourMode.String });
        using var byPitch = RollPainter.Render(input with { ColourMode = RollNoteColourMode.Pitch });
        var notes = RollKeyEdits.EditedNotes(rig.Model);

        Assert.Equal(rig.CornerOf(usual, notes[0]), rig.CornerOf(velocityMode, notes[0]));
        Assert.Equal(rig.CornerOf(usual, notes[0]), rig.CornerOf(usual, notes[1]));
        Assert.NotEqual(rig.CornerOf(byString, notes[0]), rig.CornerOf(byString, notes[1]));
        Assert.NotEqual(rig.CornerOf(byPitch, notes[0]), rig.CornerOf(byPitch, notes[1]));
        Assert.NotEqual(rig.CornerOf(usual, notes[0]), rig.CornerOf(byString, notes[0]));

        var bentRig = new PaintRig(TestSongs.FromAlphaTex(Bent));
        using var bentUsual = RollPainter.Render(bentRig.Input());
        using var byController = RollPainter.Render(bentRig.Input() with { ColourMode = RollNoteColourMode.Controller });
        var bentNotes = RollKeyEdits.EditedNotes(bentRig.Model);
        var marker = RollColours.Light.Marker;
        Assert.True(Distance(bentRig.CornerOf(byController, bentNotes[0]), marker) < Distance(bentRig.CornerOf(bentUsual, bentNotes[0]), marker) - 20);
        Assert.Equal(bentRig.CornerOf(bentUsual, bentNotes[1]), bentRig.CornerOf(byController, bentNotes[1]));
    }

    [Fact]
    public void ColourByTool_AsksTheRoll_AndWithoutARollSaysSo_WithNoUndoStep()
    {
        var screen = Open(Guitar);
        var roll = new AskedRoll();

        var withoutRoll = Run(screen, "note-colour-by", (RollViewTools.ColourByKey, "Pitch"));
        screen.RollView = roll;
        var withRoll = Run(screen, "note-colour-by", (RollViewTools.ColourByKey, "String"));

        Assert.False(withoutRoll.Success);
        Assert.True(withRoll.Success);
        Assert.Equal(["colour String"], roll.Asked);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(RollViewTools.ViewGroup, EditorTools.Registry.ForId("note-colour-by")!.Group);
    }

    // ----- The dynamics lane (FR-K06) -----

    [Fact]
    public void DynamicsBeats_ListTheWrittenDynamicsOfEveryBeatWithNotes_AndMarkTheChanges()
    {
        var score = TestSongs.FromAlphaTex(Dynamics);
        var model = RollModel.Build(score, 0, 0);

        var beats = RollDynamicsLane.Beats(score, model);

        Assert.Equal(
            [(0L, "pp", true, 31), (960L, "pp", false, 31), (1920L, "ff", true, 111), (2880L, "ff", false, 111)],
            beats.Select(beat => (beat.Tick, beat.Text, beat.IsChange, beat.Velocity)));
    }

    [Fact]
    public void LaneKinds_StartOnVelocity_AndTheirWordsFindThemBack()
    {
        Assert.Equal(RollLaneKind.Velocity, RollDynamicsLane.Default);
        Assert.Equal(RollLaneKind.Velocity, new EditorSettings().RollLaneKind);
        foreach (var (kind, name) in RollDynamicsLane.Choices)
        {
            Assert.Equal(kind, RollDynamicsLane.Named(name));
        }

        Assert.Equal(RollLaneKind.Velocity, RollDynamicsLane.Named("something else"));
    }

    [Fact]
    public void Paint_DynamicsLane_DrawsABarPerBeatInTheMarkerColour_WhereTheVelocityLaneDrawsItsStems()
    {
        var score = TestSongs.FromAlphaTex(Dynamics);
        var rig = new PaintRig(score);
        var beats = RollDynamicsLane.Beats(score, rig.Model);
        var input = rig.Input() with { LaneKind = RollLaneKind.Dynamics, DynamicsBeats = beats };
        var marker = RollColours.Light.Marker;

        using var dynamics = RollPainter.Render(input);
        using var velocity = RollPainter.Render(input with { LaneKind = RollLaneKind.Velocity });

        foreach (var beat in beats)
        {
            int x = (int)rig.View.XOf(beat.Tick);
            int y = (int)((RollLane.YOf(rig.View, beat.Velocity) + RollLane.ContentBottom(rig.View)) / 2);
            Assert.Equal(marker, dynamics.GetPixel(x, y));
            Assert.NotEqual(marker, velocity.GetPixel(x, y));
        }

        var betweenBeats = dynamics.GetPixel((int)((rig.View.XOf(beats[0].Tick) + rig.View.XOf(beats[1].Tick)) / 2), (int)RollLane.ContentBottom(rig.View) - 4);
        Assert.Equal(RollColours.Light.Sheet, betweenBeats);
    }

    [Fact]
    public void LaneKindTool_AsksTheRoll_AndKeepsTheSongAsItWas()
    {
        var screen = Open(Dynamics);
        var roll = new AskedRoll();
        screen.RollView = roll;
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, "lane-shows", (RollViewTools.LaneShowsKey, "Dynamics"));

        Assert.True(result.Success);
        Assert.Equal(["lane Dynamics"], roll.Asked);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void LaneAndColourSettings_AreKeptWithTheOtherRollSettings()
    {
        using var folder = new TempFolder("lanes-colours");
        var settings = new WizardSettings();
        settings.Editor.RollLaneKind = RollLaneKind.Dynamics;
        settings.Editor.RollNoteColourMode = RollNoteColourMode.String;
        new SettingsStore(folder.Path).SaveLast(settings);

        var loaded = new SettingsStore(folder.Path).LoadLast();

        Assert.Equal(RollLaneKind.Dynamics, loaded.Editor.RollLaneKind);
        Assert.Equal(RollNoteColourMode.String, loaded.Editor.RollNoteColourMode);
    }

    // ----- Copy lane values (FR-K19) -----

    private static EditResult SetVelocities(EditorScreen screen, int bar, params int[] velocities) =>
        screen.Apply(new SetVelocitiesCommand([.. velocities.Select((velocity, beat) => (new SelectedItem(BeatPosition.Of(BeatAt(screen, bar, beat)), null), velocity))]));

    [Fact]
    public void CopyThenPaste_GivesTheCopiedVelocitiesInTimeOrder_AsOneUndoStep_WithExactUndo()
    {
        var screen = Open(Guitar);
        Assert.True(SetVelocities(screen, 0, 30, 60, 90, 120).Success);
        Select(screen, 0, 0, 1, 2, 3);
        Assert.True(Run(screen, "copy-lane-values").Success);
        Select(screen, 1, 0, 1, 2, 3);
        var before = EditTestHelper.SavedContent(screen.Score);
        int stepsBefore = screen.History.UndoSteps;

        var pasted = Run(screen, "paste-lane-values");

        Assert.True(pasted.Success, pasted.Message);
        Assert.Equal([30, 60, 90, 120, 30, 60, 90, 120], Velocities(screen)[..8]);
        Assert.Equal(stepsBefore + 1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.False(NotePerformances.Has(BeatAt(screen, 1, 0).Notes[0]));
    }

    [Fact]
    public void Paste_OnMoreNotesThanValues_StartsTheValuesAgain()
    {
        var screen = Open(Guitar);
        Assert.True(SetVelocities(screen, 0, 40, 100).Success);
        Select(screen, 0, 0, 1);
        Assert.True(Run(screen, "copy-lane-values").Success);
        Select(screen, 1, 0, 1, 2, 3);

        Assert.True(Run(screen, "paste-lane-values").Success);

        Assert.Equal([40, 100, 40, 100], Velocities(screen)[4..8]);
    }

    [Fact]
    public void CopyAndPaste_RefuseInPlainWords_WhenNothingIsSelectedOrCopied()
    {
        var screen = Open(Guitar);
        var before = EditTestHelper.SavedContent(screen.Score);

        var copyNothing = Run(screen, "copy-lane-values");
        Select(screen, 0, 0, 1);
        var pasteNothing = Run(screen, "paste-lane-values");

        Assert.False(copyNothing.Success);
        Assert.Equal(NoneSelected, copyNothing.Message);
        Assert.False(pasteNothing.Success);
        Assert.Equal("Copy the velocities of some notes first.", pasteNothing.Message);
        Assert.Equal(0, screen.History.UndoSteps);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void Paste_IsRoundedInAGuitarProSaveWithOneWarning_AndMidiKeepsTheExactValues()
    {
        using var rig = new RollSaveRig(Guitar.Replace(Header, ""));
        rig.Apply(new SetVelocitiesCommand([(NoteOf(rig.Model(), 0).Item, 100)]));
        rig.Screen.Selection.SelectNotes([BeatAt(rig.Screen, 0, 0).Notes[0]]);
        Assert.True(Run(rig.Screen, "copy-lane-values").Success);
        rig.Screen.Selection.SelectNotes([BeatAt(rig.Screen, 1, 2).Notes[0]]);

        Assert.True(Run(rig.Screen, "paste-lane-values").Success);

        Assert.NotEqual("", NotePerformances.RoundingWarning(rig.Score));
        Assert.Equal("", rig.Save("song.mid", out string midiWarning));
        Assert.Equal("", midiWarning);
        Assert.Equal("", rig.Save("song.gp", out string warning));
        Assert.Equal(1, RollSaveRig.Count(warning, RollSaveRig.RoundingWarningStart));
        Assert.Equal(100, NoteFilter.VelocityOf(BeatAt(rig.Screen, 1, 2).Notes[0]));
    }

    [Fact]
    public void LaneValueTools_AreTwoToolsWithNoWindow_OnTheRollMenuAndFindATool_WithNoKey()
    {
        var copy = EditorTools.Registry.ForId(RollLaneTools.CopyId)!;
        var paste = EditorTools.Registry.ForId(RollLaneTools.PasteId)!;

        Assert.Equal("Copy lane values", copy.Label);
        Assert.Equal("Paste lane values", paste.Label);
        Assert.Null(EditorTools.Registry.ForId("copy-paste-lane-values"));
        Assert.All(new[] { copy, paste }, tool =>
        {
            Assert.Equal("Edit", tool.Group);
            Assert.Empty(tool.Fields);
            Assert.Equal(EditorKeyScope.Roll, tool.Key.Scope);
            Assert.StartsWith(EditorKeys.NoKey, tool.Key.Keys, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void PasteLaneValues_IsGreyedOutUntilSomethingWasCopied_InTheToolsMenuAndTheRollMenu()
    {
        var screen = Open(Guitar);
        var paste = EditorTools.Registry.ForId(RollLaneTools.PasteId)!;
        var empty = new EditorMenuState(true, true, true, true, true, true, true, true, true, HasSelection: true);
        using var folder = new TempFolder("lane-paste-line");
        var toolbar = new EditorToolbar(screen);
        var menu = new EditorMenu(screen, toolbar, new EditorKeyActions(screen, toolbar), null, new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values));
        MenuEntry PasteLine() => menu.Items(MenuTarget.Note).Single(item => item.Label == EditorMenuBar.ToolsMenuTitle).Children!.SelectMany(group => group.Children!.SelectMany(child => child.Children ?? [child])).Single(entry => entry.Action == EditorAction.PasteLaneValues);

        Assert.False(EditorTools.IsEnabled(paste, empty));
        Assert.True(EditorTools.IsEnabled(paste, empty with { HasLaneValues = true }));
        Assert.True(EditorTools.IsEnabled(EditorTools.Registry.ForId(RollLaneTools.CopyId)!, empty));
        Assert.False(PasteLine().IsEnabled);
        Select(screen, 0, 0);
        Assert.True(Run(screen, RollLaneTools.CopyId).Success);
        Assert.True(PasteLine().IsEnabled);
    }

    // ----- Ghost notes (FR-L02) -----

    [Fact]
    public void GhostNote_MarksTheSelectedNotes_AsOneUndoStep_AndUndoIsExact()
    {
        var screen = Open(Guitar);
        Select(screen, 0, 0, 2);
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = Run(screen, "ghost-note");

        Assert.True(result.Success, result.Message);
        Assert.Equal([true, false, true, false], Enumerable.Range(0, 4).Select(beat => BeatAt(screen, 0, beat).Notes[0].IsGhost));
        Assert.Equal(1, screen.History.UndoSteps);
        Assert.True(screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
        Assert.True(screen.Redo().Success);
        Assert.True(BeatAt(screen, 0, 2).Notes[0].IsGhost);
    }

    [Fact]
    public void GhostNote_OnNotesThatAreAllGhostNotes_TakesTheMarkAway_AndOnAMixMarksThemAll()
    {
        var screen = Open(Guitar);
        Select(screen, 0, 0);
        Assert.True(Run(screen, "ghost-note").Success);

        Select(screen, 0, 0, 1);
        Assert.True(Run(screen, "ghost-note").Success);
        Assert.True(BeatAt(screen, 0, 0).Notes[0].IsGhost && BeatAt(screen, 0, 1).Notes[0].IsGhost);

        Assert.True(Run(screen, "ghost-note").Success);
        Assert.False(BeatAt(screen, 0, 0).Notes[0].IsGhost || BeatAt(screen, 0, 1).Notes[0].IsGhost);
    }

    [Fact]
    public void GhostNote_WithNothingSelected_Refuses()
    {
        var screen = Open(Guitar);

        var result = Run(screen, "ghost-note");

        Assert.False(result.Success);
        Assert.Equal(NoneSelected, result.Message);
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void GhostNote_IsKeptByAGuitarProSave_WithoutARoundingWarning_AndTheRollDrawsItFainter()
    {
        using var rig = new RollSaveRig(Guitar.Replace(Header, ""));
        rig.Screen.Selection.SelectNotes([BeatAt(rig.Screen, 0, 1).Notes[0]]);
        Assert.True(Run(rig.Screen, "ghost-note").Success);

        Assert.Equal("", rig.Save("ghost.gp", out string warning));
        Assert.Equal("", warning);

        var reopened = rig.Open("ghost.gp").Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal([false, true, false, false], reopened.Take(4).Select(beat => beat.Notes[0].IsGhost));
        var paint = new PaintRig(rig.Score);
        using var bitmap = RollPainter.Render(paint.Input());
        var ghost = RollKeyEdits.EditedNotes(paint.Model)[1];
        var plain = RollKeyEdits.EditedNotes(paint.Model)[2];
        Assert.True(ghost.IsGhost);
        Assert.True(Distance(paint.CornerOf(bitmap, ghost), RollColours.Light.Sheet) < Distance(paint.CornerOf(bitmap, plain), RollColours.Light.Sheet));
    }

    [Fact]
    public void GhostNote_IsOnTheRollMenuAndFindATool_WithAToggleKey()
    {
        var tool = EditorTools.Registry.ForId("ghost-note")!;

        Assert.Equal(TrackTools.Group, tool.Group);
        Assert.Equal(EditorKeyScope.Editor, tool.Key.Scope);
        Assert.Equal("Ctrl+Shift+F1", EditorKeys.ShortcutOf(tool.Action));
    }

    // ----- Faint notes of the original before a tool (FR-L07) -----

    [Fact]
    public void WhileAToolShowsItsChange_TheRollKeepsTheNotesOfBefore_AndCancelAndOkTakeThemAway()
    {
        var screen = Open(Guitar);
        screen.RollView = new AskedRoll();
        Select(screen, 0, 0);
        var tool = EditorTools.Registry.ForId("set-pitch")!;
        var values = ToolValues.Defaults(tool.Fields).With("pitch", "G3");
        int firstPitchBefore = NoteOf(RollModel.Build(screen.Score, 0, 0), 0).Pitch;

        var trial = new ToolTrial(screen, tool);
        Assert.True(trial.Try(values).Success);

        Assert.NotNull(screen.TrialOriginal);
        Assert.Equal(firstPitchBefore, NoteOf(screen.TrialOriginal!, 0).Pitch);
        Assert.NotEqual(firstPitchBefore, NoteOf(RollModel.Build(screen.Score, 0, 0), 0).Pitch);

        trial.Cancel();
        Assert.Null(screen.TrialOriginal);

        Assert.True(trial.Try(values).Success);
        Assert.NotNull(screen.TrialOriginal);
        Assert.True(trial.Keep(values));
        Assert.Null(screen.TrialOriginal);
    }

    [Fact]
    public void WithoutARoll_ATrialReadsNoOriginal()
    {
        var screen = Open(Guitar);
        Select(screen, 0, 0);
        var tool = EditorTools.Registry.ForId("set-pitch")!;

        var trial = new ToolTrial(screen, tool);
        Assert.True(trial.Try(ToolValues.Defaults(tool.Fields).With("pitch", "G3")).Success);

        Assert.Null(screen.TrialOriginal);
        trial.Cancel();
    }

    [Fact]
    public void OriginalNotes_AreOnlyThoseTheChangeMovedOrRemoved()
    {
        var screen = Open(Guitar);
        var original = RollModel.Build(screen.Score, 0, 0);
        Select(screen, 0, 0);
        Assert.True(Run(screen, "set-pitch", ("pitch", "G3")).Success);
        var current = RollModel.Build(screen.Score, 0, 0);

        var changed = RollOriginalNotes.Changed(original, current, 0, original.Time.SongEnd, 0, RollViewport.MaxPitch);

        Assert.Single(changed);
        Assert.Equal(NoteOf(original, 0).Pitch, changed[0].Pitch);
        Assert.Empty(RollOriginalNotes.Changed(original, original, 0, original.Time.SongEnd, 0, RollViewport.MaxPitch));
        Assert.True(RollOriginalNotes.IsOnStaffOf(original, current));
    }

    [Fact]
    public void Paint_ShowsTheOriginalNoteFaintly_AndLeavesTheSameNotesAlone()
    {
        var screen = Open(Guitar);
        var original = RollModel.Build(screen.Score, 0, 0);
        Select(screen, 0, 0);
        Assert.True(Run(screen, "set-pitch", ("pitch", "G3")).Success);
        var rig = new PaintRig(screen.Score, original);
        var oldNote = NoteOf(original, 0);
        var sameNote = NoteOf(original, 1);

        using var without = RollPainter.Render(rig.Input());
        using var with = RollPainter.Render(rig.Input() with { Original = original });

        var note = RollColours.Light.Note;
        Assert.True(Distance(rig.CornerOf(with, oldNote), note) < Distance(rig.CornerOf(without, oldNote), note) - 20);
        Assert.Equal(rig.CornerOf(without, sameNote), rig.CornerOf(with, sameNote));
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(0.55f)]
    [InlineData(0.3f)]
    public void TheNoteName_Has4_5To1_OnEveryFill_AtEveryLoudness_OnLightAndDarkSheets(float opacity)
    {
        var stringNotes = RollKeyEdits.EditedNotes(RollModel.Build(TestSongs.FromAlphaTex(FourStrings), 0, 0));
        foreach (var theme in Sheets)
        {
            var colours = new List<SKColor> { theme.Note, theme.LeftHand, theme.OutOfRange };
            colours.AddRange(Enumerable.Range(1, 3).Select(voice => VoiceColours.Of(voice, VoiceColours.IsDarkSheet(theme.Sheet))!.Value));
            colours.AddRange(Enumerable.Range(0, 12).Select(pitch => RollNoteColours.PitchColour(pitch, theme)));
            colours.AddRange(stringNotes.Select(note => RollNoteColours.Of(RollNoteColourMode.String, note, theme)!.Value));
            colours.AddRange(Enumerable.Range(0, 8).Select(track => RollTrackColours.Of(track, theme)));
            foreach (int loudness in new[] { 1, 64, 95, 127 })
            {
                foreach (var colour in colours)
                {
                    var fill = Mix(theme.Sheet, colour, QuietShare + ((1 - QuietShare) * loudness / 127f));
                    var painted = Mix(theme.Sheet, fill, opacity);
                    var label = RollNotePainter.LabelColour(fill, theme.Sheet, opacity);
                    Assert.True(Contrast(label, painted) >= 4.5, $"{label} on {painted} has {Contrast(label, painted):0.00}.");
                }
            }
        }
    }
}
