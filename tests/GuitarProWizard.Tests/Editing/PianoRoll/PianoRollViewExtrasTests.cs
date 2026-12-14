using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>FR-A19 (scroll past the song end) and FR-A21 (drawing past the end adds bars, one undo step).</summary>
public class PianoRollViewExtrasTests
{
    private const int Quarter = 960;
    private const int ThreeFourBar = Quarter * 3;
    private const int Pitch = 60;
    private const string Header = "\\title \"T\" . ";
    private const string ThreeBars = Header + "\\ts 3 4 :4 r 3.5 r | r r r | r r r |";
    private const string TwoTracks = Header + "\\ts 3 4 \\track \"A\" :4 r 3.5 r | r r r | \\track \"B\" :4 r r r | r r r |";

    /// <summary>A screen, the roll model of its first staff, a viewport of 96 pixels per quarter note and the gesture machine (Pencil, eighth grid).</summary>
    private sealed class Rig
    {
        public Rig(string alphaTex)
        {
            Screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));
            Model = RollModel.Build(Screen.Score, 0, 0);
            View = new RollViewport { Width = 900, Height = 400 };
            View.SetSong(Model.Time);
            View.BeatWidth = 96;
            View.TopPitch = 70;
            Gestures = new RollGestures(Model, View) { Tool = RollTool.Pencil, GridStepTicks = 480, PencilTicks = Quarter };
        }

        public EditorScreen Screen { get; }

        public RollModel Model { get; }

        public RollViewport View { get; }

        public RollGestures Gestures { get; }

        public double X(long tick) => View.XOf(tick) + 1;

        public double Y(int pitch) => View.YOf(pitch) + (View.RowHeight / 2);

        /// <summary>Scrolls so the tick is in view, as the user does to draw there (at most to just before the song end).</summary>
        private void ShowTick(long tick) => View.ScrollTick = Math.Min(Model.Time.SongEnd - ThreeFourBar, Math.Max(0, tick - Quarter));

        public RollAction? Click(long tick)
        {
            ShowTick(tick);
            Gestures.Press(X(tick), Y(Pitch), RollButton.Left, RollModifiers.None, 1);
            Gestures.Release(X(tick), Y(Pitch));
            return Gestures.Finished;
        }

        public RollAction? Drag(long fromTick, long toTick)
        {
            ShowTick(fromTick);
            Gestures.Press(X(fromTick), Y(Pitch), RollButton.Left, RollModifiers.None, 1);
            Gestures.Move((X(fromTick) + X(toTick)) / 2, Y(Pitch), RollModifiers.None);
            Gestures.Move(X(toTick), Y(Pitch), RollModifiers.None);
            Gestures.Release(X(toTick), Y(Pitch));
            return Gestures.Finished;
        }
    }

    /// <summary>The whole song as text: per track and bar the time signature and every beat with its length and notes, so two states can be compared.</summary>
    private static string Describe(AlphaTab.Model.Score score)
    {
        var lines = new List<string>();
        foreach (var track in score.Tracks)
        {
            foreach (var bar in track.Staves.SelectMany(staff => staff.Bars))
            {
                var master = bar.MasterBar;
                var beats = bar.Voices.SelectMany(voice => voice.Beats.Select(beat =>
                    $"{(int)beat.DisplayDuration}:{string.Join(",", beat.Notes.Select(note => (int)note.RealValue))}"));
                lines.Add($"{track.Index}/{bar.Index} {master.TimeSignatureNumerator}/{master.TimeSignatureDenominator} {string.Join(" ", beats)}");
            }
        }

        return string.Join("\n", lines);
    }

    private static string NotesOf(AlphaTab.Model.Score score) =>
        string.Join(" ", RollModel.Build(score, 0, 0) is { } model
            ? Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar).Where(note => !note.IsFaint).Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}")
            : []);

    [Fact]
    public void Scroll_GoesTwoLastBarsPastTheSongEnd_AndNoFurther()
    {
        var rig = new Rig(ThreeBars);
        long songEnd = 3 * ThreeFourBar;
        long visibleTicks = (long)Math.Ceiling(rig.View.GridWidth / rig.View.PixelsPerTick);

        rig.View.ScrollTick = long.MaxValue / 4;

        Assert.Equal(songEnd + (RollViewport.BarsOfRoomAfterSong * ThreeFourBar) - visibleTicks, rig.View.ScrollTick);
        Assert.True(rig.View.VisibleTicks.To > songEnd, "the bars after the song end are in view");
    }

    [Fact]
    public void Scroll_PastTheEnd_ComesBackWhenTheSongGrows()
    {
        var rig = new Rig(ThreeBars);
        rig.View.ScrollTick = long.MaxValue / 4;
        long limitBefore = rig.View.ScrollTick;

        var edit = Assert.IsType<RollEdit>(rig.Click(3 * ThreeFourBar + Quarter));
        Assert.True(rig.Screen.Apply(edit.Command).Success);
        rig.View.SetSong(RollTimeMap.From(rig.Screen.Score));
        rig.View.ScrollTick = long.MaxValue / 4;

        Assert.Equal(limitBefore + ThreeFourBar, rig.View.ScrollTick);
    }

    [Fact]
    public void Draw_AfterTheLastBar_AddsTheBarsTheNoteNeeds_AndOneUndoRestoresTheSong()
    {
        var rig = new Rig(ThreeBars);
        string before = Describe(rig.Screen.Score);
        long notePlace = (3 * ThreeFourBar) + Quarter;

        var edit = Assert.IsType<RollEdit>(rig.Click(notePlace));
        var result = rig.Screen.Apply(edit.Command);

        Assert.True(result.Success, result.Message);
        Assert.Equal(4, rig.Screen.Score.MasterBars.Count);
        Assert.Equal(3, rig.Screen.Score.MasterBars[3].TimeSignatureNumerator);
        Assert.Equal(4, rig.Screen.Score.MasterBars[3].TimeSignatureDenominator);
        Assert.Contains($"{notePlace}+{Quarter / 2}:{Pitch}", NotesOf(rig.Screen.Score));

        Assert.True(rig.Screen.Undo().Success);
        Assert.Equal(3, rig.Screen.Score.MasterBars.Count);
        Assert.Equal(before, Describe(rig.Screen.Score));
    }

    [Fact]
    public void Draw_AfterTheLastBar_IsOneUndoStep_AndRedoDoesItAgain()
    {
        var rig = new Rig(ThreeBars);
        string before = Describe(rig.Screen.Score);

        var edit = Assert.IsType<RollEdit>(rig.Click((3 * ThreeFourBar) + Quarter));
        Assert.True(rig.Screen.Apply(edit.Command).Success);
        string after = Describe(rig.Screen.Score);

        Assert.True(rig.Screen.Undo().Success);
        Assert.Equal(before, Describe(rig.Screen.Score));
        Assert.True(rig.Screen.Redo().Success);
        Assert.Equal(after, Describe(rig.Screen.Score));
        Assert.True(rig.Screen.Undo().Success);
        Assert.Equal(before, Describe(rig.Screen.Score));
    }

    [Fact]
    public void Draw_ALongNoteTwoBarsPastTheEnd_AddsTwoBars_InEveryTrack()
    {
        var rig = new Rig(TwoTracks);
        string before = Describe(rig.Screen.Score);
        long songEnd = 2 * ThreeFourBar;

        var edit = Assert.IsType<RollEdit>(rig.Drag(songEnd + Quarter, songEnd + ThreeFourBar + (2 * Quarter)));
        Assert.True(rig.Screen.Apply(edit.Command).Success);

        Assert.Equal(4, rig.Screen.Score.MasterBars.Count);
        Assert.All(rig.Screen.Score.Tracks, track => Assert.Equal(4, track.Staves[0].Bars.Count));

        Assert.True(rig.Screen.Undo().Success);
        Assert.Equal(before, Describe(rig.Screen.Score));
    }

    [Fact]
    public void Draw_InsideTheSong_AddsNoBars()
    {
        var rig = new Rig(ThreeBars);

        var edit = Assert.IsType<RollEdit>(rig.Click(ThreeFourBar + Quarter));
        Assert.True(rig.Screen.Apply(edit.Command).Success);

        Assert.Equal(3, rig.Screen.Score.MasterBars.Count);
    }
}
