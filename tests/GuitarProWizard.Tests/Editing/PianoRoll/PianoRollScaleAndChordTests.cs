using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollScaleAndChordTests
{
    private const int Quarter = 960;
    private const int BarTicks = 3840;
    private const int MiddleC = 60;
    private const int FretThreeOnA = 48;
    private const int Close = 6;

    private const string Header = "\\title \"T\" . ";
    private const string EmptyGuitar = Header + ":4 r r r r | r r r r | r r r r | r r r r |";
    private const string EmptyPiano = Header + "\\track \"Keys\" \\instrument 0 :4 r r r r | r r r r | r r r r | r r r r |";
    private const string OneNote = Header + ":4 r 3.5 r r | r r r r | r r r r | r r r r |";
    private const string TwoNotes = Header + ":4 3.5 5.4 r r | r r r r | r r r r | r r r r |";
    private const string CMajorChord = Header + ":4 (3.5 2.4 0.3) r r r | r r r r | r r r r | r r r r |";
    private const string Drums = Header + "\\track \"Drums\" \\instrument percussion :4 36 38 42 49 | r r r r | r r r r | r r r r |";
    private const string KeyChange = Header + ":4 0.6 r r r | \\ks G 0.6 r r r |";

    private static readonly Scale Major = ScaleTable.All[0];
    private static readonly RollScale CMajor = new(0, Major);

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

        public RollAction? Click(long tick, int pitch)
        {
            Gestures.Press(X(tick), Y(pitch), RollButton.Left, RollModifiers.None, 1);
            Gestures.Release(X(tick), Y(pitch));
            return Gestures.Finished;
        }

        public RollAction? Drag(double fromX, double fromY, double toX, double toY, RollModifiers whileDragging = RollModifiers.None)
        {
            Gestures.Press(fromX, fromY, RollButton.Left, RollModifiers.None, 1);
            Gestures.Move((fromX + toX) / 2, (fromY + toY) / 2, whileDragging);
            Gestures.Move(toX, toY, whileDragging);
            Gestures.Release(toX, toY);
            return Gestures.Finished;
        }

        public void Apply(RollEdit edit)
        {
            var result = Screen.Apply(edit.Command);
            Assert.True(result.Success, result.Message);
            Reload();
        }

        public void Reload()
        {
            Model = RollModel.Build(Screen.Score, 0, 0);
            Gestures.Model = Model;
        }

        public List<RollNote> AllNotes() => [.. Enumerable.Range(0, Model.Time.BarCount).SelectMany(Model.NotesInBar).Where(note => !note.IsFaint)];

        public string Notes() => string.Join(" ", AllNotes().Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}"));

        public SelectedItem ItemAt(long start, int pitch) =>
            Model.NotesIn(start, start + 1, pitch, pitch).Single(note => note.Start == start && !note.IsFaint).Item;

        public static IReadOnlyList<int> PitchClasses(IEnumerable<RollNote> notes) => [.. notes.Select(note => note.Pitch % 12).Distinct().Order()];
    }

    // ----- Scales -----

    [Fact]
    public void Scale_ContainsNearestAndStep()
    {
        Assert.True(CMajor.Contains(MiddleC));
        Assert.False(CMajor.Contains(MiddleC + 1));
        Assert.Equal(62, CMajor.Nearest(61));
        Assert.Equal(67, CMajor.Nearest(66));
        Assert.Equal(60, CMajor.Nearest(60));
        Assert.Equal(62, CMajor.Step(MiddleC, 1));
        Assert.Equal(62, CMajor.Step(MiddleC + 1, 1));
        Assert.Equal(59, CMajor.Step(MiddleC, -1));
        Assert.Equal(60, CMajor.Step(MiddleC + 1, -1));
        Assert.Equal(127, CMajor.Step(127, 1));
    }

    [Fact]
    public void Scale_CatalogNameOnARoot_IsFoundAndAnUnknownNameIsNot()
    {
        var minorPentatonic = RollScale.FromName("Minor Pentatonic", 9);
        Assert.NotNull(minorPentatonic);
        Assert.True(minorPentatonic!.Contains(57));
        Assert.False(minorPentatonic.Contains(59));
        Assert.Null(RollScale.FromName("No such scale", 0));
    }

    [Fact]
    public void ScaleFromKeySignature_FollowsKeyChangesBarByBarAndMinorKeys()
    {
        var score = TestSongs.FromAlphaTex(Header + ":4 r r r r | \\ks G r r r r | r r r r |");
        var view = RollScaleView.Following(score);

        Assert.Equal(0, view.ScaleAt(0)!.Root);
        Assert.Equal(7, view.ScaleAt(1)!.Root);
        Assert.Equal(7, view.ScaleAt(2)!.Root);
        Assert.Null(view.ScaleAt(3));

        score.MasterBars[0].KeySignatureType = AlphaTab.Model.KeySignatureType.Minor;
        var minor = RollScale.FromKeySignature(score.MasterBars[0]);
        Assert.Equal(9, minor.Root);
        Assert.True(minor.Contains(60) && minor.Contains(64) && minor.Contains(69));
        Assert.False(minor.Contains(61));
    }

    [Fact]
    public void ScaleLock_SnapsADrawnNoteToTheNearestScaleNote()
    {
        var rig = new Rig(EmptyGuitar) { Gestures = { ScaleLock = CMajor } };

        rig.Apply(Assert.IsType<RollEdit>(rig.Click(Quarter, MiddleC + 1)));

        Assert.Equal("960+480:62", rig.Notes());
    }

    [Fact]
    public void ScaleLock_Off_KeepsTheDrawnPitch()
    {
        var rig = new Rig(EmptyGuitar);

        rig.Apply(Assert.IsType<RollEdit>(rig.Click(Quarter, MiddleC + 1)));

        Assert.Equal("960+480:61", rig.Notes());
    }

    [Fact]
    public void ScaleLock_SnapsAMovedNote()
    {
        var rig = new Rig(OneNote) { Gestures = { ScaleLock = CMajor } };

        var edit = Assert.IsType<RollEdit>(rig.Drag(rig.X(Quarter) + 48, rig.Y(FretThreeOnA), rig.X(Quarter) + 48, rig.Y(FretThreeOnA + 1)));
        rig.Apply(edit);

        Assert.Equal("960+960:50", rig.Notes());
    }

    [Fact]
    public void ScaleLock_CtrlHeldWhileDragging_MovesTheNoteToTheExactPitch()
    {
        var rig = new Rig(OneNote) { Gestures = { ScaleLock = CMajor } };

        var edit = Assert.IsType<RollEdit>(rig.Drag(rig.X(Quarter) + 48, rig.Y(FretThreeOnA), rig.X(Quarter) + 48, rig.Y(FretThreeOnA + 1), RollModifiers.Ctrl));
        rig.Apply(edit);

        Assert.Equal($"960+960:{FretThreeOnA + 1}", rig.Notes());
    }

    [Fact]
    public void ScaleLock_KeyboardSemitoneMove_GoesToTheNextScaleNote()
    {
        var rig = new Rig(OneNote);
        var item = rig.ItemAt(Quarter, FretThreeOnA);

        var locked = RollOperations.Transpose(rig.Screen.Score, rig.Model, [item], 1, CMajor);
        Assert.False(locked.IsRefused, locked.Refusal);
        Assert.True(rig.Screen.Apply(locked.Command!).Success);
        rig.Reload();
        Assert.Equal("960+960:50", rig.Notes());

        var down = RollOperations.Transpose(rig.Screen.Score, rig.Model, [rig.ItemAt(Quarter, 50)], -1, CMajor);
        Assert.True(rig.Screen.Apply(down.Command!).Success);
        rig.Reload();
        Assert.Equal("960+960:48", rig.Notes());
    }

    [Fact]
    public void ScaleLock_TransposingAChordOutOfTheScale_PutsEachNoteOnItsNearestScaleNote()
    {
        var rig = new Rig(CMajorChord);
        var items = rig.AllNotes().Select(note => note.Item).ToList();
        Assert.Equal([48, 52, 55], rig.AllNotes().Select(note => note.Pitch).Order());

        var result = RollOperations.Transpose(rig.Screen.Score, rig.Model, items, 3, CMajor);
        Assert.False(result.IsRefused, result.Refusal);
        Assert.True(rig.Screen.Apply(result.Command!).Success);
        rig.Reload();

        // 51 and 58 sit between two scale notes and go up; 55 +3 = 58.
        Assert.Equal([52, 55, 59], rig.AllNotes().Select(note => note.Pitch).Order());
    }

    [Fact]
    public void Painter_TintsTheScaleRowsPerBarAndNotOnADrumStaff()
    {
        var model = RollModel.Build(TestSongs.FromAlphaTex(KeyChange), 0, 0);
        var score = TestSongs.FromAlphaTex(KeyChange);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo([.. model.NotesInBar(0), .. model.NotesInBar(1)], model.Time);
        var colours = RollColours.Light;
        var scaleView = RollScaleView.Following(score);

        int x0 = (int)view.XOf(model.Time.BarStart(0) + 1440);
        int x1 = (int)view.XOf(model.Time.BarStart(1) + 1440);
        int y = (int)(view.YOf(41) + (view.RowHeight / 2));

        using var tinted = RollPainter.Render(new RollPaintInput(model, view, colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, ScaleView: scaleView));
        Assert.True(Distance(tinted.GetPixel(x0, y), colours.Sheet) > 15, $"F in C major was {tinted.GetPixel(x0, y)}.");
        Assert.True(Distance(tinted.GetPixel(x1, y), colours.Sheet) < Close, $"F in G major was {tinted.GetPixel(x1, y)}.");

        using var plain = RollPainter.Render(new RollPaintInput(model, view, colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None));
        Assert.True(Distance(plain.GetPixel(x0, y), colours.Sheet) < Close);

        using var drums = RollPainter.Render(new RollPaintInput(model, view, colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, true, ScaleView: scaleView));
        Assert.True(Distance(drums.GetPixel(x0, y), colours.Sheet) < Close);
    }

    private static double Distance(SKColor first, SKColor second) =>
        Math.Sqrt(Math.Pow(first.Red - second.Red, 2) + Math.Pow(first.Green - second.Green, 2) + Math.Pow(first.Blue - second.Blue, 2));

    // ----- Chord stamp -----

    [Fact]
    public void Stamp_ChordTypesAreTheChordBuilderListWithMajorFirst()
    {
        Assert.Equal("Major", RollChordStamp.DefaultType.Name);
        Assert.Equal(ChordQualities.All.Select(type => type.Name), RollChordStamp.Types.Select(type => type.Name));
        Assert.Contains(RollChordStamp.Families, family => family.Name == "Sevenths" && family.Types.Any(type => type.Name == "Dominant 7"));
        Assert.Contains(RollChordStamp.Families, family => family.Name == "Power");
    }

    [Fact]
    public void Stamp_PitchesWithInversions()
    {
        Assert.Equal([60, 64, 67], RollChordStamp.Pitches(MiddleC, RollChordStamp.DefaultType, 0, ChordVoicing.Close));
        Assert.Equal([64, 67, 72], RollChordStamp.Pitches(MiddleC, RollChordStamp.DefaultType, 1, ChordVoicing.Close));
        Assert.Equal([67, 72, 76], RollChordStamp.Pitches(MiddleC, RollChordStamp.DefaultType, 2, ChordVoicing.Close));
    }

    [Fact]
    public void Stamp_ClickPlacesAChordAsOneExactUndoStep()
    {
        var rig = new Rig(EmptyPiano, RollTool.Stamp);

        var edit = Assert.IsType<RollEdit>(rig.Click(Quarter, MiddleC));
        EditTestHelper.AssertUndoRestoresBytes(rig.Screen.Score, edit.Command);
        rig.Apply(edit);

        Assert.Equal("960+480:60 960+480:64 960+480:67", rig.Notes());
        Assert.Equal("Stamp chord", edit.Command.Description);
        Assert.True(rig.Screen.Undo().Success);
        rig.Reload();
        Assert.Equal("", rig.Notes());
    }

    [Fact]
    public void Stamp_HoverShowsTheGhostChordEnterPlacesAndEscCancels()
    {
        var rig = new Rig(EmptyPiano, RollTool.Stamp);

        rig.Gestures.Move(rig.X(Quarter), rig.Y(MiddleC), RollModifiers.None);
        Assert.Equal([60, 64, 67], rig.Gestures.Feedback.Ghosts.Select(ghost => ghost.Pitch));
        Assert.All(rig.Gestures.Feedback.Ghosts, ghost => Assert.Equal(Quarter, ghost.Start));
        Assert.StartsWith("C ", rig.Gestures.Feedback.Status);

        rig.Gestures.CancelStamp();
        Assert.Empty(rig.Gestures.Feedback.Ghosts);
        rig.Gestures.Move(rig.X(Quarter) + 20, rig.Y(MiddleC), RollModifiers.None);
        Assert.NotEmpty(rig.Gestures.Feedback.Ghosts);

        var edit = rig.Gestures.PlaceStampAtPointer();
        Assert.NotNull(edit);
        rig.Apply(edit!);
        Assert.Equal(3, rig.AllNotes().Count);
    }

    [Fact]
    public void Stamp_OnADrumStaff_ShowsNothingAndPlacesNothing()
    {
        var rig = new Rig(Drums, RollTool.Stamp);
        rig.Gestures.IsDrumStaff = true;

        rig.Gestures.Move(rig.X(Quarter), rig.Y(MiddleC), RollModifiers.None);

        Assert.Empty(rig.Gestures.Feedback.Ghosts);
        Assert.Equal(RollPointer.Forbidden, rig.Gestures.Feedback.Pointer);
        Assert.Null(rig.Click(Quarter, MiddleC));
        Assert.Null(rig.Gestures.PlaceStampAtPointer());
    }

    [Fact]
    public void Stamp_OnAGuitarTrack_GivesAPlayableVoicingForEveryInversion()
    {
        var rig = new Rig(EmptyGuitar, RollTool.Stamp);
        var staff = rig.Screen.Score.Tracks[0].Staves[0];
        rig.Gestures.StampStaff = staff;
        rig.Gestures.StampVoicing = ChordVoicing.Close;

        foreach (int inversion in new[] { 0, 1, 2 })
        {
            var notes = RollChordStamp.Notes(staff, 48, RollChordStamp.DefaultType, inversion, ChordVoicing.Close);
            Assert.NotNull(notes);
            Assert.Equal(3, notes!.Count);
            Assert.All(notes, note => Assert.NotNull(note.StringNumber));
            Assert.Equal(notes.Count, notes.Select(note => note.StringNumber).Distinct().Count());
            Assert.Equal([0, 4, 7], notes.Select(note => note.Pitch % 12).Distinct().Order());
        }

        rig.Gestures.StampInversion = 1;
        rig.Apply(Assert.IsType<RollEdit>(rig.Click(Quarter, 48)));
        Assert.Equal([0, 4, 7], Rig.PitchClasses(rig.AllNotes()));
        Assert.Equal(3, rig.AllNotes().Count);
        Assert.Equal(4, rig.AllNotes().OrderBy(note => note.Pitch).First().Pitch % 12);
    }

    [Fact]
    public void Stamp_ScaleLock_PutsTheRootOnAScaleNote()
    {
        var rig = new Rig(EmptyPiano, RollTool.Stamp) { Gestures = { ScaleLock = CMajor } };

        rig.Apply(Assert.IsType<RollEdit>(rig.Click(Quarter, MiddleC + 1)));

        Assert.Equal(62, rig.AllNotes().Min(note => note.Pitch));
    }

    [Fact]
    public void BuildChordOn_TwoSelectedNotes_EachBecomesTheRootOfAChordInOneStep()
    {
        var rig = new Rig(TwoNotes);
        var items = rig.AllNotes().Select(note => note.Item).ToList();
        Assert.Equal(2, items.Count);

        var result = RollChordStamp.BuildChordOn(rig.Screen.Score, rig.Model, items, RollChordStamp.DefaultType, voicing: ChordVoicing.Close);
        Assert.False(result.IsRefused, result.Refusal);
        EditTestHelper.AssertUndoRestoresBytes(rig.Screen.Score, result.Command!);
        Assert.True(rig.Screen.Apply(result.Command!).Success);
        rig.Reload();

        var first = rig.AllNotes().Where(note => note.Start == 0).ToList();
        var second = rig.AllNotes().Where(note => note.Start == Quarter).ToList();
        Assert.Equal([0, 4, 7], Rig.PitchClasses(first));
        Assert.Equal([2, 7, 11], Rig.PitchClasses(second));
        Assert.Equal(6, rig.AllNotes().Count);
    }

    [Fact]
    public void BuildChordOn_ADrumTrack_IsRefusedAndNamesTheSkip()
    {
        var rig = new Rig(Drums);
        var items = rig.AllNotes().Select(note => note.Item).ToList();

        var result = RollChordStamp.BuildChordOn(rig.Screen.Score, rig.Model, items, RollChordStamp.DefaultType);

        Assert.True(result.IsRefused);
        Assert.NotEmpty(result.Refusal);
    }

    // ----- Chord names -----

    [Fact]
    public void ChordNames_TriadSeventhInversionAndFlatKey()
    {
        Assert.Equal("C", RollChordNames.NameOf([60, 64, 67], 0));
        Assert.Equal("Cm", RollChordNames.NameOf([60, 63, 67], 0));
        Assert.Equal("C7", RollChordNames.NameOf([60, 64, 67, 70], 0));
        Assert.Equal("Cmaj7", RollChordNames.NameOf([48, 64, 67, 71], 0));
        Assert.Equal("C/E", RollChordNames.NameOf([64, 67, 72], 0));
        Assert.Equal("Bb", RollChordNames.NameOf([58, 62, 65], -2));
        Assert.Equal("A#", RollChordNames.NameOf([58, 62, 65], 0));
        Assert.Equal("", RollChordNames.NameOf([60], 0));
        Assert.Equal("", RollChordNames.NameOf([60, 61, 62, 63], 0));
    }

    [Fact]
    public void ChordNames_OfTheNotesAtATickAndOfASelection()
    {
        var rig = new Rig(CMajorChord);

        Assert.Equal("C", RollChordNames.NameAt(rig.Model, 100, 0));
        Assert.Equal("", RollChordNames.NameAt(rig.Model, 2 * Quarter, 0));
        Assert.Equal("C", RollChordNames.NameOfSelection(rig.Model, rig.AllNotes().Select(note => note.Item), 0));
        Assert.Equal("", RollChordNames.NameOfSelection(rig.Model, rig.AllNotes().Take(1).Select(note => note.Item), 0));
    }

    // ----- Scale lock and a move in time only -----

    // Four bars: with fewer the view zooms in to fill its width, and a quarter is no longer 96 pixels.
    private const string WithACSharp = Header + ":4 3.5 4.5 2.4 r | r r r r | r r r r | r r r r |";
    private const int LowC = 48;

    [Fact]
    public void ScaleLock_ASidewaysDragOfANoteOutsideTheScale_ChangesNoPitch()
    {
        var rig = new Rig(WithACSharp) { Gestures = { ScaleLock = CMajor } };
        rig.Gestures.Selection = new HashSet<SelectedItem>(rig.AllNotes().Select(note => note.Item));

        var edit = Assert.IsType<RollEdit>(rig.Drag(rig.X(Quarter) + 48, rig.Y(LowC + 1), rig.X(Quarter) + 48 + 384, rig.Y(LowC + 1)));
        rig.Apply(edit);

        Assert.Equal("3840+960:48 4800+960:49 5760+960:52", rig.Notes());
    }

    [Fact]
    public void ScaleLock_ADragOfThatNoteOneRowUp_StillSnapsToTheScale()
    {
        var rig = new Rig(WithACSharp) { Gestures = { ScaleLock = CMajor } };

        var edit = Assert.IsType<RollEdit>(rig.Drag(rig.X(Quarter) + 48, rig.Y(LowC + 1), rig.X(Quarter) + 48, rig.Y(LowC + 2)));
        rig.Apply(edit);

        Assert.Equal([LowC, LowC + 2, LowC + 4], rig.AllNotes().Select(note => note.Pitch));
    }

    private static EditorScreen Screen(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static Staff GuitarStaff() => TestSongs.FromAlphaTex(EmptyGuitar).Tracks[0].Staves[0];

    private static ChordQuality TypeNamed(string name) => ChordQualities.Find(name)!;

    private static int[] StampPitches(Staff staff, int root, string type, int inversion = 0, ChordVoicing voicing = ChordVoicing.GuitarShape) =>
        [.. RollChordStamp.Notes(staff, root, TypeNamed(type), inversion, voicing)!.Select(note => note.Pitch)];

    [Theory]
    [InlineData(48, new[] { 48, 52, 55, 60, 64 })]
    [InlineData(40, new[] { 40, 47, 52, 56, 59, 64 })]
    public void Stamp_GuitarShape_WritesTheOpenChordOnTheClickedRoot(int root, int[] expected) =>
        Assert.Equal(expected, StampPitches(GuitarStaff(), root, "Major"));

    [Fact]
    public void Stamp_GuitarShape_OfC7OnC3_KeepsThatCLowest() => Assert.Equal(48, StampPitches(GuitarStaff(), 48, "Dominant 7")[0]);

    [Theory]
    [InlineData(0, 48, 4)]
    [InlineData(1, 52, 4)]
    [InlineData(2, 55, 3)]
    public void Stamp_GuitarShape_HasTheToneOfTheInversionLowest(int inversion, int lowest, int leastNotes)
    {
        var pitches = StampPitches(GuitarStaff(), 48, "Major", inversion);

        Assert.Equal(lowest, pitches[0]);
        Assert.True(pitches.Length >= leastNotes);
    }

    [Fact]
    public void Stamp_GuitarShape_OnAUkulele_IsAShapeOnEveryString_WithTheRootLowest()
    {
        var staff = TestSongs.FromAlphaTex("\\title \"T\" \\tuning A4 E4 C4 G4 . :4 r r r r |").Tracks[0].Staves[0];

        var pitches = StampPitches(staff, 60, "Major");

        Assert.Equal(4, pitches.Length);
        Assert.Equal(60, pitches[0]);
    }

    [Fact]
    public void Stamp_GuitarShape_WithTheBassBelowOnLowE_StillWritesAChord()
    {
        var notes = RollChordStamp.Notes(GuitarStaff(), 40, TypeNamed("Major"), 0, ChordVoicing.GuitarShape, RollStampBass.ChordWithBassBelow);

        Assert.NotNull(notes);
        Assert.Equal([40, 52], notes!.Take(2).Select(note => note.Pitch));
        Assert.True(notes!.Count > 2);
    }

    [Theory]
    [InlineData(75)]
    [InlineData(76)]
    public void Stamp_GuitarShape_OnAHighRootWithoutAShape_GivesTheCloseNotes(int root) =>
        Assert.Equal(StampPitches(GuitarStaff(), root, "Dominant 7", voicing: ChordVoicing.Close), StampPitches(GuitarStaff(), root, "Dominant 7"));

    [Fact]
    public void BuildChordOn_LowE_KeepsThatNoteWithItsMarks()
    {
        var screen = Screen(Header + ":4 0.6{pm} r r r |");
        var model = RollModel.Build(screen.Score, 0, 0);
        var selection = model.NotesInBar(0).Select(note => note.Item).ToList();

        var result = RollChordStamp.BuildChordOn(screen.Score, model, selection, TypeNamed("Major"));
        var applied = screen.Apply(result.Command!);

        Assert.True(applied.Success, applied.Message);
        var lowest = RollModel.Build(screen.Score, 0, 0).NotesInBar(0).MinBy(note => note.Pitch)!;
        Assert.Equal(40, lowest.Pitch);
        Assert.True(lowest.IsPalmMute);
    }
    // ----- Added chord notes sound like the selected note (SS-QB11-C11-C02) -----

    private const string TwoPianoNotes = Header + "\\track \"Keys\" \\instrument piano :4 C4 D4 r r |";

    private static Note ScoreNote(EditorScreen screen, int beat) => screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Notes[0];

    private static List<Note> ScoreNotes(EditorScreen screen, int beat) => [.. screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[beat].Notes];

    private static void BuildMajorOn(EditorScreen screen, int inversion, params long[] starts)
    {
        var model = RollModel.Build(screen.Score, 0, 0);
        var selection = model.NotesInBar(0).Where(note => starts.Contains(note.Start)).Select(note => note.Item).ToList();
        var result = RollChordStamp.BuildChordOn(screen.Score, model, selection, TypeNamed("Major"), inversion);
        var applied = screen.Apply(result.Command!);
        Assert.True(applied.Success, applied.Message);
    }

    private static string Velocities(EditorScreen screen, int beat) => string.Join(" ", ScoreNotes(screen, beat).Select(note => NotePerformances.Get(note)?.Velocity));

    private static EditorScreen LoudThenSoft()
    {
        var screen = Screen(TwoPianoNotes);
        NotePerformances.Set(ScoreNote(screen, 0), new NotePerformance(Velocity: 110));
        NotePerformances.Set(ScoreNote(screen, 1), new NotePerformance(Velocity: 45));
        return screen;
    }

    [Fact]
    public void BuildChordOn_AddedNotes_TakeTheLoudnessOfTheSelectedNote()
    {
        var screen = LoudThenSoft();

        BuildMajorOn(screen, 0, Quarter);

        Assert.Equal("45 45 45", Velocities(screen, 1));
        Assert.Equal("110", Velocities(screen, 0));
    }

    [Fact]
    public void BuildChordOn_BothNotes_EachChordKeepsTheLoudnessOfItsOwnNote()
    {
        var screen = LoudThenSoft();

        BuildMajorOn(screen, 0, 0, Quarter);

        Assert.Equal("110 110 110", Velocities(screen, 0));
        Assert.Equal("45 45 45", Velocities(screen, 1));
    }

    [Fact]
    public void BuildChordOn_WhenTheChordDoesNotHoldTheNotesPitch_EveryNoteStillSoundsLikeIt()
    {
        var screen = LoudThenSoft();

        BuildMajorOn(screen, 1, Quarter);

        Assert.DoesNotContain(ScoreNotes(screen, 1), note => (int)note.RealValue == (int)MiddleC + 2);
        Assert.All(ScoreNotes(screen, 1), note => Assert.Equal(45, NotePerformances.Get(note)?.Velocity));
    }

    [Fact]
    public void BuildChordOn_APalmMutedNote_GivesAPalmMutedChord()
    {
        var screen = Screen(Header + ":4 3.5{pm} r r r |");

        BuildMajorOn(screen, 0, 0);

        Assert.True(ScoreNotes(screen, 0).Count > 1);
        Assert.All(ScoreNotes(screen, 0), note => Assert.True(note.IsPalmMute));
    }

    [Fact]
    public void BuildChordOn_ANoteWithOnlyADynamic_GivesNotesWithoutAnExactVelocity()
    {
        var screen = Screen(TwoPianoNotes);
        // A loudness mark stands on the beat and on its notes.
        ScoreNote(screen, 1).Beat.Dynamics = DynamicValue.FFF;
        ScoreNote(screen, 1).Dynamics = DynamicValue.FFF;

        BuildMajorOn(screen, 0, Quarter);

        Assert.All(ScoreNotes(screen, 1), note => Assert.Equal(DynamicValue.FFF, note.Dynamics));
        Assert.All(ScoreNotes(screen, 1), note => Assert.Null(NotePerformances.Get(note)?.Velocity));
    }

    [Fact]
    public void BuildChordOn_TheAddedNotes_DoNotCopyTheKeyswitch()
    {
        var screen = Screen(TwoPianoNotes);
        NotePerformances.Set(ScoreNote(screen, 1), new NotePerformance(Velocity: 45, Keyswitch: 24));

        BuildMajorOn(screen, 0, Quarter);

        Assert.Equal(1, ScoreNotes(screen, 1).Count(note => NotePerformances.Get(note)?.Keyswitch is not null));
    }

}
