using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Drum tracks in the roll (SS-PR-S1-21): rows by drum name, hits instead of bars, and the edits that stay refused on drums.</summary>
public class PianoRollDrumTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int Kick = 36;
    private const int Snare = 38;
    private const int ClosedHiHat = 42;
    private const int PedalHiHat = 44;
    private const int OpenHiHat = 46;
    private const int Crash = 49;
    private const int RideBell = 53;
    private const int BarTicks = 4 * Quarter;
    private const double Close = 6;

    private const string Header = "\\title \"T\" . ";
    private const string Drums = Header + "\\track \"Drums\" \\instrument percussion :4 36 38 42 49 | r r r r | r r r r | r r r r |";
    private const string FullKit = Header + "\\track \"Drums\" \\instrument percussion :4 36 38 42 44 | 46 45 47 49 | 50 51 r r | r r r r |";
    private const string KickAndSnareOnly = Header + "\\track \"Drums\" \\instrument percussion :4 36 38 r r | r r r r |";

    /// <summary>A screen, the model and drum rows of its first staff, a viewport on those rows (0.1 pixel per tick) and the gesture machine.</summary>
    private sealed class Rig
    {
        public Rig(string alphaTex = Drums, RollTool tool = RollTool.Pencil, bool hideEmptyRows = false)
        {
            Screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
            HideEmptyRows = hideEmptyRows;
            View = new RollViewport { Width = 900, Height = 400 };
            Gestures = new RollGestures(Reload(), View) { Tool = tool, GridStepTicks = Eighth, PencilTicks = Quarter, IsDrumStaff = true };
            View.BeatWidth = 96;
            View.RowHeight = 14;
        }

        public EditorScreen Screen { get; }

        public bool HideEmptyRows { get; }

        public RollModel Model { get; private set; } = null!;

        public RollDrumRows Rows { get; private set; } = null!;

        public RollViewport View { get; }

        public RollGestures Gestures { get; }

        public Staff Staff => Screen.Score.Tracks[0].Staves[0];

        public RollKeyContext KeyContext => new(0, 0, 0, true, Eighth, false, Rows);

        public double X(long tick) => View.XOf(tick) + 1;

        public double Y(int sound) => View.YOf(sound) + (View.RowHeight / 2);

        /// <summary>Reads the model and the rows again after an edit, as the App does.</summary>
        public RollModel Reload()
        {
            Model = RollModel.Build(Screen.Score, 0, 0);
            Rows = RollDrumRows.Build(Staff, Model, HideEmptyRows, Rows);
            View.SetSong(Model.Time);
            View.DrumRows = Rows;
            if (Gestures is not null)
            {
                Gestures.Model = Model;
            }

            return Model;
        }

        public RollAction? Click(long tick, int sound, RollModifiers modifiers = RollModifiers.None, int clickCount = 1)
        {
            Gestures.Press(X(tick), Y(sound), RollButton.Left, modifiers, clickCount);
            Gestures.Release(X(tick), Y(sound));
            return Gestures.Finished;
        }

        public RollAction? Drag(double fromX, double fromY, double toX, double toY, RollModifiers modifiers = RollModifiers.None)
        {
            Gestures.Press(fromX, fromY, RollButton.Left, modifiers, 1);
            Gestures.Move((fromX + toX) / 2, (fromY + toY) / 2, modifiers);
            Gestures.Move(toX, toY, modifiers);
            Gestures.Release(toX, toY);
            return Gestures.Finished;
        }

        public RollEdit Apply(RollAction? action)
        {
            var edit = Assert.IsType<RollEdit>(action);
            Apply(edit.Command);
            return edit;
        }

        public void Apply(RollKeyEdit keyEdit) => Apply(Assert.IsType<RollChangeCommand>(keyEdit.Command));

        private void Apply(RollChangeCommand command)
        {
            var result = Screen.Apply(command);
            Assert.True(result.Success, result.Message);
            Reload();
        }

        /// <summary>The hits of the edited voice as "start:sound", in time order.</summary>
        public string Hits() => HitsOf(Model);

        public SelectedItem ItemAt(long start, int sound) =>
            Model.NotesIn(start, start + 1, sound, sound).Single(note => note.Start == start && !note.IsFaint).Item;
    }

    private static string HitsOf(RollModel model) => string.Join(
        " ",
        Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar).Where(note => !note.IsFaint).Select(note => $"{note.Start}:{note.Pitch}"));

    private static double Distance(SKColor first, SKColor second) =>
        Math.Sqrt(Math.Pow(first.Red - second.Red, 2) + Math.Pow(first.Green - second.Green, 2) + Math.Pow(first.Blue - second.Blue, 2));

    // ----- Rows (FR-R01 to R03, R13, R16, R18, GC13, GC28) -----

    [Fact]
    public void Rows_OfAKit_HaveShortColumnNames_ThatNeedNoCutting()
    {
        var rig = new Rig(FullKit);
        var names = rig.Rows.Rows.Select(row => row.ColumnName).ToList();

        Assert.Equal(["Kick", "Snare", "Hi-hat", "Pedal HH", "Open HH", "Low tom", "Mid tom", "Crash", "High tom", "Ride"], names);
        Assert.All(names, name => Assert.True(name.Length <= 8, name));
    }

    [Fact]
    public void Rows_OfAKit_ArePaneNamesInPaneOrder_WithTheKickAtTheBottom_AndTheHiHatsTogether()
    {
        var rig = new Rig(FullKit);

        var names = rig.Rows.Rows.Select(row => row.Name).ToList();

        Assert.Equal(["Kick", "Snare", "Closed hi-hat", "Pedal hi-hat", "Open hi-hat", "Low tom", "Mid tom", "Crash", "High tom", "Ride"], names);
        Assert.Equal(0, rig.Rows.SlotOf(Kick));
        Assert.Equal(4, rig.Rows.SlotOf(OpenHiHat));
        Assert.Equal(Kick, rig.Rows.SoundAtSlot(0));
        Assert.Null(rig.Rows.SoundAtSlot(rig.Rows.Count));
    }

    [Fact]
    public void Rows_MarkTheDrumsTheVoiceHits_AndKeepTheKitsDrumNumbers()
    {
        var rig = new Rig();

        var used = RollDrumRows.Build(rig.Staff, rig.Model, hideEmptyRows: true).Rows.Select(row => row.Sound).Order().ToList();

        Assert.Equal([Kick, Snare, ClosedHiHat, Crash], used);
        var kick = rig.Rows.RowOf(Kick)!;
        Assert.Equal(DrumKit.IndexOf(rig.Staff, Kick), kick.ArticulationIndex);
    }

    [Fact]
    public void Rows_WithHideEmpty_ListOnlyTheUsedDrums_AndTheWholeKitWhenNothingIsUsed()
    {
        var rig = new Rig();
        rig.Staff.Track.PercussionArticulations.Add(new InstrumentArticulation { OutputMidiNumber = RideBell, StaffLine = 2 });
        var emptyDrums = new Rig(Header + "\\track \"Drums\" \\instrument percussion :1 r | r |", hideEmptyRows: true);

        var whole = RollDrumRows.Build(rig.Staff, rig.Model);
        var hidden = RollDrumRows.Build(rig.Staff, rig.Model, hideEmptyRows: true);

        Assert.Equal([Kick, Snare, ClosedHiHat, Crash, RideBell], whole.Rows.Select(row => row.Sound));
        Assert.Equal([Kick, Snare, ClosedHiHat, Crash], hidden.Rows.Select(row => row.Sound));
        Assert.True(emptyDrums.Rows.Count > 4);
    }

    [Fact]
    public void Rows_WithHideEmpty_KeepARowWhoseLastHitIsTakenOff_UntilTheSwitchOrAnotherTrack()
    {
        var rig = new Rig(hideEmptyRows: true);
        double crashY = rig.View.YOf(Crash);
        var crashBeat = rig.Staff.Bars[0].Voices[0].Beats[3];
        crashBeat.RemoveNote(crashBeat.Notes[0]);

        rig.Reload();

        Assert.Equal([Kick, Snare, ClosedHiHat, Crash], rig.Rows.Rows.Select(row => row.Sound));
        Assert.Equal(crashY, rig.View.YOf(Crash));
        var shownAll = RollDrumRows.Build(rig.Staff, rig.Model, false, rig.Rows);
        Assert.Equal([Kick, Snare, ClosedHiHat], RollDrumRows.Build(rig.Staff, rig.Model, true, shownAll).Rows.Select(row => row.Sound));
        var other = new Rig(KickAndSnareOnly, hideEmptyRows: true);
        Assert.Equal([Kick, Snare], RollDrumRows.Build(other.Staff, other.Model, true, rig.Rows).Rows.Select(row => row.Sound));
        Assert.Contains("editorSettings().RollHideEmptyDrumRows, View.DrumRows)", AppSource.File("ViewModels", "PianoRollViewModel.Drums.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void Rows_OfATrackWithAGuitarProArticulation_ListItAfterTheKitWithItsGeneralMidiName()
    {
        var rig = new Rig();
        rig.Staff.Track.PercussionArticulations.Add(new InstrumentArticulation { OutputMidiNumber = RideBell, StaffLine = 2 });

        var rows = RollDrumRows.Build(rig.Staff, rig.Model);

        var last = rows.Rows[^1];
        Assert.Equal((RideBell, "Ride bell"), (last.Sound, last.Name));
        Assert.Equal(rig.Staff.Track.PercussionArticulations.Count - 1, last.ArticulationIndex);
    }

    [Fact]
    public void Rows_OfATrackWithoutADrumList_AreTheGeneralMidiKit_AndAUsedDrumOutsideItGetsARow()
    {
        var rig = new Rig();
        var hitNotes = rig.Staff.Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => (Note: note, Sound: MusicReader.SoundingPitch(note))).ToList();
        rig.Staff.Track.PercussionArticulations.Clear();
        foreach (var (note, sound) in hitNotes)
        {
            note.PercussionArticulation = sound;
        }

        var rows = RollDrumRows.Build(rig.Staff, RollModel.Build(rig.Screen.Score, 0, 0));

        Assert.Equal(Kick, rows.Rows[0].Sound);
        Assert.Equal(DrumKit.PiecesOf(rig.Staff).Count, rows.Count);
        Assert.Equal("Drum 30", RollDrumRows.NameOf(30));
    }

    [Fact]
    public void ADrumUsedOutsideTheKit_GetsARowAndItsGeneralMidiName()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"Drums\" \\instrument percussion :4 36 56 | r r r r | r r r r |");
        var staff = score.Tracks[0].Staves[0];

        var rows = RollDrumRows.Build(staff, RollModel.Build(score, 0, 0));

        Assert.Equal("Cowbell", rows.RowOf(56)?.Name);
    }

    [Fact]
    public void IsDrumView_IsTrueForADrumStaff_AndForAStaffOnMidiChannelTen()
    {
        var drums = TestSongs.FromAlphaTex(Drums);
        var guitar = TestSongs.FromAlphaTex(Header + ":4 3.5 r r r | r r r r |");
        Assert.True(RollDrumRows.IsDrumView(drums.Tracks[0].Staves[0]));
        Assert.False(RollDrumRows.IsDrumView(guitar.Tracks[0].Staves[0]));

        guitar.Tracks[0].PlaybackInfo.PrimaryChannel = 9;
        Assert.True(RollDrumRows.IsDrumView(guitar.Tracks[0].Staves[0]));
        var rows = RollDrumRows.Build(guitar.Tracks[0].Staves[0], RollModel.Build(guitar, 0, 0));
        Assert.Equal("Kick", rows.Rows[0].Name);
    }

    // ----- View and hit test in rows -----

    [Fact]
    public void ViewAndHitTest_WorkInRows_AndGiveTheDrumOfTheRow()
    {
        var rig = new Rig();
        var snareHit = rig.ItemAt(Quarter, Snare);

        var onHit = RollHitTest.At(rig.Model, rig.View, rig.X(Quarter), rig.Y(Snare));
        var onEmptyRow = RollHitTest.At(rig.Model, rig.View, rig.X(2 * BarTicks), rig.Y(Crash));
        var belowRows = RollHitTest.At(rig.Model, rig.View, rig.X(Quarter), rig.View.YOfValue(-2));

        Assert.Equal((RollHitKind.NoteBody, Snare), (onHit.Kind, onHit.Pitch));
        Assert.Equal(snareHit, onHit.Note!.Item);
        Assert.Equal((RollHitKind.Empty, Crash), (onEmptyRow.Kind, onEmptyRow.Pitch));
        Assert.Equal(-1, belowRows.Pitch);
        Assert.Equal(Snare, rig.View.PitchAt(rig.Y(Snare)));
        Assert.Equal(rig.Rows.Count - 1, rig.View.HighestValue);
    }

    [Fact]
    public void AHit_IsPickedAroundItsStart_AndHasNoEdgesToResize()
    {
        var rig = new Rig();

        var before = RollHitTest.At(rig.Model, rig.View, rig.View.XOf(Quarter) - 4, rig.Y(Snare));
        var after = RollHitTest.At(rig.Model, rig.View, rig.View.XOf(Quarter) + 4, rig.Y(Snare));
        var farRight = RollHitTest.At(rig.Model, rig.View, rig.View.XOf(Quarter) + 40, rig.Y(Snare));

        Assert.Equal((RollHitKind.NoteBody, RollHitKind.NoteBody, RollHitKind.Empty), (before.Kind, after.Kind, farRight.Kind));
    }

    // ----- Placing hits (FR-R06, R07, GC14, GC15, GC17) -----

    [Fact]
    public void Pencil_ClickOnARow_PlacesAKickAndASnare_EachOneUndoStep_AndUndoIsExact()
    {
        var rig = new Rig();
        var before = EditTestHelper.SavedContent(rig.Screen.Score);

        var kickEdit = rig.Apply(rig.Click(BarTicks + 100, Kick));
        var heard = rig.Gestures.Feedback.PitchesToHear;
        var snareEdit = rig.Apply(rig.Click(BarTicks + Quarter, Snare));

        Assert.Equal("Add hit", kickEdit.Command.Description);
        Assert.Equal(2, rig.Screen.History.UndoSteps);
        Assert.Contains($"{BarTicks}:{Kick}", rig.Hits());
        Assert.Contains($"{BarTicks + Quarter}:{Snare}", rig.Hits());
        var written = rig.Model.NotesIn(BarTicks, BarTicks + 1, Kick, Kick).Single();
        Assert.Equal(Eighth, written.SoundTicks);
        Assert.Equal([Kick], heard);
        Assert.Single(snareEdit.Command.Placed);

        Assert.True(rig.Screen.Undo().Success);
        Assert.True(rig.Screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Fact]
    public void ANewHit_SnapsToTheGridEvenWithAltHeld_AndTakesTheGridStepAsItsLength()
    {
        var rig = new Rig();

        rig.Apply(rig.Click(BarTicks + 700, Snare, RollModifiers.Alt));

        var hit = rig.Model.NotesIn(BarTicks + 480, BarTicks + 481, Snare, Snare).Single();
        Assert.Equal((BarTicks + Eighth, Eighth), (hit.Start, hit.SoundTicks));
    }

    [Fact]
    public void PlacedHits_SavedAndReopened_KeepTheirDrumInTheTracksList()
    {
        var rig = new Rig();
        rig.Apply(rig.Click(BarTicks, Kick));
        rig.Apply(rig.Click(BarTicks + Quarter, Snare));
        rig.Apply(rig.Click(BarTicks + (2 * Quarter), ClosedHiHat));

        var reopened = TestSongs.RoundTrip(rig.Screen.Score);

        var reopenedModel = RollModel.Build(reopened, 0, 0);
        Assert.Equal(rig.Hits(), HitsOf(reopenedModel));
        var note = reopened.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes.Single();
        Assert.Equal(Kick, MusicReader.SoundingPitch(note));
        Assert.Equal(DrumKit.IndexOf(reopened.Tracks[0].Staves[0], Kick), (int)note.PercussionArticulation);
        Assert.Equal(EditTestHelper.NoteFacts(rig.Screen.Score), EditTestHelper.NoteFacts(reopened));
    }

    [Fact]
    public void Pencil_ClickOnAHit_TakesItOff_AndAnotherClickPutsItBack()
    {
        var rig = new Rig();

        var removal = rig.Apply(rig.Click(Quarter, Snare));

        Assert.Equal("Remove hit", removal.Command.Description);
        Assert.DoesNotContain($"{Quarter}:{Snare}", rig.Hits());
        rig.Apply(rig.Click(Quarter, Snare));
        Assert.Contains($"{Quarter}:{Snare}", rig.Hits());
    }

    [Fact]
    public void SelectTool_ClickOnAHit_SelectsIt()
    {
        var rig = new Rig(tool: RollTool.Select);

        var action = rig.Click(Quarter, Snare);

        var select = Assert.IsType<RollSelect>(action);
        Assert.Equal([rig.ItemAt(Quarter, Snare)], select.Items);
    }

    [Fact]
    public void Pencil_DragAlongARow_PutsAHitOnEveryGridStep_AsOneUndoStep_AndSkipsExistingHits()
    {
        var rig = new Rig();
        var before = EditTestHelper.SavedContent(rig.Screen.Score);

        rig.Gestures.Press(rig.X(BarTicks), rig.Y(ClosedHiHat), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(BarTicks + Quarter), rig.Y(ClosedHiHat), RollModifiers.None);
        var ghosts = rig.Gestures.Feedback.Ghosts;
        rig.Gestures.Move(rig.X(BarTicks + (2 * Quarter)), rig.Y(ClosedHiHat), RollModifiers.None);
        rig.Gestures.Release(rig.X(BarTicks + (2 * Quarter)), rig.Y(ClosedHiHat));
        rig.Apply(rig.Gestures.Finished);

        Assert.All(ghosts, ghost => Assert.True(ghost.IsHit));
        string hats = string.Join(" ", rig.Model.NotesIn(BarTicks, BarTicks + BarTicks, ClosedHiHat, ClosedHiHat).Select(note => note.Start));
        Assert.Equal($"{BarTicks} {BarTicks + Eighth} {BarTicks + Quarter} {BarTicks + Quarter + Eighth} {BarTicks + (2 * Quarter)}", hats);
        Assert.Equal(1, rig.Screen.History.UndoSteps);

        rig.Gestures.Press(rig.X(3 * Eighth), rig.Y(ClosedHiHat), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(5 * Eighth), rig.Y(ClosedHiHat), RollModifiers.None);
        rig.Gestures.Move(rig.X(2400), rig.Y(ClosedHiHat), RollModifiers.None);
        rig.Gestures.Release(rig.X(2400), rig.Y(ClosedHiHat));
        rig.Apply(rig.Gestures.Finished);
        string overTheExistingHat = string.Join(" ", rig.Model.NotesIn(0, BarTicks, ClosedHiHat, ClosedHiHat).Select(note => note.Start));
        Assert.Equal("1440 1920 2400", overTheExistingHat);

        Assert.True(rig.Screen.Undo().Success);
        Assert.True(rig.Screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Fact]
    public void Pencil_BelowTheLastRow_IsForbiddenAndAddsNothing()
    {
        var rig = new Rig();
        double below = rig.View.YOfValue(-1) + 3;

        rig.Gestures.Move(rig.X(2000), below, RollModifiers.None);
        var hover = rig.Gestures.Feedback.Pointer;
        rig.Gestures.Press(rig.X(2000), below, RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Release(rig.X(2000), below);

        Assert.Equal(RollPointer.Forbidden, hover);
        Assert.Null(rig.Gestures.Finished);
    }

    [Fact]
    public void ADrumStaffWithoutRowsOnTheView_StaysReadOnly()
    {
        var rig = new Rig();
        rig.View.DrumRows = null;
        rig.View.TopPitch = 70;

        rig.Gestures.Move(rig.X(2000), rig.Y(60), RollModifiers.None);
        var hover = rig.Gestures.Feedback.Pointer;
        rig.Gestures.Press(rig.X(2000), rig.Y(60), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Release(rig.X(2000), rig.Y(60));

        Assert.Equal(RollPointer.Forbidden, hover);
        Assert.Null(rig.Gestures.Finished);
    }

    // ----- Moving hits (FR-R05, GC14, GC15) -----

    [Fact]
    public void DraggingAHitToAnotherRow_ChangesItsDrum_AndKeepsItsTime()
    {
        var rig = new Rig();
        var before = EditTestHelper.SavedContent(rig.Screen.Score);
        int rowAbove = rig.Rows.SoundAtSlot(rig.Rows.SlotOf(Snare)!.Value + 1)!.Value;

        var action = rig.Drag(rig.X(Quarter), rig.Y(Snare), rig.X(Quarter), rig.Y(rowAbove));
        var edit = rig.Apply(action);

        Assert.Equal("Move notes", edit.Command.Description);
        Assert.Contains($"{Quarter}:{rowAbove}", rig.Hits());
        Assert.DoesNotContain($"{Quarter}:{Snare}", rig.Hits());
        var moved = rig.Staff.Bars[0].Voices[0].Beats[1].Notes.Single();
        Assert.Equal(DrumKit.IndexOf(rig.Staff, rowAbove), (int)moved.PercussionArticulation);
        Assert.True(rig.Screen.Undo().Success);
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    [Fact]
    public void DraggingAHitSideways_MovesItBySnappedGridSteps_ShowsAHitGhost_AndNamesTheDrum()
    {
        var rig = new Rig();

        rig.Gestures.Press(rig.X(Quarter), rig.Y(Snare), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Move(rig.X(Quarter + 1000), rig.Y(Snare), RollModifiers.None);
        var feedback = rig.Gestures.Feedback;
        rig.Gestures.Release(rig.X(Quarter + 1000), rig.Y(Snare));
        rig.Apply(rig.Gestures.Finished);

        Assert.True(Assert.Single(feedback.Ghosts).IsHit);
        Assert.StartsWith("Snare ", feedback.Status);
        Assert.Contains($"{Quarter + 960}:{Snare}", rig.Hits());
    }

    [Fact]
    public void DraggingAHitWithAlt_StillKeepsItOnTheGrid()
    {
        var rig = new Rig();
        int rowAbove = rig.Rows.SoundAtSlot(rig.Rows.SlotOf(Snare)!.Value + 1)!.Value;

        rig.Gestures.Press(rig.X(Quarter), rig.Y(Snare), RollButton.Left, RollModifiers.Alt, 1);
        rig.Gestures.Move(rig.X(Quarter + 150), rig.Y(rowAbove), RollModifiers.Alt);
        rig.Gestures.Release(rig.X(Quarter + 150), rig.Y(rowAbove));
        rig.Apply(rig.Gestures.Finished);

        Assert.Contains($"{Quarter}:{rowAbove}", rig.Hits());
    }

    [Fact]
    public void ScaleLock_IsIgnoredOnDrums()
    {
        var rig = new Rig();
        rig.Gestures.ScaleLock = RollScale.FromName("Major", 0);
        int rowAbove = rig.Rows.SoundAtSlot(rig.Rows.SlotOf(Snare)!.Value + 1)!.Value;

        rig.Apply(rig.Drag(rig.X(Quarter), rig.Y(Snare), rig.X(Quarter), rig.Y(rowAbove)));

        Assert.Contains($"{Quarter}:{rowAbove}", rig.Hits());
    }

    [Fact]
    public void ChordStamp_OnADrumStaff_StillShowsNothingAndPlacesNothing()
    {
        var rig = new Rig(tool: RollTool.Stamp);

        rig.Gestures.Move(rig.X(2000), rig.Y(Snare), RollModifiers.None);
        var hover = rig.Gestures.Feedback;
        rig.Gestures.Press(rig.X(2000), rig.Y(Snare), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Release(rig.X(2000), rig.Y(Snare));

        Assert.Equal(RollPointer.Forbidden, hover.Pointer);
        Assert.Empty(hover.Ghosts);
        Assert.Null(rig.Gestures.Finished);
        Assert.Null(rig.Gestures.PlaceStamp(2000, Snare));
    }

    [Fact]
    public void BoxSelect_OverRows_SelectsTheHitsOfThoseRowsOnly()
    {
        var rig = new Rig(tool: RollTool.Select);
        double top = rig.View.YOf(Snare) + 1;
        double bottom = rig.View.YOf(Kick) + rig.View.RowHeight - 1;

        var action = rig.Drag(rig.X(-1) + 2, top, rig.X(3 * Quarter), bottom);

        var select = Assert.IsType<RollSelect>(action);
        var picked = select.Items.Select(rig.Model.Find).Select(note => note!.Pitch).Order().ToList();
        Assert.Equal([Kick, Snare], picked);
    }

    [Fact]
    public void EraseTool_RemovesTheHitsItCrosses()
    {
        var rig = new Rig(tool: RollTool.Erase);

        var action = rig.Drag(rig.X(Quarter) - 3, rig.Y(Snare), rig.X(Quarter) + 3, rig.Y(Snare));

        rig.Apply(action);
        Assert.DoesNotContain($"{Quarter}:{Snare}", rig.Hits());
    }

    // ----- Keys (FR-E01, FR-E02, FR-R14) -----

    [Fact]
    public void UpAndDown_MoveAHitByOneRow_AndStopAtTheEnds()
    {
        var rig = new Rig();
        var kick = rig.ItemAt(0, Kick);
        int rowAbove = rig.Rows.SoundAtSlot(1)!.Value;

        var down = RollKeyEdits.MoveInPitch(rig.Model, [kick], rig.KeyContext, -1);
        var up = RollKeyEdits.MoveInPitch(rig.Model, [kick], rig.KeyContext, 1);

        Assert.Null(down.Command);
        Assert.Equal("The hits are already on the bottom row.", down.Message);
        rig.Apply(up);
        Assert.Contains($"0:{rowAbove}", rig.Hits());
        Assert.Equal(rowAbove, up.PitchToHear);
        Assert.Equal(rowAbove, up.Area!.HighPitch);
    }

    [Fact]
    public void LeftAndRight_MoveHitsInTime()
    {
        var rig = new Rig();
        var snare = rig.ItemAt(Quarter, Snare);

        rig.Apply(RollKeyEdits.MoveInTime(rig.Model, [snare], rig.KeyContext, 1, false));

        Assert.Contains($"{Quarter + Eighth}:{Snare}", rig.Hits());
    }

    [Fact]
    public void Insert_OnADrumRow_AddsAHitOfOneGridStep_AsAPanePadDoes()
    {
        var rig = new Rig();

        var edit = RollKeyEdits.Insert(rig.Model, rig.KeyContext, BarTicks, Snare, Quarter);
        rig.Apply(edit);

        var hit = rig.Model.NotesIn(BarTicks, BarTicks + 1, Snare, Snare).Single();
        Assert.Equal(Eighth, hit.SoundTicks);
    }

    [Fact]
    public void Insert_OnADrumThatIsNoRow_OrWithoutRows_IsRefused()
    {
        var rig = new Rig();

        var unknown = RollKeyEdits.Insert(rig.Model, rig.KeyContext, BarTicks, 30, Quarter);
        var noRows = RollKeyEdits.Insert(rig.Model, rig.KeyContext with { DrumRows = null }, BarTicks, Snare, Quarter);

        Assert.Equal("This drum track has no such drum.", unknown.Message);
        Assert.Equal("This drum track has no rows in the piano roll yet.", noRows.Message);
        Assert.Null(unknown.Command);
        Assert.Null(noRows.Command);
    }

    // ----- Refusals that stay (GC19) -----

    [Fact]
    public void SetPitch_ChordBuilding_AndTransposing_StayRefusedOnDrums()
    {
        var rig = new Rig();
        var all = new[] { rig.ItemAt(0, Kick) };

        var setPitch = RollOperations.SetPitch(rig.Screen.Score, rig.Model, all, 40);
        var chord = RollChordStamp.BuildChordOn(rig.Screen.Score, rig.Model, all, RollChordStamp.DefaultType);
        var transpose = RollOperations.Transpose(rig.Screen.Score, rig.Model, all, 2);

        Assert.True(setPitch.IsRefused);
        Assert.Contains("on a drum track", setPitch.Refusal);
        Assert.True(chord.IsRefused);
        Assert.True(transpose.IsRefused);
    }

    // ----- Velocity (GC16, FR-R09) -----

    [Fact]
    public void VelocityLane_SetsAHitsVelocity_OnADrumTrack()
    {
        var rig = new Rig();
        var snare = rig.ItemAt(Quarter, Snare);

        Assert.True(rig.Screen.Apply(new SetVelocitiesCommand([(snare, 30)])).Success);

        rig.Reload();
        Assert.Equal(30, rig.Model.Find(snare)!.Velocity);
        Assert.Contains(RollLane.Stems(rig.Model, rig.View), stem => stem.Note.Pitch == Snare);
    }

    // ----- Painter (FR-R01, R04, R09) -----

    [Fact]
    public void Painter_DrawsADrumNameOnTheKeyColumn_AndAHitAsADiamondBiggerWhenLouder()
    {
        var rig = new Rig();
        Assert.True(rig.Screen.Apply(new SetVelocitiesCommand([(rig.ItemAt(0, Kick), 127), (rig.ItemAt(Quarter, Snare), 20)])).Success);
        rig.Reload();
        var colours = RollColours.Light;
        var input = new RollPaintInput(rig.Model, rig.View, colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, true);

        using var bitmap = RollPainter.Render(input);

        AssertKeyColumnShowsText(bitmap, rig.View, colours, Kick);
        AssertDiamond(bitmap, rig.View, colours, 0, Kick, loud: true);
        AssertDiamond(bitmap, rig.View, colours, Quarter, Snare, loud: false);
    }

    private static void AssertKeyColumnShowsText(SKBitmap bitmap, RollViewport view, RollColours colours, int sound)
    {
        int top = (int)view.YOf(sound) + 2;
        int bottom = (int)(view.YOf(sound) + view.RowHeight) - 3;
        var textPixels = 0;
        for (int y = top; y <= bottom; y++)
        {
            for (int x = 2; x < (int)RollViewport.KeyColumnWidth - 2; x++)
            {
                textPixels += Distance(bitmap.GetPixel(x, y), colours.KeyWhite) > Close ? 1 : 0;
            }
        }

        Assert.True(textPixels > 10, $"the key column row of drum {sound} shows no name ({textPixels} pixels)");
    }

    private static void AssertDiamond(SKBitmap bitmap, RollViewport view, RollColours colours, long tick, int sound, bool loud)
    {
        int centerX = (int)view.XOf(tick);
        int centerY = (int)(view.YOf(sound) + (view.RowHeight / 2));
        Assert.True(Distance(bitmap.GetPixel(centerX, centerY), colours.Sheet) > 40, "the middle of the hit has the note colour");
        Assert.True(Distance(bitmap.GetPixel(centerX + 5, centerY - 5), colours.Note) > 40, "the corner of the cell is outside the diamond");
        bool fifthPixelIsInside = Distance(bitmap.GetPixel(centerX + 5, centerY), colours.Sheet) > 40;
        Assert.Equal(loud, fifthPixelIsInside);
    }

    [Fact]
    public void Painter_DrawsNoBarForALongHit_OnlyTheDiamondAtItsStart()
    {
        var rig = new Rig();
        var colours = RollColours.Light;
        var input = new RollPaintInput(rig.Model, rig.View, colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, true);

        using var bitmap = RollPainter.Render(input);

        int pastTheMark = (int)(rig.View.XOf(0) + 30);
        int middleY = (int)(rig.View.YOf(Kick) + (rig.View.RowHeight / 2));
        Assert.True(Distance(bitmap.GetPixel(pastTheMark, middleY), colours.Sheet) < Close * 4);
    }

    // ----- Writing (VoiceLayout, FR-R18) -----

    [Fact]
    public void AHitLongerThanItsBar_IsCutAtTheBarLine_SoNoDrumIsTied()
    {
        var rig = new Rig();

        var command = new RollChangeCommand(0, 0, 0, [], [new RollNoteChange((2 * BarTicks) - Eighth, 3 * Quarter, 3 * Quarter, Crash)], "Add hit", Eighth);
        Assert.True(rig.Screen.Apply(command).Success);

        var notes = rig.Staff.Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Where(note => MusicReader.SoundingPitch(note) == Crash).ToList();
        Assert.All(notes, note => Assert.False(note.IsTieDestination));
        Assert.Equal(2, notes.Count);
    }

    [Fact]
    public void AHitOnADrumTheTracksListLacks_IsRefusedAndNamed()
    {
        var rig = new Rig(KickAndSnareOnly);
        var before = EditTestHelper.SavedContent(rig.Screen.Score);

        var command = new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(BarTicks, Eighth, Eighth, ClosedHiHat)], "Add hit", Eighth);
        var result = rig.Screen.Apply(command);

        Assert.False(result.Success);
        Assert.Contains("Closed hi-hat", result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(rig.Screen.Score));
    }

    // ----- Hide empty rows counts every voice -----

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Rows_WithHideEmpty_KeepTheDrumsOfEveryVoice(int editedVoice)
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"Drums\" \\instrument percussion \\voice :4 38 r r r | \\voice :4 r 36 r r |");
        var staff = score.Tracks[0].Staves[0];

        var rows = RollDrumRows.Build(staff, RollModel.Build(score, 0, 0, editedVoice), hideEmptyRows: true);

        Assert.Equal([Kick, Snare], rows.Rows.Select(row => row.Sound));
    }

    [Fact]
    public async Task Paint_FromAPickupWithoutBeats_IntoBar2_Ends_AndPaintsOnlyBar2()
    {
        var rig = new Rig(Header + "\\track \"Drums\" \\instrument percussion \\ac :4 38 | r r r r | r r r r |");
        rig.Staff.Bars[0].Voices[0].Beats.Clear();
        rig.Reload();
        Assert.Equal(rig.Model.Time.BarStart(0), rig.Model.Time.BarEnd(0));
        long secondBar = rig.Model.Time.BarStart(1);

        // The walk over the grid once never ended here: the wait ends the test instead.
        var drag = Task.Run(() => rig.Drag(rig.X(0), rig.Y(Snare), rig.X(secondBar + Eighth), rig.Y(Snare)));
        var action = await drag.WaitAsync(TimeSpan.FromSeconds(30));

        rig.Apply(action);
        // Writing the hits sets the bar starts again: the second bar now starts where the empty pickup did.
        long start = rig.Model.Time.BarStart(1);
        Assert.Empty(rig.Model.NotesInBar(0));
        Assert.Equal($"{start}:38 {start + Eighth}:38", rig.Hits());
    }

    // ----- A hit tied into the next bar (R7-H12-006) -----

    // The crash on beat 4 of bar 2 rings into bar 3.
    private const string RingingCrash = Header + "\\track \"Drums\" \\instrument percussion :4 36 38 r r | 36 38 r 49 | 49{t} 36 r r | 36 38 r r |";

    private static RollChangeCommand MoveHit(Rig rig, long from, int sound, long to)
    {
        var note = rig.Model.NotesIn(from, from + 1, sound, sound).Single(hit => hit.Start == from && !hit.IsFaint);
        var moved = new RollNoteChange(to, note.WrittenTicks, note.SoundTicks, sound, note.Item);
        return new RollChangeCommand(0, 0, 0, [note.Item], [moved], "Move hit", Eighth);
    }

    private static List<Beat> BeatsOfBar(Rig rig, int bar) => [.. rig.Staff.Bars[bar].Voices[0].Beats];

    [Theory]
    [InlineData(0, 0, 2 * Quarter)]
    [InlineData(1, BarTicks, BarTicks + (2 * Quarter))]
    [InlineData(2, (2 * BarTicks) + Quarter, (2 * BarTicks) + (2 * Quarter))]
    public void MovingAHitNearARingingCrash_KeepsTheTie_AndTheOtherBars(int movedBar, long from, long to)
    {
        var rig = new Rig(RingingCrash);
        var others = Enumerable.Range(0, 4).Where(bar => bar != movedBar).ToList();
        var before = others.Select(bar => BeatsOfBar(rig, bar)).ToList();

        var result = rig.Screen.Apply(MoveHit(rig, from, Kick, to));

        Assert.True(result.Success, result.Message);
        var tied = Assert.Single(rig.Staff.Bars[2].Voices[0].Beats[0].Notes);
        Assert.True(tied.IsTieDestination);
        Assert.Equal(Crash, MusicReader.SoundingPitch(tied));
        for (int index = 0; index < others.Count; index++)
        {
            Assert.True(before[index].SequenceEqual(BeatsOfBar(rig, others[index])), $"bar {others[index] + 1} was written again");
        }
    }

    [Fact]
    public void AHitDrawnAtTheEndOfABar_StillEndsWithTheBar()
    {
        var rig = new Rig();
        var drawn = new RollNoteChange(BarTicks - Eighth, Quarter, Quarter, Snare);

        var result = rig.Screen.Apply(new RollChangeCommand(0, 0, 0, [], [drawn], "Add hit", Eighth));

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain(rig.Staff.Bars[1].Voices[0].Beats, beat => beat.Notes.Count > 0);
        Assert.Equal(Duration.Eighth, rig.Staff.Bars[0].Voices[0].Beats[^1].Duration);
    }

    [Fact]
    public void AKickThatSoundsEarly_KeepsItsQuarter_WhenItsBarIsMovedOneBarOn()
    {
        var rig = new Rig(Header + "\\track \"Drums\" \\instrument percussion :4 r r r r | 36 38 42 49 | r r r r |");
        NotePerformances.Set(rig.Staff.Bars[1].Voices[0].Beats[0].Notes[0], new NotePerformance().WithOffset(-10));
        rig.Reload();
        var hits = rig.Model.NotesInBar(1).Where(hit => !hit.IsFaint).ToList();
        var moved = hits.Select(hit => new RollNoteChange(
            hit.Start + BarTicks, hit.WrittenTicks, hit.SoundTicks, hit.Pitch, hit.Item, WrittenStart: hit.WrittenStart + BarTicks)).ToList();

        var result = rig.Screen.Apply(new RollChangeCommand(0, 0, 0, [.. hits.Select(hit => hit.Item)], moved, "Move bar", Eighth));

        Assert.True(result.Success, result.Message);
        var written = rig.Staff.Bars[2].Voices[0].Beats;
        Assert.Equal([Duration.Quarter, Duration.Quarter, Duration.Quarter, Duration.Quarter], written.Select(beat => beat.Duration));
        Assert.All(written, beat => Assert.Single(beat.Notes));
    }

    [Fact]
    public void AMutedDrumHit_StillMovesByARow()
    {
        var rig = new Rig();
        rig.Staff.Bars[0].Voices[0].Beats[0].Notes[0].IsDead = true;
        rig.Reload();

        rig.Apply(RollKeyEdits.MoveInPitch(rig.Model, [rig.ItemAt(0, Kick)], rig.KeyContext, 1));

        Assert.DoesNotContain($"0:{Kick} ", rig.Hits(), StringComparison.Ordinal);
    }

    // The kick on beat 1 of bar 2 sounds 10 ticks early (R11-M04-003).
    private static Rig EarlyKick()
    {
        var rig = new Rig(Header + "\\track \"Drums\" \\instrument percussion :4 36 38 r r | 36 38 42 49 | r r r r |");
        NotePerformances.Set(rig.Staff.Bars[1].Voices[0].Beats[0].Notes[0], new NotePerformance().WithOffset(-10));
        rig.Reload();
        return rig;
    }

    [Theory]
    [InlineData(BarTicks + (2 * Quarter), ClosedHiHat)]
    [InlineData(Quarter, Snare)]
    public void AKickThatSoundsEarly_KeepsItsQuarter_WhenAHitNearItIsDeleted(int start, int sound)
    {
        var rig = EarlyKick();

        rig.Apply(RollKeyEdits.Delete(rig.Model, [rig.ItemAt(start, sound)], rig.KeyContext));

        Assert.Equal(Duration.Quarter, BeatsOfBar(rig, 1)[0].Duration);
    }

    [Fact]
    public void AKickThatSoundsEarly_KeepsItsQuarter_WhenItsBarIsDuplicated()
    {
        var rig = EarlyKick();
        var items = rig.Model.NotesInBar(1).Where(hit => !hit.IsFaint).Select(hit => hit.Item).ToList();

        var made = RollOperations.DuplicateAfter(rig.Screen.Score, rig.Model, items, Eighth);
        var result = rig.Screen.Apply(made.Command!);

        Assert.True(result.Success, result.Message);
        Assert.Equal(Duration.Quarter, BeatsOfBar(rig, 2)[0].Duration);
    }

    [Theory]
    [InlineData(BarTicks - 230, 240, BarTicks - 240)]
    [InlineData(0, 3 * BarTicks, 0)]
    public void ALateHitAndALongHit_StillEndWithTheirBar(int start, int ticks, int writtenStart)
    {
        var rig = new Rig();
        var drawn = new RollNoteChange(start, ticks, ticks, Snare, WrittenStart: writtenStart);

        var result = rig.Screen.Apply(new RollChangeCommand(0, 0, 0, [], [drawn], "Add hit", Eighth));

        Assert.True(result.Success, result.Message);
        Assert.DoesNotContain(BeatsOfBar(rig, 1), beat => beat.Notes.Count > 0);
    }
    [Fact]
    public void Pencil_OnTheLastRow_StillAddsItsHit()
    {
        var rig = new Rig();
        int lowest = rig.Rows.SoundAtSlot(0)!.Value;

        var action = rig.Click(5 * Quarter, lowest);

        Assert.IsType<RollEdit>(action);
    }

}
