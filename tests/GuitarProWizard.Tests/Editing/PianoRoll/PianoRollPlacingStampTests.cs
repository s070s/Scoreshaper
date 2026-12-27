using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// Free placing, the Stamp's extras and the side tool bar (SS-PR-S2-03): Alt resize and move with exact values (FR-B03, C04), the Stamp wheel (B17), bass
/// note mode (B18), hearing before placing (B21), the chord preview switch (B33), the side tool bar and the arpeggio button (B27, J06) and the scrub (C14).
/// </summary>
public class PianoRollPlacingStampTests
{
    private const int Quarter = 960;
    private const int FretThreeOnA = 48;
    private const int CMajorRoot = 48;
    private const int ChordPixels = 5;
    private const string Header = "\\title \"T\" . ";
    private const string FourBars = "r r r r | r r r r | r r r r | r r r r |";
    private const string Empty = Header + ":4 " + FourBars;
    private const string OneNote = Header + ":4 r 3.5 r r | r r r r | r r r r | r r r r |";
    private const string ThreeNotes = Header + ":4 3.5 5.4 r 3.5 | r r r r | r r r r | r r r r |";
    private const string ChordFirst = Header + ":4 (3.5 5.4) r r r | r r r r | r r r r | r r r r |";
    private const string WithChord = "\\title \"A\" . :4 (0.6 2.5 2.4).2 3.6.4 5.6.4 |";

    private sealed class Rig
    {
        public Rig(string alphaTex, RollTool tool = RollTool.Pencil)
        {
            Screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
            Model = RollModel.Build(Screen.Score, 0, 0);
            View = new RollViewport { Width = 900, Height = 400 };
            View.SetSong(Model.Time);
            View.BeatWidth = 96;
            View.RowHeight = 14;
            View.TopPitch = 70;
            Gestures = new RollGestures(Model, View) { Tool = tool, GridStepTicks = 480, PencilTicks = Quarter };
        }

        public EditorScreen Screen { get; }

        public RollModel Model { get; private set; }

        public RollViewport View { get; }

        public RollGestures Gestures { get; }

        public double X(long tick) => View.XOf(tick) + 1;

        public double Y(int pitch) => View.YOf(pitch) + (View.RowHeight / 2);

        public RollAction? Drag(double fromX, double fromY, double toX, double toY, RollModifiers modifiers = RollModifiers.None)
        {
            Gestures.Press(fromX, fromY, RollButton.Left, modifiers, 1);
            Gestures.Move((fromX + toX) / 2, (fromY + toY) / 2, modifiers);
            Gestures.Move(toX, toY, modifiers);
            Gestures.Release(toX, toY);
            return Gestures.Finished;
        }

        public RollAction? Click(long tick, int pitch)
        {
            Gestures.Press(X(tick), Y(pitch), RollButton.Left, RollModifiers.None, 1);
            Gestures.Release(X(tick), Y(pitch));
            return Gestures.Finished;
        }

        public RollEdit Apply(RollAction? action)
        {
            var edit = Assert.IsType<RollEdit>(action);
            var result = Screen.Apply(edit.Command);
            Assert.True(result.Success, result.Message);
            Rebuild();
            return edit;
        }

        public void Undo()
        {
            Assert.True(Screen.Undo().Success);
            Rebuild();
        }

        public void Rebuild()
        {
            Model = RollModel.Build(Screen.Score, 0, 0);
            Gestures.Model = Model;
        }

        public string Notes() => string.Join(
            " ",
            Enumerable.Range(0, Model.Time.BarCount)
                .SelectMany(Model.NotesInBar)
                .Where(note => !note.IsFaint)
                .Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}"));

        /// <summary>The pitches of the notes sounding at the tick, as the roll model reads them.</summary>
        public List<int> PitchesAt(long tick) => [.. Model.NotesIn(tick, tick + 1, 0, 127).Where(note => !note.IsFaint).Select(note => note.Pitch).Order()];
    }

    // ----- FR-B03 and FR-C04: Alt places freely -----

    [Fact]
    public void AltResize_OfTheEnd_KeepsTheExactLength_AsAMidiValue_AndUndoesExactly()
    {
        var rig = new Rig(OneNote);
        double endEdge = rig.X(2 * Quarter) - 2;

        rig.Apply(rig.Drag(endEdge, rig.Y(FretThreeOnA), rig.View.XOf(2047), rig.Y(FretThreeOnA), RollModifiers.Alt));

        Assert.Equal("960+1087:48", rig.Notes());
        Assert.Contains("Guitar Pro cannot hold the exact MIDI values", NotePerformances.RoundingWarning(rig.Screen.Score));
        Assert.Equal(1, rig.Screen.History.UndoSteps);

        rig.Undo();

        Assert.Equal("960+960:48", rig.Notes());
        Assert.Equal("", NotePerformances.RoundingWarning(rig.Screen.Score));
    }

    [Fact]
    public void AltResize_OfTheStart_KeepsTheExactStart_AndTheEnd()
    {
        var rig = new Rig(OneNote);

        rig.Apply(rig.Drag(rig.X(Quarter), rig.Y(FretThreeOnA), rig.View.XOf(833), rig.Y(FretThreeOnA), RollModifiers.Alt));

        Assert.Equal("833+1087:48", rig.Notes());
        Assert.NotEqual("", NotePerformances.RoundingWarning(rig.Screen.Score));
    }

    [Fact]
    public void Resize_WithoutAlt_StaysOnTheGrid_AndWritesNoMidiValue()
    {
        var rig = new Rig(OneNote);
        double endEdge = rig.X(2 * Quarter) - 2;

        rig.Apply(rig.Drag(endEdge, rig.Y(FretThreeOnA), endEdge + 30, rig.Y(FretThreeOnA)));

        Assert.Equal("960+1440:48", rig.Notes());
        Assert.Equal("", NotePerformances.RoundingWarning(rig.Screen.Score));
    }

    [Fact]
    public void AltMove_GoesToTheExactMouseSpot_EvenForAShortDrag_AndUndoesExactly()
    {
        var rig = new Rig(OneNote);

        rig.Apply(rig.Drag(rig.X(Quarter) + 48, rig.Y(FretThreeOnA), rig.X(Quarter) + 48 + 4, rig.Y(FretThreeOnA), RollModifiers.Alt));

        Assert.Equal("1000+960:48", rig.Notes());
        Assert.Contains("timing offset", NotePerformances.RoundingWarning(rig.Screen.Score));
        Assert.Equal(1, rig.Screen.History.UndoSteps);

        rig.Undo();

        Assert.Equal("960+960:48", rig.Notes());
        Assert.Equal("", NotePerformances.RoundingWarning(rig.Screen.Score));
    }

    [Fact]
    public void Move_WithoutAlt_KeepsAShortDragOnTheStart()
    {
        var rig = new Rig(OneNote);

        var action = rig.Drag(rig.X(Quarter) + 48, rig.Y(FretThreeOnA), rig.X(Quarter) + 48 + 4, rig.Y(FretThreeOnA));

        Assert.IsNotType<RollEdit>(action);
        Assert.Equal("960+960:48", rig.Notes());
    }

    // ----- FR-B17: the Stamp wheel -----

    [Fact]
    public void StampWheel_ChangesTheChordType_AndWrapsAtTheEnds()
    {
        var major = RollChordStamp.DefaultType;

        Assert.Equal("Minor", RollStampChoices.Wheel(major, 0, 1, shift: false, ctrl: false).Type.Name);
        Assert.Equal(RollStampChoices.AllTypes[^1].Name, RollStampChoices.Wheel(major, 0, -1, shift: false, ctrl: false).Type.Name);
        Assert.Equal(major.Name, RollStampChoices.Wheel(RollStampChoices.AllTypes[^1], 0, 1, shift: false, ctrl: false).Type.Name);
    }

    [Fact]
    public void StampWheel_WithShift_ChangesTheInversion_InsideTheTonesOfTheChord()
    {
        var major = RollChordStamp.DefaultType;

        Assert.Equal(1, RollStampChoices.Wheel(major, 0, 1, shift: true, ctrl: false).Inversion);
        Assert.Equal(0, RollStampChoices.Wheel(major, 2, 1, shift: true, ctrl: false).Inversion);
        Assert.Equal(2, RollStampChoices.Wheel(major, 0, -1, shift: true, ctrl: false).Inversion);
        Assert.Equal("Major", RollStampChoices.Wheel(major, 0, 1, shift: true, ctrl: false).Type.Name);
    }

    [Fact]
    public void StampWheel_WithCtrl_ChangesTheFamily_AndKeepsTheInversionInsideTheNewChord()
    {
        var major = RollChordStamp.DefaultType;
        var dominantSeventh = RollStampChoices.TypeNamed("Dominant 7");

        Assert.Equal("Suspended 2", RollStampChoices.Wheel(major, 0, 1, shift: false, ctrl: true).Type.Name);
        Assert.Equal("Dominant 9", RollStampChoices.Wheel(major, 0, -1, shift: false, ctrl: true).Type.Name);

        // Two families back from the sevenths is the power chord, which has two tones: the third inversion becomes its last one.
        var power = RollStampChoices.Wheel(dominantSeventh, 3, -2, shift: false, ctrl: true);
        Assert.Equal((RollChordStamp.Power.Name, 1), (power.Type.Name, power.Inversion));
    }

    [Fact]
    public void StampWheel_ChangesNoSong()
    {
        var rig = new Rig(Empty, RollTool.Stamp);
        string before = rig.Notes();

        _ = RollStampChoices.Wheel(RollChordStamp.DefaultType, 0, 1, shift: false, ctrl: false);

        Assert.Equal(before, rig.Notes());
        Assert.Equal(0, rig.Screen.History.UndoSteps);
    }

    // ----- FR-B18: bass note mode -----

    [Fact]
    public void StampBass_WholeChord_PlacesEveryNote()
    {
        var rig = new Rig(Empty, RollTool.Stamp);

        rig.Apply(rig.Click(Quarter, CMajorRoot));

        Assert.Equal("960+480:48 960+480:52 960+480:55", rig.Notes());
    }

    [Fact]
    public void StampBass_BassNoteOnly_PlacesTheLowestNote()
    {
        var rig = new Rig(Empty, RollTool.Stamp);
        rig.Gestures.StampBass = RollStampBass.BassOnly;
        rig.Gestures.StampInversion = 1;

        rig.Apply(rig.Click(Quarter, CMajorRoot));

        Assert.Equal("960+480:52", rig.Notes());
    }

    [Fact]
    public void StampBass_ChordWithBassBelow_AddsTheLowestNoteAnOctaveLower_InOneUndoStep()
    {
        var rig = new Rig(Empty, RollTool.Stamp);
        rig.Gestures.StampBass = RollStampBass.ChordWithBassBelow;

        // C4 and not C3: the guitar of the test song has no string that reaches C2.
        rig.Apply(rig.Click(Quarter, 60));

        Assert.Equal("960+480:48 960+480:60 960+480:64 960+480:67", rig.Notes());
        Assert.Equal(1, rig.Screen.History.UndoSteps);

        rig.Undo();

        Assert.Equal("", rig.Notes());
    }

    [Fact]
    public void StampBass_OnAGuitar_PutsTheBassOnAFreeString()
    {
        var staff = TestSongs.FromAlphaTex(Empty).Tracks[0].Staves[0];

        var notes = RollChordStamp.Notes(staff, 52, RollChordStamp.DefaultType, 0, ChordVoicing.GuitarShape, RollStampBass.ChordWithBassBelow)!;

        Assert.Equal(40, notes.Min(note => note.Pitch));
        Assert.All(notes, note => Assert.NotNull(note.StringNumber));
        Assert.Equal(notes.Count, notes.Select(note => note.StringNumber).Distinct().Count());
    }

    [Fact]
    public void StampBass_BelowTheLowestKey_CannotBePlaced()
    {
        var notes = RollChordStamp.Notes(null, 5, RollChordStamp.DefaultType, 0, ChordVoicing.Close, RollStampBass.ChordWithBassBelow);

        Assert.Null(notes);
    }

    [Fact]
    public void StampBass_ShowsTheBassInTheOutline()
    {
        var rig = new Rig(Empty, RollTool.Stamp);
        rig.Gestures.StampBass = RollStampBass.ChordWithBassBelow;

        rig.Gestures.Move(rig.X(Quarter), rig.Y(CMajorRoot), RollModifiers.None);

        Assert.Equal([36, 48, 52, 55], rig.Gestures.Feedback.Ghosts.Select(ghost => ghost.Pitch).Order());
    }

    [Theory]
    [InlineData(-3, "Eb ")]
    [InlineData(0, "D# ")]
    public void StampHover_NamesTheChordAsTheKeyOfTheBarSpellsIt(int key, string name)
    {
        var rig = new Rig(Empty, RollTool.Stamp);
        var staff = rig.Screen.Score.Tracks[0].Staves[0];
        foreach (var bar in staff.Bars)
        {
            bar.KeySignature = (AlphaTab.Model.KeySignature)key;
        }

        rig.Gestures.StampStaff = staff;
        rig.Gestures.Move(rig.X(0), rig.Y(63), RollModifiers.None);

        Assert.StartsWith(name, rig.Gestures.Feedback.Status, StringComparison.Ordinal);
    }

    // ----- FR-B21 and FR-B33: hear before placing, the preview switch -----

    [Fact]
    public void HearStamp_GivesTheChordUnderTheMouse_AndChangesNoSong()
    {
        var rig = new Rig(Empty, RollTool.Stamp);

        rig.Gestures.Move(rig.X(Quarter), rig.Y(CMajorRoot), RollModifiers.None);

        Assert.Equal([48, 52, 55], rig.Gestures.StampPitchesAtPointer());
        Assert.Equal(0, rig.Screen.History.UndoSteps);
        Assert.Equal("", rig.Notes());
    }

    [Fact]
    public void HearStamp_OffTheGrid_GivesNothing()
    {
        var rig = new Rig(Empty, RollTool.Stamp);

        rig.Gestures.Move(ChordPixels, rig.Y(CMajorRoot), RollModifiers.None);

        Assert.Empty(rig.Gestures.StampPitchesAtPointer());
    }

    [Fact]
    public void ChordPreview_PlaysThePlacedChord_WhenOn_AndStaysSilentWhenOff_ButHearStillPlays()
    {
        var rig = new Rig(Empty, RollTool.Stamp);
        rig.Apply(rig.Click(Quarter, CMajorRoot));
        Assert.Equal([48, 52, 55], rig.Gestures.Feedback.PitchesToHear);

        rig.Gestures.StampPreviews = false;
        rig.Apply(rig.Click(3 * Quarter, CMajorRoot));
        Assert.Empty(rig.Gestures.Feedback.PitchesToHear);
        Assert.Equal([48, 52, 55], rig.Gestures.StampPitchesAtPointer());
    }

    [Fact]
    public void ChordPreview_IsKeptInTheSettings_AndOnByDefault()
    {
        var settings = new GuitarProWizard.Core.Settings.EditorSettings();

        Assert.True(settings.RollStampPreview);
        Assert.Equal(RollStampBass.Chord, settings.RollStampBass);
    }

    // ----- FR-C14: scrub -----

    private static void PressScrub(Rig rig, long tick)
    {
        rig.Gestures.Press(rig.X(tick), rig.Y(CMajorRoot), RollButton.Right, RollModifiers.Alt, 1);
    }

    [Fact]
    public void Scrub_PlaysTheNotesUnderTheMouseAtEachMoment_OnceEach_AndChangesNoSong()
    {
        var rig = new Rig(ThreeNotes);
        PressScrub(rig, 100);
        Assert.Equal([48], rig.Gestures.Feedback.PitchesToHear);

        rig.Gestures.Move(rig.X(500), rig.Y(CMajorRoot), RollModifiers.Alt);
        Assert.Empty(rig.Gestures.Feedback.PitchesToHear);

        rig.Gestures.Move(rig.X(1000), rig.Y(CMajorRoot), RollModifiers.Alt);
        Assert.Equal(rig.PitchesAt(1000), rig.Gestures.Feedback.PitchesToHear);

        rig.Gestures.Move(rig.X(2000), rig.Y(CMajorRoot), RollModifiers.Alt);
        Assert.Empty(rig.Gestures.Feedback.PitchesToHear);

        rig.Gestures.Move(rig.X(2900), rig.Y(CMajorRoot), RollModifiers.Alt);
        Assert.Equal([48], rig.Gestures.Feedback.PitchesToHear);

        rig.Gestures.Release(rig.X(2900), rig.Y(CMajorRoot));
        Assert.Null(rig.Gestures.Finished);
        Assert.Equal(0, rig.Screen.History.UndoSteps);
    }

    [Fact]
    public void Scrub_OnAChord_PlaysAllItsNotesTogether()
    {
        var rig = new Rig(ChordFirst);

        PressScrub(rig, 100);

        Assert.Equal(rig.PitchesAt(100), rig.Gestures.Feedback.PitchesToHear);
        Assert.Equal(2, rig.Gestures.Feedback.PitchesToHear.Count);
    }

    [Fact]
    public void Scrub_ReplaysANoteWhenTheMouseLeavesAndComesBack()
    {
        var rig = new Rig(ThreeNotes);
        PressScrub(rig, 100);
        rig.Gestures.Move(rig.X(2000), rig.Y(CMajorRoot), RollModifiers.Alt);

        rig.Gestures.Move(rig.X(200), rig.Y(CMajorRoot), RollModifiers.Alt);

        Assert.Equal([48], rig.Gestures.Feedback.PitchesToHear);
    }

    [Fact]
    public void RightClickWithoutAlt_StillOpensTheMenu()
    {
        var rig = new Rig(ThreeNotes);

        rig.Gestures.Press(rig.X(2000), rig.Y(CMajorRoot), RollButton.Right, RollModifiers.None, 1);
        rig.Gestures.Release(rig.X(2000), rig.Y(CMajorRoot));

        Assert.IsType<RollOpenEmptyMenu>(rig.Gestures.Finished);
    }

    // ----- FR-B27 and FR-J06: the side tool bar and the arpeggio button -----

    [Fact]
    public void SideBar_HasTheFiveDefaultButtons_InOrder()
    {
        Assert.Equal(["Strum", "Join", "Arpeggio", "Quantize", "Velocity…"], RollSideBar.ButtonsFor(new GuitarProWizard.Core.Settings.EditorSettings().RollSideBarButtons).Select(button => button.Label));
        Assert.All(RollSideBar.Offered, button => Assert.NotEqual("", button.ToolTip));
    }

    [Fact]
    public void SideBar_EachButtonRunsItsTool_QuantizeAndStrumByTheirRollLines()
    {
        var rollLines = new List<EditorAction>();
        var tools = new List<EditorAction>();

        foreach (var button in RollSideBar.ButtonsFor(RollSideBar.DefaultIds))
        {
            RollSideBar.Run(button, rollLines.Add, tools.Add);
        }

        Assert.Equal([EditorAction.RollStrum, EditorAction.RollQuantize], rollLines);
        Assert.Equal([EditorAction.JoinRollNotes, EditorAction.ArpeggioLast, EditorAction.SetVelocity], tools);
        Assert.All(tools, action => Assert.NotNull(EditorTools.Registry.ForAction(action)));
    }


    // ----- FR-B27: the buttons on the strip are a setting -----

    private sealed class StripHost : IRollViewHost
    {
        public List<string> Shown { get; private set; } = [];

        public EditResult LoopTimeSelection() => EditResult.Done([]);

        public EditResult ClearLoop() => EditResult.Done([]);

        public EditResult StopAllSound() => EditResult.Done([]);

        public EditResult ToggleHideEmptyDrumRows() => EditResult.Done([]);

        public EditResult ShowKeyGuesses() => EditResult.Done([]);

        public EditResult ShowOutOfScaleList() => EditResult.Done([]);

        public EditResult ToggleFoldToScale() => EditResult.Done([]);

        public EditResult SetSideBarButtons(IReadOnlyList<string> ids)
        {
            Shown = [.. ids];
            return EditResult.Done([]);
        }
    }

    [Fact]
    public void SideBarButtons_AreStrumJoinArpeggioQuantizeVelocity_ByDefault()
    {
        var editor = new GuitarProWizard.Core.Settings.WizardSettings().Editor;

        Assert.Equal(["strum", "join", "arpeggio", "quantize", "velocity"], editor.RollSideBarButtons);
        Assert.Equal(["strum", "join", "arpeggio", "quantize", "velocity"], RollSideBar.IdsFrom(ToolValues.Defaults(RollSideBar.Fields)));
    }

    [Fact]
    public void SideBarButtons_ChosenSet_IsKeptAfterSaveAndReload()
    {
        using var folder = new TempFolder("sidebarsetting");
        var settings = new GuitarProWizard.Core.Settings.WizardSettings();
        settings.Editor.RollSideBarButtons = ["legato", "velocity"];

        new GuitarProWizard.Core.Settings.SettingsStore(folder.Path).SaveLast(settings);
        var reloaded = new GuitarProWizard.Core.Settings.SettingsStore(folder.Path).LoadLast().Editor;

        Assert.Equal(["legato", "velocity"], reloaded.RollSideBarButtons);
    }

    [Fact]
    public void SideBarButtons_Tool_GivesTheChosenButtons_AndTheStripShowsThemInItsOwnOrder()
    {
        var screen = Open(Empty);
        var host = new StripHost();
        screen.RollView = host;
        var tool = EditorTools.Registry.ForAction(EditorAction.SideBarButtons)!;
        var values = ToolValues.Defaults(tool.Fields)
            .With("strum", ToolField.ToggleText(false))
            .With("legato", ToolField.ToggleText(true));

        var result = tool.Run(screen, values);

        Assert.True(result.Success, result.Message);
        Assert.Equal(["join", "arpeggio", "quantize", "velocity", "legato"], host.Shown);
        Assert.Equal(["Join", "Arpeggio", "Quantize", "Velocity…", "Legato"], RollSideBar.ButtonsFor(host.Shown).Select(button => button.Label));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void SideBarButtons_NoneChosen_GivesAnEmptyStrip()
    {
        Assert.Empty(RollSideBar.ButtonsFor([]));
        Assert.Empty(RollSideBar.ButtonsFor(["nobody"]));
    }

    private static EditorScreen Open(string alphaTex) => new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    [Fact]
    public void ArpeggioButton_RunsTheArpeggioWithTheLastSettings_InOneUndoStep()
    {
        using var folder = new TempFolder("sidearpeggio");
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), request => request.Values.With("pattern", "Down").With("subdivision", "1/8"));
        var dialogSong = OpenChord();
        Assert.True(runner.Run(EditorTools.Registry.ForAction(EditorAction.Arpeggio)!, dialogSong).Success);

        var buttonSong = OpenChord();
        var result = runner.RunSaved(EditorTools.Registry.ForAction(EditorAction.ArpeggioLast)!, buttonSong);

        Assert.True(result.Success, result.Message);
        Assert.Equal(Pitches(dialogSong), Pitches(buttonSong));
        Assert.Equal([52, 47, 40, 52], Pitches(buttonSong).Take(4));
        Assert.Equal(1, buttonSong.History.UndoSteps);

        Assert.True(buttonSong.Undo().Success);
        Assert.Equal(3, buttonSong.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count);
    }

    [Fact]
    public void ArpeggioButton_BeforeAnyDialog_UsesTheDefaultSettings()
    {
        using var folder = new TempFolder("sidearpeggiodefault");
        var runner = new ToolRunner(new ToolSettingsStore(folder.Path), _ => null);
        var song = OpenChord();

        Assert.True(runner.RunSaved(EditorTools.Registry.ForAction(EditorAction.ArpeggioLast)!, song).Success);

        Assert.Equal([40, 47, 52, 40], Pitches(song).Take(4));
    }

    [Fact]
    public void NewTools_HaveNoKey_AndAreInTheToolsList()
    {
        foreach (var action in new[] { EditorAction.HearStampChord, EditorAction.ArpeggioLast })
        {
            var tool = EditorTools.Registry.ForAction(action);
            Assert.NotNull(tool);
            Assert.Equal("", EditorKeys.ShortcutOf(action));
        }

        Assert.Equal(RollViewTools.ViewGroup, EditorTools.Registry.ForAction(EditorAction.HearStampChord)!.Group);
    }

    private static EditorScreen OpenChord()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(WithChord), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static List<int> Pitches(EditorScreen screen) =>
        [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Where(beat => beat.Notes.Count > 0).Select(beat => (int)beat.Notes[0].RealValue)];
    // ----- The Stamp adds bars at the end of the song (SS-QB11-C11-C03) -----

    private const long FourBarsEnd = 4 * 4 * Quarter;

    private static RollEdit? StampAt(Rig rig, long start, int ticks) =>
        RollChordStamp.StampEdit(
            rig.Screen.Score.Tracks[0].Staves[0], rig.Model, start, ticks, CMajorRoot, RollChordStamp.DefaultType, 0, ChordVoicing.GuitarShape, 480, default);

    [Fact]
    public void AChordStampedTwoBarsAfterTheEnd_AddsTheBars_AndOneUndoTakesChordAndBarsAway()
    {
        var rig = new Rig(Empty, RollTool.Stamp);

        rig.Apply(StampAt(rig, FourBarsEnd + (2 * 4 * Quarter), Quarter));
        int barsWithChord = rig.Screen.Score.MasterBars.Count;
        rig.Undo();

        Assert.Equal(7, barsWithChord);
        Assert.Equal(4, rig.Screen.Score.MasterBars.Count);
        Assert.Equal("", rig.Notes());
    }

    [Fact]
    public void AQuarterChordOnTheLastEighthOfTheLastBar_AddsOneBarAndIsTiedIntoIt()
    {
        var rig = new Rig(Empty, RollTool.Stamp);

        rig.Apply(StampAt(rig, FourBarsEnd - (Quarter / 2), Quarter));

        Assert.Equal(5, rig.Screen.Score.MasterBars.Count);
        var inNewBar = rig.Screen.Score.Tracks[0].Staves[0].Bars[4].Voices[0].Beats[0].Notes;
        Assert.NotEmpty(inNewBar);
        Assert.All(inNewBar, note => Assert.True(note.IsTieDestination));
    }

    [Fact]
    public void AClickBehindTheSongWithTheStamp_WritesTheChordInANewBar()
    {
        var rig = new Rig(Empty, RollTool.Stamp);
        rig.View.ScrollTick = rig.Model.Time.BarStart(3);

        rig.Apply(rig.Click(FourBarsEnd + 100, CMajorRoot));

        Assert.Equal(5, rig.Screen.Score.MasterBars.Count);
    }

    [Fact]
    public void AChordInTheMiddleOfTheSong_AddsNoBar_AndOneThatCannotBePlayedIsNoEdit()
    {
        var rig = new Rig(Empty, RollTool.Stamp);
        const int LowE = 40;

        rig.Apply(StampAt(rig, 4 * Quarter, Quarter));
        // No string lies an octave below the low E, so this chord with its bass below cannot be played.
        var unplayable = RollChordStamp.StampEdit(
            rig.Screen.Score.Tracks[0].Staves[0], rig.Model, FourBarsEnd, Quarter, LowE, RollChordStamp.DefaultType, 0, ChordVoicing.GuitarShape, 480, default,
            RollStampBass.ChordWithBassBelow);

        Assert.Equal(4, rig.Screen.Score.MasterBars.Count);
        Assert.Null(unplayable);
    }

}
