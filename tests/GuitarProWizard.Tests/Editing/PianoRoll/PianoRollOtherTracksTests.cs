using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// The other tracks in the roll: faint notes (FR-A29), a colour per track (FR-A30), section names on the ruler (FR-A33), a click on a faint note
/// (FR-S06 hit test), and drum hits drawn after the song end adding bars (FR-A21 for drums).
/// </summary>
public class PianoRollOtherTracksTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const int BarTicks = 4 * Quarter;
    private const int Kick = 36;
    private const int FaintTrack = 1;
    private const int PitchOfNewNote = 64;
    private const double SheetDistance = 60;

    private const string Header = "\\title \"T\" . ";
    private const string ThreePitched =
        Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | r r r r | \\track \"B\" :4 5.1 7.1 8.1 5.1 | r r r r | \\track \"C\" :4 0.5 2.5 3.5 0.5 | r r r r |";
    private const string PitchedAndDrums =
        Header + "\\track \"A\" :4 0.6 2.6 3.6 0.6 | r r r r | \\track \"D\" \\instrument percussion :4 36 38 42 49 | r r r r | \\track \"E\" \\instrument percussion :4 38 38 r r | r r r r |";
    private const string TwoDrumBars = Header + "\\track \"Drums\" \\instrument percussion :4 36 38 42 49 | r r r r |";
    private const string Sections = Header + "\\track \"A\" \\section \"Intro\" :4 r r r r | r r r r | \\section \"Verse\" r r r r | r r r r |";

    private static readonly RollColours Light = RollColours.Light;

    private static EditorScreen Open(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static RollOtherTracks OthersOf(EditorScreen screen, int activeTrack, IReadOnlyList<int>? shown = null)
    {
        var others = new RollOtherTracks();
        others.Refresh(screen.Score, shown ?? screen.ShownTracks, activeTrack, 0, new RollRefresh(RollRefreshKind.Whole, []));
        return others;
    }

    private static List<RollNote> AllNotes(RollModel model) => [.. Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar)];

    private static double Distance(SKColor first, SKColor second) =>
        Math.Sqrt(Math.Pow(first.Red - second.Red, 2) + Math.Pow(first.Green - second.Green, 2) + Math.Pow(first.Blue - second.Blue, 2));

    private static string Describe(AlphaTab.Model.Score score)
    {
        var lines = new List<string>();
        foreach (var track in score.Tracks)
        {
            foreach (var bar in track.Staves.SelectMany(staff => staff.Bars))
            {
                var beats = bar.Voices.SelectMany(voice => voice.Beats.Select(beat =>
                    $"{(int)beat.DisplayDuration}:{string.Join(",", beat.Notes.Select(note => (int)note.RealValue))}"));
                lines.Add($"{track.Index}/{bar.Index} {string.Join(" ", beats)}");
            }
        }

        return string.Join("\n", lines);
    }

    // ----- Which notes are faint (FR-A29, BR-GA30) -----

    [Fact]
    public void OtherTracks_OfAPitchedRoll_AreTheOtherVisiblePitchedTracks_AllFaint()
    {
        var screen = Open(ThreePitched);

        var others = OthersOf(screen, 0);

        Assert.Equal([1, 2], others.Models.Select(model => model.TrackIndex));
        var notes = others.Models.SelectMany(AllNotes).ToList();
        Assert.Equal(8, notes.Count);
        Assert.All(notes, note => Assert.True(note.IsFaint));
        Assert.DoesNotContain(notes, note => note.Position.Track == 0);
    }

    [Fact]
    public void OtherTracks_OfAPitchedRoll_LeaveOutDrumTracks()
    {
        var screen = Open(PitchedAndDrums);

        Assert.Empty(OthersOf(screen, 0).Models);
    }

    [Fact]
    public void OtherTracks_OfADrumRoll_AreOnlyTheOtherDrumTracks()
    {
        var screen = Open(PitchedAndDrums);

        var others = OthersOf(screen, 1);

        Assert.Equal([2], others.Models.Select(model => model.TrackIndex));
    }

    [Fact]
    public void OtherTracks_NeverShowHiddenTracks()
    {
        var screen = Open(ThreePitched);

        var others = OthersOf(screen, 0, shown: [0, 2]);

        Assert.Equal([2], others.Models.Select(model => model.TrackIndex));
    }

    [Fact]
    public void OtherTracks_WithNoActiveStaff_AreEmpty()
    {
        var screen = Open(ThreePitched);

        Assert.Empty(OthersOf(screen, activeTrack: 7).Models);
    }

    [Fact]
    public void Sync_OtherTracks_FollowAnEditOfAnotherTrack_TheActiveTrackSwitch_AndAHiddenTrack()
    {
        var screen = Open(ThreePitched);
        using var sync = new RollSync(screen);
        int versionBefore = sync.OtherTracks.Version;
        int notesBefore = sync.OtherTracks.Models.Single(model => model.TrackIndex == FaintTrack).NoteCount;

        var edit = new RollChangeCommand(FaintTrack, 0, 0, [], [new RollNoteChange(Quarter * 5, Quarter, Quarter, PitchOfNewNote)], "Add note");
        Assert.True(sync.Run(() => screen.Apply(edit)).Success);

        Assert.True(sync.OtherTracks.Version > versionBefore);
        Assert.Equal(notesBefore + 1, sync.OtherTracks.Models.Single(model => model.TrackIndex == FaintTrack).NoteCount);

        screen.ActiveTrack = FaintTrack;
        Assert.Equal([0, 2], sync.OtherTracks.Models.Select(model => model.TrackIndex));

        screen.SetTracks([FaintTrack, 2]);
        Assert.Equal([2], sync.OtherTracks.Models.Select(model => model.TrackIndex));
    }

    // ----- A colour per track (FR-A30) -----

    [Fact]
    public void TrackColours_AreStable_AndDifferForTheFirstTracks()
    {
        var colours = Enumerable.Range(0, RollTrackColours.Count).Select(track => RollTrackColours.Of(track, Light)).ToList();

        Assert.Equal(RollTrackColours.Count, colours.Distinct().Count());
        Assert.Equal(colours, Enumerable.Range(0, RollTrackColours.Count).Select(track => RollTrackColours.Of(track, Light)));
        Assert.Equal(RollTrackColours.Of(0, Light), RollTrackColours.Of(RollTrackColours.Count, Light));
    }

    [Fact]
    public void TrackColours_StayApartFromTheSheet_OnLightDarkAndPlainBlackAndWhiteSheets()
    {
        var sheets = new[] { RollColours.Light, RollColours.Dark, RollColours.Light with { Sheet = SKColors.White }, RollColours.Dark with { Sheet = SKColors.Black } };

        foreach (var theme in sheets)
        {
            for (int track = 0; track < RollTrackColours.Count; track++)
            {
                var colour = RollTrackColours.Of(track, theme);
                Assert.True(Distance(colour, theme.Sheet) > SheetDistance * 2, $"Track {track} on sheet {theme.Sheet}: {colour}.");
                Assert.NotEqual(theme.Note, colour);
                Assert.NotEqual(theme.Selected, colour);
                Assert.NotEqual(theme.OutOfRange, colour);
            }
        }
    }

    [Fact]
    public void TrackColours_OnDarkSheets_DifferFromThoseOnLightSheets()
    {
        Assert.NotEqual(RollTrackColours.Of(0, RollColours.Light), RollTrackColours.Of(0, RollColours.Dark));
    }

    // ----- The painted faint notes (FR-A29, FR-A30) -----

    private static (RollModel Model, RollOtherTracks Others, RollViewport View) PaintRig(string alphaTex)
    {
        var screen = Open(alphaTex);
        var model = RollModel.Build(screen.Score, 0, 0);
        var others = OthersOf(screen, 0);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo([.. AllNotes(model), .. others.NotesIn(0, model.Time.SongEnd, 0, 127)], model.Time);
        return (model, others, view);
    }

    private static RollPaintInput InputOf(RollModel model, RollViewport view, RollOtherTracks? others, RollRulerMarks? marks = null) =>
        new(model, view, Light, new HashSet<SelectedItem>(), 0, marks ?? RollRulerMarks.None, OtherTracks: others);

    private static SKColor MiddleOf(SKBitmap bitmap, RollViewport view, RollNote note) =>
        bitmap.GetPixel((int)(view.XOf(note.Start) + (note.SoundTicks * view.PixelsPerTick * 0.5)), (int)(view.YOf(note.Pitch) + (view.RowHeight / 2)));

    [Fact]
    public void Paint_FaintNotesOfOtherTracks_TakeTheirTracksColour_AndTheEditedNotesStayOnTop()
    {
        var (model, others, view) = PaintRig(ThreePitched);
        using var plain = RollPainter.Render(InputOf(model, view, null));
        using var withOthers = RollPainter.Render(InputOf(model, view, others));

        foreach (int track in new[] { 1, 2 })
        {
            var note = others.Models.Single(other => other.TrackIndex == track).NotesInBar(0)[1];
            var colour = RollTrackColours.Of(track, Light);
            var before = MiddleOf(plain, view, note);
            var after = MiddleOf(withOthers, view, note);
            Assert.True(Distance(after, colour) < Distance(before, colour) - 20, $"Track {track}: {before} became {after}, track colour {colour}.");
        }

        var edited = model.NotesInBar(0)[1];
        Assert.Equal(MiddleOf(plain, view, edited), MiddleOf(withOthers, view, edited));
    }

    [Fact]
    public void Paint_TwoOtherTracks_HaveDifferentFaintColours()
    {
        var (model, others, view) = PaintRig(ThreePitched);
        using var bitmap = RollPainter.Render(InputOf(model, view, others));

        var first = MiddleOf(bitmap, view, others.Models[0].NotesInBar(0)[1]);
        var second = MiddleOf(bitmap, view, others.Models[1].NotesInBar(0)[1]);

        Assert.True(Distance(first, second) > 10, $"Both faint notes look the same: {first} and {second}.");
    }

    // ----- Section names (FR-A33) -----

    [Fact]
    public void RulerMarks_FindTheSectionNamesAtTheirBars()
    {
        var marks = RollRulerMarks.From(TestSongs.FromAlphaTex(Sections));

        Assert.Equal([(0, "Intro"), (2, "Verse")], marks.Sections);
        Assert.Empty(RollRulerMarks.From(TestSongs.FromAlphaTex(ThreePitched)).Sections);
    }

    [Fact]
    public void Paint_SectionNames_ShowInTheStripAboveTheBarNumbers()
    {
        var (model, others, view) = PaintRig(ThreePitched);
        var marks = RollRulerMarks.From(TestSongs.FromAlphaTex(Sections));
        using var without = RollPainter.Render(InputOf(model, view, others));
        using var with = RollPainter.Render(InputOf(model, view, others, marks));

        int InkIn(SKBitmap bitmap) => Enumerable.Range(0, (int)RollViewport.SectionRowHeight - 2)
            .Sum(y => Enumerable.Range((int)RollViewport.KeyColumnWidth + 1, 40).Count(x => Distance(bitmap.GetPixel(x, y), Light.Ruler) > 100));

        Assert.Equal(0, InkIn(without));
        Assert.True(InkIn(with) > 5, "The section name is missing above the ruler.");
    }

    // ----- Click on a faint note (FR-S06) -----

    [Fact]
    public void HitTest_OnAFaintNote_GivesItsTrack_AndNothingOnTheEditedNoteOrEmptySpace()
    {
        var (model, others, view) = PaintRig(ThreePitched);
        var faint = others.Models.Single(other => other.TrackIndex == 2).NotesInBar(0)[1];
        double x = view.XOf(faint.Start) + 2;
        double y = view.YOf(faint.Pitch) + (view.RowHeight / 2);

        Assert.Equal(2, RollHitTest.OtherTrackNoteAt(model, others, view, x, y)?.Position.Track);

        var edited = model.NotesInBar(0)[1];
        double editedX = view.XOf(edited.Start) + 2;
        double editedY = view.YOf(edited.Pitch) + (view.RowHeight / 2);
        Assert.Null(RollHitTest.OtherTrackNoteAt(model, others, view, editedX, editedY));
        Assert.Null(RollHitTest.OtherTrackNoteAt(model, others, view, view.XOf(faint.Start) + 2, view.YOf(faint.Pitch + 7)));
        Assert.Null(RollHitTest.OtherTrackNoteAt(model, others, view, 5, y));
        Assert.Null(RollHitTest.OtherTrackNoteAt(model, others, view, x, 3));
    }

    [Fact]
    public void HitTest_OnAFaintNoteOfTheSamePitchAsTheEditedOne_PrefersTheEditedNote()
    {
        var screen = Open(Header + "\\track \"A\" :4 0.6 r r r | \\track \"B\" :4 0.6 r r r |");
        var model = RollModel.Build(screen.Score, 0, 0);
        var others = OthersOf(screen, 0);
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo(AllNotes(model), model.Time);
        var note = model.NotesInBar(0)[0];

        Assert.Null(RollHitTest.OtherTrackNoteAt(model, others, view, view.XOf(note.Start) + 2, view.YOf(note.Pitch) + (view.RowHeight / 2)));
    }

    // ----- Drum hits after the song end (FR-A21 for drums) -----

    private sealed class DrumRig
    {
        public DrumRig(string alphaTex)
        {
            Screen = Open(alphaTex);
            var model = RollModel.Build(Screen.Score, 0, 0);
            View = new RollViewport { Width = 900, Height = 400 };
            View.SetSong(model.Time);
            View.DrumRows = RollDrumRows.Build(Screen.Score.Tracks[0].Staves[0], model);
            View.BeatWidth = 96;
            View.RowHeight = 14;
            Model = model;
            SongEnd = model.Time.SongEnd;
            Gestures = new RollGestures(model, View) { Tool = RollTool.Pencil, GridStepTicks = Eighth, PencilTicks = Quarter, IsDrumStaff = true };
        }

        public EditorScreen Screen { get; }

        public RollModel Model { get; }

        public RollViewport View { get; }

        public RollGestures Gestures { get; }

        public long SongEnd { get; }

        public double X(long tick) => View.XOf(tick) + 1;

        public double Y(int sound) => View.YOf(sound) + (View.RowHeight / 2);

        /// <summary>Scrolls so the song end and the two bars after it are in view, as the user does to draw there.</summary>
        public void ShowEnd() => View.ScrollTick = SongEnd - BarTicks;

        public RollAction? Drag(long fromTick, long toTick, int sound)
        {
            Gestures.Press(X(fromTick), Y(sound), RollButton.Left, RollModifiers.None, 1);
            Gestures.Move((X(fromTick) + X(toTick)) / 2, Y(sound), RollModifiers.None);
            Gestures.Move(X(toTick), Y(sound), RollModifiers.None);
            Gestures.Release(X(toTick), Y(sound));
            return Gestures.Finished;
        }
    }

    [Fact]
    public void DrumClick_AfterTheLastBar_AddsABarAndTheHit_AndOneUndoRestoresTheSong()
    {
        var rig = new DrumRig(TwoDrumBars);
        rig.ShowEnd();
        string before = Describe(rig.Screen.Score);
        long hitPlace = rig.SongEnd + Quarter;

        rig.Gestures.Press(rig.X(hitPlace), rig.Y(Kick), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Release(rig.X(hitPlace), rig.Y(Kick));
        var edit = Assert.IsType<RollEdit>(rig.Gestures.Finished);
        var result = rig.Screen.Apply(edit.Command);

        Assert.True(result.Success, result.Message);
        Assert.Equal(3, rig.Screen.Score.MasterBars.Count);
        var hits = RollModel.Build(rig.Screen.Score, 0, 0).NotesIn(rig.SongEnd, rig.SongEnd + BarTicks, Kick, Kick).ToList();
        Assert.Equal([hitPlace], hits.Select(hit => hit.Start));

        Assert.True(rig.Screen.Undo().Success);
        Assert.Equal(2, rig.Screen.Score.MasterBars.Count);
        Assert.Equal(before, Describe(rig.Screen.Score));
    }

    [Fact]
    public void DrumPaint_AlongARowAcrossTheSongEnd_AddsBars_InOneUndoStep()
    {
        var rig = new DrumRig(TwoDrumBars);
        rig.ShowEnd();
        string before = Describe(rig.Screen.Score);
        long from = rig.SongEnd - Quarter;
        long to = rig.SongEnd + Quarter;

        var edit = Assert.IsType<RollEdit>(rig.Drag(from, to, Kick));
        Assert.True(rig.Screen.Apply(edit.Command).Success);

        Assert.Equal(3, rig.Screen.Score.MasterBars.Count);
        var starts = RollModel.Build(rig.Screen.Score, 0, 0).NotesIn(from, to + 1, Kick, Kick).Select(hit => hit.Start).Where(start => start >= from).ToList();
        Assert.Contains(rig.SongEnd + Quarter, starts);
        Assert.Contains(rig.SongEnd, starts);

        Assert.True(rig.Screen.Undo().Success);
        Assert.Equal(before, Describe(rig.Screen.Score));
    }

    [Fact]
    public void DrumClick_InsideTheSong_AddsNoBars()
    {
        var rig = new DrumRig(TwoDrumBars);
        long hitPlace = BarTicks + Quarter;

        rig.Gestures.Press(rig.X(hitPlace), rig.Y(Kick), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Release(rig.X(hitPlace), rig.Y(Kick));
        var edit = Assert.IsType<RollEdit>(rig.Gestures.Finished);
        Assert.True(rig.Screen.Apply(edit.Command).Success);

        Assert.Equal(2, rig.Screen.Score.MasterBars.Count);
    }
}
