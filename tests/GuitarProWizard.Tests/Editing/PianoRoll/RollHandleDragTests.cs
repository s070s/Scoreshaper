using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A handle of the selection box and an arrow of the time selection go as far as the mouse has moved since the press (R5-U09-001).</summary>
public class RollHandleDragTests
{
    private const int Quarter = 960;
    private const int Eighth = 480;
    private const double OffEdge = 3;

    private const string Notes = "\\title \"T\" . :4 0.6 4.6 7.6 r | r r r r |";
    private const string Keys = "\\title \"T\" . \\track \"Keys\" \\instrument 0 :4 c4 e4 g4 r | r r r r |";

    private sealed class Rig
    {
        public Rig(string alphaTex = Notes, RollFold? fold = null)
        {
            var model = RollModel.Build(TestSongs.FromAlphaTex(alphaTex), 0, 0);
            Time = model.Time;
            var notes = model.NotesIn(0, Time.SongEnd, 0, 127).ToList();
            View = new RollViewport { Width = 848, Height = 424 };
            View.FitTo(notes, Time);
            View.FoldTo(fold);
            Box = RollNoteBox.Of(notes)!;
        }

        public RollViewport View { get; }

        public RollTimeMap Time { get; }

        public RollNoteBox Box { get; }

        public (double X, double Y) Centre(RollBoxHandle handle, RollNoteBox box) =>
            RollSelectionExtras.HandleCentre(RollSelectionExtras.AreaOf(View, box), handle);

        /// <summary>The box after a press beside the handle and a move of the mouse.</summary>
        public RollNoteBox Drag(RollBoxHandle handle, double offsetY, double moveX, double moveY, RollNoteBox? from = null)
        {
            var box = from ?? Box;
            var (x, y) = Centre(handle, box);
            var press = RollHandlePress.At(View, x, y + offsetY);
            return RollSelectionExtras.BoxAfterDrag(View, box, handle, press, x + moveX, y + offsetY + moveY, Time, Eighth);
        }
    }

    [Theory]
    [InlineData(-OffEdge)]
    [InlineData(OffEdge)]
    public void APressBesideAHandle_AndAMoveOfOnePixel_ChangeNothing(double offsetY)
    {
        var rig = new Rig();

        foreach (var handle in Enum.GetValues<RollBoxHandle>())
        {
            Assert.Equal(rig.Box, rig.Drag(handle, offsetY, 1, 0));
            Assert.Equal(rig.Box, rig.Drag(handle, offsetY, 0, 1));
            Assert.Equal(rig.Box, rig.Drag(handle, offsetY, 0, -1));
        }
    }

    [Fact]
    public void ACornerTakenInItsOuterHalf_AndDraggedSideways_KeepsBothPitches()
    {
        var rig = new Rig();

        var box = rig.Drag(RollBoxHandle.BottomRight, OffEdge, rig.View.BeatWidth, 0);

        Assert.Equal(rig.Box with { EndTick = rig.Box.EndTick + Quarter }, box);
    }

    [Fact]
    public void ADragOfOneRow_ChangesThePitchByOne()
    {
        var rig = new Rig();

        var higher = rig.Drag(RollBoxHandle.Top, -OffEdge, 0, -rig.View.RowHeight);
        var lower = rig.Drag(RollBoxHandle.Bottom, OffEdge, 0, rig.View.RowHeight);

        Assert.Equal(rig.Box with { HighPitch = rig.Box.HighPitch + 1 }, higher);
        Assert.Equal(rig.Box with { LowPitch = rig.Box.LowPitch - 1 }, lower);
    }

    [Fact]
    public void ABoxThatEndsOnATriplet_KeepsItsEnd_WhenOnlyItsTopIsDragged()
    {
        var rig = new Rig();
        var offTheGrid = rig.Box with { EndTick = 640 };

        var box = rig.Drag(RollBoxHandle.TopRight, -OffEdge, 5, -rig.View.RowHeight, offTheGrid);

        Assert.Equal(offTheGrid with { HighPitch = offTheGrid.HighPitch + 1 }, box);
    }

    [Fact]
    public void WithFoldOn_ARowIsTheNextNoteOfTheScale_AndASmallMoveChangesNothing()
    {
        var rig = new Rig(Keys, RollFold.Of(RollScale.MajorOn(0)));

        Assert.Equal(rig.Box, rig.Drag(RollBoxHandle.BottomRight, OffEdge, 1, 1));
        Assert.Equal(rig.Box with { HighPitch = 69 }, rig.Drag(RollBoxHandle.Top, -OffEdge, 0, -rig.View.RowHeight));
    }

    [Fact]
    public void AnArrowOfTheTimeSelection_GoesAsFarAsTheMouseHasMoved()
    {
        var rig = new Rig();
        var selection = new RollTimeRange(0, 2 * Quarter);
        var area = RollSelectionExtras.TimeHandleArea(rig.View, selection, RollTimeHandle.End);
        var press = RollHandlePress.At(rig.View, area.Right - 1, area.MiddleY);
        RollTimeRange After(double moveX) =>
            RollSelectionExtras.TimeAfterDrag(rig.View, selection, RollTimeHandle.End, press, area.Right - 1 + moveX, area.MiddleY, rig.Time, Eighth);

        Assert.Equal(selection, After(1));
        Assert.Equal(selection with { End = 3 * Quarter }, After(rig.View.BeatWidth));
    }
}
