using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using SkiaSharp;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>The selection extras of the roll (SS-PR-S2-04): time selection handles (FR-D08), the selection box (FR-D10), the repeat button (FR-D11), double-click on a key (FR-D17) and on a bar (FR-D18).</summary>
public class PianoRollSelectionExtrasTests
{
    private const int Quarter = 960;
    private const int BarTicks = 3840;
    private const int Eighth = 480;
    private const double Close = 8;
    private const double RulerRowMiddle = RollViewport.SectionRowHeight + 6;

    private const string TwoNotes = ":4 0.6 2.6 r r | r r r r | r r r r | r r r r |";
    private const string ShiftedNotes = ":4 r 0.6 2.6 r | r r r r | r r r r | r r r r |";

    private static EditorScreen Open(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . " + alphaTex), "", SongPlace.New, [], []));

    private static RollModel ModelOf(Score score) => RollModel.Build(score, 0, 0);

    private static List<RollNote> Sorted(RollModel model) =>
        [.. model.NotesIn(0, model.Time.SongEnd + 1, 0, 127).OrderBy(note => note.Start).ThenBy(note => note.Pitch).ThenBy(note => note.NoteKey)];

    /// <summary>Every note as "start+soundLength:pitch", in time order, so a test checks note by note.</summary>
    private static string Text(Score score) => string.Join(" ", Sorted(ModelOf(score)).Select(note => $"{note.Start}+{note.SoundTicks}:{note.Pitch}"));

    private static List<SelectedItem> PickAll(Score score) => [.. Sorted(ModelOf(score)).Select(note => note.Item)];

    private static void AssertDone(EditorScreen screen, RollOperationResult result)
    {
        Assert.False(result.IsRefused, result.Refusal);
        var applied = screen.Apply(result.Command!);
        Assert.True(applied.Success, applied.Message);
    }

    private static RollViewport ViewOf(RollModel model)
    {
        var view = new RollViewport { Width = 848, Height = 424 };
        view.FitTo(Sorted(model), model.Time);
        return view;
    }

    private static RollViewport RulerView(RollTimeMap time)
    {
        var view = new RollViewport { Width = RollViewport.KeyColumnWidth + 960, Height = 400, BeatWidth = 60 };
        view.SetSong(time);
        return view;
    }

    // ----- FR-D08: time selection handles -----

    [Fact]
    public void TimeHandleAt_FindsTheArrowAtEachEndAndTheClearX()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(TwoNotes));
        var view = RulerView(time);
        var selection = new RollTimeRange(Quarter, 3 * Quarter);

        Assert.Equal(RollTimeHandle.Start, RollSelectionExtras.TimeHandleAt(view, selection, view.XOf(Quarter) - 4, RulerRowMiddle));
        Assert.Equal(RollTimeHandle.End, RollSelectionExtras.TimeHandleAt(view, selection, view.XOf(3 * Quarter) + 4, RulerRowMiddle));
        var clear = RollSelectionExtras.TimeHandleArea(view, selection, RollTimeHandle.Clear);
        Assert.Equal(RollTimeHandle.Clear, RollSelectionExtras.TimeHandleAt(view, selection, clear.MiddleX, RulerRowMiddle));
    }

    [Fact]
    public void TimeHandleAt_InsideTheSelectionOrWithoutOne_IsNone()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(TwoNotes));
        var view = RulerView(time);
        var selection = new RollTimeRange(Quarter, 3 * Quarter);

        Assert.Equal(RollTimeHandle.None, RollSelectionExtras.TimeHandleAt(view, selection, view.XOf(2 * Quarter), RulerRowMiddle));
        Assert.Equal(RollTimeHandle.None, RollSelectionExtras.TimeHandleAt(view, selection, view.XOf(Quarter) - 4, RollViewport.SectionRowHeight - 2));
        Assert.Equal(RollTimeHandle.None, RollSelectionExtras.TimeHandleAt(view, null, view.XOf(Quarter) - 4, RulerRowMiddle));
    }

    [Fact]
    public void TimeHandleAt_ASelectionDraggedBackwards_HasTheSameArrows()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(TwoNotes));
        var view = RulerView(time);

        var handle = RollSelectionExtras.TimeHandleAt(view, new RollTimeRange(3 * Quarter, Quarter), view.XOf(Quarter) - 4, RulerRowMiddle);

        Assert.Equal(RollTimeHandle.Start, handle);
    }

    [Fact]
    public void ResizeTime_EachArrowMovesItsOwnEnd_SnappedToTheGrid()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(TwoNotes));
        var selection = new RollTimeRange(Quarter, 3 * Quarter);

        var start = RollSelectionExtras.ResizeTime(selection, RollTimeHandle.Start, 100, time, Quarter, snaps: true);
        var end = RollSelectionExtras.ResizeTime(selection, RollTimeHandle.End, 3 * Quarter + 600, time, Quarter, snaps: true);
        var free = RollSelectionExtras.ResizeTime(selection, RollTimeHandle.End, 3 * Quarter + 600, time, Quarter, snaps: false);

        Assert.Equal(new RollTimeRange(0, 3 * Quarter), start);
        Assert.Equal(new RollTimeRange(Quarter, 4 * Quarter), end);
        Assert.Equal(new RollTimeRange(Quarter, 3 * Quarter + 600), free);
    }

    [Fact]
    public void ResizeTime_PastTheOtherEndOrTheSong_IsHeldBack()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(TwoNotes));
        var selection = new RollTimeRange(Quarter, 3 * Quarter);

        var pastEnd = RollSelectionExtras.ResizeTime(selection, RollTimeHandle.Start, 5 * Quarter, time, Quarter, snaps: true);
        var pastSong = RollSelectionExtras.ResizeTime(selection, RollTimeHandle.End, 100 * BarTicks, time, Quarter, snaps: true);

        Assert.Equal(selection, pastEnd);
        Assert.Equal(new RollTimeRange(Quarter, time.SongEnd), pastSong);
    }

    // ----- FR-D10: the selection box and its handles -----

    [Fact]
    public void Chrome_HasHandlesFromTwoNotes_AndNoneOnADrumStaffOrWithoutNotes()
    {
        var screen = Open(TwoNotes);
        var model = ModelOf(screen.Score);
        var view = ViewOf(model);
        var both = PickAll(screen.Score);

        var chrome = RollSelectionExtras.ChromeOf(model, view, both, isDrumStaff: false);
        var single = RollSelectionExtras.ChromeOf(model, view, both.Take(1), isDrumStaff: false);

        Assert.True(chrome!.HasHandles);
        Assert.Equal(new RollNoteBox(0, 2 * Quarter, 40, 42), chrome.Box);
        Assert.False(single!.HasHandles);
        Assert.Null(RollSelectionExtras.ChromeOf(model, view, both, isDrumStaff: true));
        Assert.Null(RollSelectionExtras.ChromeOf(model, view, [], isDrumStaff: false));
    }

    [Fact]
    public void HandleAt_EachOfTheEightHandlesIsHitAtItsMiddle_AndNothingElseIs()
    {
        var screen = Open(TwoNotes);
        var model = ModelOf(screen.Score);
        var box = RollNoteBox.Of(Sorted(model))!;
        var area = RollSelectionExtras.AreaOf(ViewOf(model), box);

        foreach (var handle in Enum.GetValues<RollBoxHandle>())
        {
            var (x, y) = RollSelectionExtras.HandleCentre(area, handle);
            Assert.Equal(handle, RollSelectionExtras.HandleAt(area, box, x + 2, y - 2));
        }

        Assert.Null(RollSelectionExtras.HandleAt(area, box, area.MiddleX, area.MiddleY));
        Assert.Null(RollSelectionExtras.HandleAt(area, box, area.Left - 30, area.Top - 30));
    }

    [Fact]
    public void Dragged_MovesOnlyTheEdgesOfTheHandle()
    {
        var box = new RollNoteBox(960, 2880, 40, 50);

        Assert.Equal(new RollNoteBox(960, 3840, 40, 50), RollSelectionExtras.Dragged(box, RollBoxHandle.Right, 3840, 20));
        Assert.Equal(new RollNoteBox(480, 2880, 40, 50), RollSelectionExtras.Dragged(box, RollBoxHandle.Left, 480, 20));
        Assert.Equal(new RollNoteBox(960, 2880, 40, 55), RollSelectionExtras.Dragged(box, RollBoxHandle.Top, 0, 55));
        Assert.Equal(new RollNoteBox(960, 2880, 36, 50), RollSelectionExtras.Dragged(box, RollBoxHandle.Bottom, 0, 36));
        Assert.Equal(new RollNoteBox(960, 3840, 40, 55), RollSelectionExtras.Dragged(box, RollBoxHandle.TopRight, 3840, 55));
        Assert.Equal(new RollNoteBox(480, 2880, 36, 50), RollSelectionExtras.Dragged(box, RollBoxHandle.BottomLeft, 480, 36));
    }

    [Fact]
    public void Dragged_NeverMakesTheBoxSmallerThanAQuarterBeatByOneSemitone()
    {
        var box = new RollNoteBox(960, 2880, 40, 50);

        var narrow = RollSelectionExtras.Dragged(box, RollBoxHandle.Right, 0, 0);
        var flat = RollSelectionExtras.Dragged(box, RollBoxHandle.TopRight, 3000, 10);
        var onePitch = RollSelectionExtras.Dragged(new RollNoteBox(0, 960, 40, 40), RollBoxHandle.Top, 960, 60);

        Assert.Equal(960 + RollSelectionExtras.SmallestBoxTicks, narrow.EndTick);
        Assert.Equal(41, flat.HighPitch);
        Assert.Equal(40, onePitch.HighPitch);
    }

    [Fact]
    public void StretchBox_InTime_KeepsTheAnchoredEdgeAndScalesStartsAndLengths()
    {
        var screen = Open(ShiftedNotes);
        var model = ModelOf(screen.Score);
        var box = RollNoteBox.Of(Sorted(model))!;

        var result = RollOperations.StretchBox(screen.Score, model, PickAll(screen.Score), RollSelectionExtras.Dragged(box, RollBoxHandle.Right, box.StartTick + (2 * (box.EndTick - box.StartTick)), 0));
        AssertDone(screen, result);

        Assert.Equal($"{Quarter}+{2 * Quarter}:40 {3 * Quarter}+{2 * Quarter}:42", Text(screen.Score));
        Assert.Equal(2, result.Command!.Placed.Count);
    }

    [Fact]
    public void StretchBox_InPitch_SpreadsThePitchesBetweenTheEdges()
    {
        var screen = Open(TwoNotes);
        var model = ModelOf(screen.Score);
        var box = RollNoteBox.Of(Sorted(model))!;

        AssertDone(screen, RollOperations.StretchBox(screen.Score, model, PickAll(screen.Score), box with { HighPitch = 46 }));

        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Quarter}:46", Text(screen.Score));
    }

    [Fact]
    public void StretchBox_CornerStretchesBothWays_AndTheStringStaysWhenItFits()
    {
        var screen = Open(TwoNotes);
        var model = ModelOf(screen.Score);
        var box = RollNoteBox.Of(Sorted(model))!;

        AssertDone(screen, RollOperations.StretchBox(screen.Score, model, PickAll(screen.Score), new RollNoteBox(0, 4 * Quarter, 40, 44)));

        Assert.Equal($"0+{2 * Quarter}:40 {2 * Quarter}+{2 * Quarter}:44", Text(screen.Score));
        Assert.All(Sorted(ModelOf(screen.Score)), note => Assert.Equal(1, note.StringNumber));
    }

    private const string FourQuartersInBarThree = ":4 r r r r | r r r r | 0.6 2.6 5.6 7.6 | r r r r | r r r r |";

    /// <summary>The written starts after the box of the four quarters of bar 3 is stretched to these edges; one note sounds differently than written.</summary>
    private static List<long> StartsAfterStretch(int noteIndex, NotePerformance played, long startTick, long endTick)
    {
        var screen = Open(FourQuartersInBarThree);
        NotePerformances.Set(ScoreFacts.AllNotes(screen.Score).ElementAt(noteIndex), played);
        var model = ModelOf(screen.Score);
        var box = RollNoteBox.Of(Sorted(model))!;
        Assert.Equal((2L * BarTicks, 3L * BarTicks), (box.StartTick, box.EndTick));

        AssertDone(screen, RollOperations.StretchBox(screen.Score, model, PickAll(screen.Score), box with { StartTick = startTick, EndTick = endTick }));

        return [.. Sorted(ModelOf(screen.Score)).Select(note => note.WrittenStart)];
    }

    [Theory]
    [InlineData(3, 0, 1060)]
    [InlineData(0, 20, null)]
    [InlineData(0, -20, null)]
    public void StretchBox_OfNotesThatSoundOffTheirWrittenPlace_KeepsThemOnTheBeats(int noteIndex, int offset, int? length)
    {
        var played = new NotePerformance(OffsetTicks: offset, LengthTicks: length);

        long bar = 2 * BarTicks;

        // The right handle to two bars and to half a bar, then the left handle one bar back.
        Assert.Equal([bar, bar + 1920, bar + 3840, bar + 5760], StartsAfterStretch(noteIndex, played, bar, bar + (2 * BarTicks)));
        Assert.Equal([bar, bar + 480, bar + 960, bar + 1440], StartsAfterStretch(noteIndex, played, bar, bar + 1920));
        Assert.Equal([BarTicks, BarTicks + 1920, BarTicks + 3840, BarTicks + 5760], StartsAfterStretch(noteIndex, played, BarTicks, bar + BarTicks));
    }

    [Fact]
    public void StretchBox_IsOneUndoStepThatRestoresTheBytes_AndRedoRepeatsIt()
    {
        var score = Open(TwoNotes).Score;
        var model = ModelOf(score);
        var result = RollOperations.StretchBox(score, model, PickAll(score), new RollNoteBox(0, 4 * Quarter, 40, 44));

        EditTestHelper.AssertUndoRestoresBytes(score, result.Command!);
        EditTestHelper.AssertRedoRepeatsApply(score, result.Command!);
    }

    [Fact]
    public void StretchBox_SavedAndReopened_HasTheStretchedNotes()
    {
        var screen = Open(TwoNotes);
        AssertDone(screen, RollOperations.StretchBox(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), new RollNoteBox(0, 4 * Quarter, 40, 44)));

        Assert.Equal(Text(screen.Score), Text(TestSongs.RoundTrip(screen.Score)));
    }

    [Fact]
    public void StretchBox_NothingSelectedSameBoxDrumsAndPastTheSongEnd_AreRefusedWithAReason()
    {
        var screen = Open(TwoNotes);
        var model = ModelOf(screen.Score);
        var box = RollNoteBox.Of(Sorted(model))!;
        var drums = Open("\\track \"Drums\" \\instrument percussion :4 36 38 r r | r r r r |");
        var drumModel = ModelOf(drums.Score);

        var none = RollOperations.StretchBox(screen.Score, model, [], box);
        var same = RollOperations.StretchBox(screen.Score, model, PickAll(screen.Score), box);
        var pastEnd = RollOperations.StretchBox(screen.Score, model, PickAll(screen.Score), box with { EndTick = 10 * BarTicks });
        var drum = RollOperations.StretchBox(drums.Score, drumModel, PickAll(drums.Score), RollNoteBox.Of(Sorted(drumModel))! with { EndTick = 4 * Quarter });

        Assert.Equal("Select notes first.", none.Refusal);
        Assert.True(same.IsRefused);
        Assert.Contains("Add", pastEnd.Refusal);
        Assert.True(drum.IsRefused);
        Assert.NotEqual("", drum.Refusal);
    }

    // ----- FR-D11: the repeat button -----

    [Fact]
    public void RepeatButton_SitsRightOfTheBox_AndIsHitThere()
    {
        var screen = Open(TwoNotes);
        var model = ModelOf(screen.Score);
        var area = RollSelectionExtras.AreaOf(ViewOf(model), RollNoteBox.Of(Sorted(model))!);
        var button = RollSelectionExtras.RepeatButtonArea(area);

        Assert.True(button.Left > area.Right);
        Assert.Equal(area.MiddleY, button.MiddleY, 3);
        Assert.True(RollSelectionExtras.IsOnRepeatButton(area, button.MiddleX, button.MiddleY));
        Assert.False(RollSelectionExtras.IsOnRepeatButton(area, area.MiddleX, area.MiddleY));
    }

    [Fact]
    public void Repeat_OneCopy_IsTheSameAsDuplicateAfter()
    {
        var repeated = Open(TwoNotes);
        var duplicated = Open(TwoNotes);

        AssertDone(repeated, RollOperations.Repeat(repeated.Score, ModelOf(repeated.Score), PickAll(repeated.Score), 1, Quarter));
        AssertDone(duplicated, RollOperations.DuplicateAfter(duplicated.Score, ModelOf(duplicated.Score), PickAll(duplicated.Score), Quarter));

        Assert.Equal(Text(duplicated.Score), Text(repeated.Score));
        Assert.Equal($"0+{Quarter}:40 {Quarter}+{Quarter}:42 {BarTicks}+{Quarter}:40 {BarTicks + Quarter}+{Quarter}:42", Text(repeated.Score));
    }

    [Fact]
    public void Repeat_ManyCopies_FollowEachOtherAndTheSelectionBecomesTheCopies()
    {
        var screen = Open(TwoNotes);

        var result = RollOperations.Repeat(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 3, Quarter);
        AssertDone(screen, result);

        Assert.Equal(6, result.Command!.Placed.Count);
        Assert.Equal(8, Sorted(ModelOf(screen.Score)).Count);
        Assert.Equal((3 * BarTicks) + Quarter, Sorted(ModelOf(screen.Score))[^1].Start);
    }

    [Fact]
    public void Repeat_IsOneUndoStepThatRestoresTheBytes_AndSavesAndReopens()
    {
        var screen = Open(TwoNotes);
        var result = RollOperations.Repeat(screen.Score, ModelOf(screen.Score), PickAll(screen.Score), 2, Quarter);

        EditTestHelper.AssertUndoRestoresBytes(screen.Score, result.Command!);
        AssertDone(screen, result);
        Assert.Equal(Text(screen.Score), Text(TestSongs.RoundTrip(screen.Score)));
    }

    [Fact]
    public void Repeat_NoCopiesNothingSelectedOrPastTheSongEnd_AreRefused()
    {
        var screen = Open(":4 r 0.6 2.6 r |");
        var model = ModelOf(screen.Score);

        var none = RollOperations.Repeat(screen.Score, model, PickAll(screen.Score), 0, Quarter);
        var nothing = RollOperations.Repeat(screen.Score, model, [], 1, Quarter);
        var pastEnd = RollOperations.Repeat(screen.Score, model, PickAll(screen.Score), 2, Quarter);

        Assert.True(none.IsRefused);
        Assert.Equal("Select notes first.", nothing.Refusal);
        Assert.Contains("Add 1 bar at the end", pastEnd.Refusal);
    }

    [Fact]
    public void RepeatCount_IsOneForAClickAndGrowsWithTheDrag_UpToTheMost()
    {
        var box = new RollNoteBox(0, 1920, 40, 42);

        long[] every1920 = [.. Enumerable.Range(1, 100).Select(copy => copy * 1920L)];

        Assert.Equal(1, RollSelectionExtras.RepeatCount(box, 500, every1920));
        Assert.Equal(1, RollSelectionExtras.RepeatCount(box, 3840, every1920));
        Assert.Equal(2, RollSelectionExtras.RepeatCount(box, 3841, every1920));
        Assert.Equal(3, RollSelectionExtras.RepeatCount(box, 5760 + 1, every1920));
        Assert.Equal(RollSelectionExtras.MostRepeats, RollSelectionExtras.RepeatCount(box, 1_000_000_000, every1920));
    }

    [Fact]
    public void RepeatCount_CountsInTheDistanceTheCopiesUse_NotTheLengthOfTheBox()
    {
        var screen = Open(TwoNotes);
        var model = ModelOf(screen.Score);
        var selected = PickAll(screen.Score);
        var shifts = RollOperations.RepeatShifts(screen.Score, model, selected, 3, Quarter);
        long distance = shifts[0];
        var box = RollNoteBox.Of(RollSelectionExtras.NotesOf(model, selected));

        Assert.Equal(BarTicks, distance);
        Assert.NotNull(box);
        Assert.True(box.EndTick - box.StartTick < distance);
        Assert.Equal(2, RollSelectionExtras.RepeatCount(box, box.EndTick + distance + 1, shifts));
        Assert.Equal(3, RollSelectionExtras.RepeatCount(box, box.EndTick + (2 * distance) + 1, shifts));
    }

    [Fact]
    public void RepeatGhosts_ShowTheCopiesWhereRepeatPutsThem()
    {
        var screen = Open(TwoNotes);
        var model = ModelOf(screen.Score);

        var ghosts = RollOperations.RepeatGhosts(screen.Score, model, PickAll(screen.Score), 2, Quarter);

        Assert.Equal([BarTicks, BarTicks + Quarter, 2 * BarTicks, (2 * BarTicks) + Quarter], ghosts.Select(ghost => ghost.Start));
        Assert.Empty(RollOperations.RepeatGhosts(screen.Score, model, [], 2, Quarter));
    }

    // ----- FR-D17, FR-D18: double-click a key, double-click a bar -----

    [Fact]
    public void NotesOfPitch_SelectsEveryNoteOfThatPitchInTheWholeTrack()
    {
        var screen = Open(":4 0.6 2.6 0.6 r | 0.6 r r r | r r r 2.6 |");
        var model = ModelOf(screen.Score);

        var low = RollSelectionExtras.NotesOfPitch(model, 40);
        var none = RollSelectionExtras.NotesOfPitch(model, 41);

        Assert.Equal(3, low.Count);
        Assert.All(low, item => Assert.Equal(40, model.Find(item)!.Pitch));
        Assert.Empty(none);
        Assert.Equal(2, RollSelectionExtras.NotesOfPitch(model, 42).Count);
    }

    [Fact]
    public void NotesOfBarAt_SelectsTheNotesThatStartInThatBarOnly()
    {
        var screen = Open(":4 0.6 2.6 r r | 3.6 r r r | r r r 0.6 |");
        var model = ModelOf(screen.Score);

        var first = RollSelectionExtras.NotesOfBarAt(model, 100);
        var second = RollSelectionExtras.NotesOfBarAt(model, BarTicks + 2000);
        var third = RollSelectionExtras.NotesOfBarAt(model, (2 * BarTicks) + 5);

        Assert.Equal([40, 42], first.Select(item => model.Find(item)!.Pitch).Order());
        Assert.Equal([43], second.Select(item => model.Find(item)!.Pitch));
        Assert.Equal([40], third.Select(item => model.Find(item)!.Pitch));
    }

    [Fact]
    public void NotesOfBarAt_OutsideTheSongOrAnEmptyBar_IsNothing()
    {
        var screen = Open(":4 0.6 r r r | r r r r |");
        var model = ModelOf(screen.Score);

        Assert.Empty(RollSelectionExtras.NotesOfBarAt(model, BarTicks + 10));
        Assert.Empty(RollSelectionExtras.NotesOfBarAt(model, model.Time.SongEnd + 10));
        Assert.Empty(RollSelectionExtras.NotesOfBarAt(model, -5));
    }

    // ----- Painting -----

    private static double Distance(SKColor first, SKColor second) =>
        Math.Sqrt(Math.Pow(first.Red - second.Red, 2) + Math.Pow(first.Green - second.Green, 2) + Math.Pow(first.Blue - second.Blue, 2));

    private static bool HasColourNear(SKBitmap bitmap, double x, double y, SKColor colour)
    {
        for (int dx = -3; dx <= 3; dx++)
        {
            for (int dy = -3; dy <= 3; dy++)
            {
                if (Distance(bitmap.GetPixel((int)x + dx, (int)y + dy), colour) < Close)
                {
                    return true;
                }
            }
        }

        return false;
    }

    [Fact]
    public void Paint_TwoSelectedNotes_ShowTheBoxHandlesAndTheRepeatButton()
    {
        var screen = Open(TwoNotes);
        var model = ModelOf(screen.Score);
        var view = ViewOf(model);
        var colours = RollColours.Light;
        var area = RollSelectionExtras.AreaOf(view, RollNoteBox.Of(Sorted(model))!);
        var handle = RollSelectionExtras.HandleCentre(area, RollBoxHandle.Right);
        var button = RollSelectionExtras.RepeatButtonArea(area);
        var selected = new HashSet<SelectedItem>(PickAll(screen.Score));

        using var plain = RollPainter.Render(new RollPaintInput(model, view, colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None));
        using var boxed = RollPainter.Render(new RollPaintInput(model, view, colours, selected, 0, RollRulerMarks.None));

        Assert.True(HasColourNear(boxed, handle.X - 4, handle.Y, colours.Selected), "The handle has no selected-colour edge.");
        Assert.False(HasColourNear(plain, handle.X - 4, handle.Y, colours.Selected));
        Assert.True(Distance(boxed.GetPixel((int)(button.Left + 2), (int)button.MiddleY), colours.Selected) < Close, "The repeat button is not painted.");
        Assert.False(Distance(plain.GetPixel((int)(button.Left + 2), (int)button.MiddleY), colours.Selected) < Close);
    }

    [Fact]
    public void Paint_OneSelectedNote_HasTheRepeatButtonButNoHandles()
    {
        var screen = Open(TwoNotes);
        var model = ModelOf(screen.Score);
        var view = ViewOf(model);
        var colours = RollColours.Light;
        var note = Sorted(model)[1];
        var area = RollSelectionExtras.AreaOf(view, RollNoteBox.Of([note])!);
        var button = RollSelectionExtras.RepeatButtonArea(area);
        var handle = RollSelectionExtras.HandleCentre(area, RollBoxHandle.Right);

        using var bitmap = RollPainter.Render(new RollPaintInput(model, view, colours, new HashSet<SelectedItem> { note.Item }, 0, RollRulerMarks.None));

        Assert.True(Distance(bitmap.GetPixel((int)(button.Left + 2), (int)button.MiddleY), colours.Selected) < Close);
        Assert.False(Distance(bitmap.GetPixel((int)handle.X + 3, (int)handle.Y - 3), colours.Selected) < Close);
    }

    [Fact]
    public void Paint_TimeSelection_ShowsAnArrowAtEachEndAndTheX()
    {
        var screen = Open(TwoNotes);
        var model = ModelOf(screen.Score);
        var view = ViewOf(model);
        var colours = RollColours.Light;
        var selection = new RollTimeRange(Quarter, 3 * Quarter);

        using var plain = RollPainter.Render(new RollPaintInput(model, view, colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None));
        using var marked = RollPainter.Render(new RollPaintInput(model, view, colours, new HashSet<SelectedItem>(), 0, RollRulerMarks.None, TimeSelection: selection));

        foreach (var handle in new[] { RollTimeHandle.Start, RollTimeHandle.End })
        {
            var area = RollSelectionExtras.TimeHandleArea(view, selection, handle);
            Assert.True(Distance(marked.GetPixel((int)area.MiddleX, (int)area.MiddleY), colours.Selected) < Close, $"No arrow for {handle}.");
            Assert.False(Distance(plain.GetPixel((int)area.MiddleX, (int)area.MiddleY), colours.Selected) < Close);
        }

        var clear = RollSelectionExtras.TimeHandleArea(view, selection, RollTimeHandle.Clear);
        Assert.True(HasColourNear(marked, clear.Left, clear.MiddleY, colours.Selected), "No outline of the x.");
    }

    // ----- The repeat button never takes a click meant for a note -----

    [Fact]
    public void RepeatButton_ForOneNoteWhileDrawing_IsNotThere_AndWithTheSelectToolStandsRightOfTheBox()
    {
        var screen = Open(":8 0.6 r r r r r r r |");
        var model = ModelOf(screen.Score);
        var view = ViewOf(model);
        var note = Sorted(model);

        Assert.Null(RollSelectionExtras.RepeatButtonFor(model, view, note, RollTool.Pencil));
        var button = RollSelectionExtras.RepeatButtonFor(model, view, note, RollTool.Select);
        Assert.Equal(RollSelectionExtras.RepeatButtonArea(RollSelectionExtras.AreaOf(view, RollNoteBox.Of(note)!)), button);
    }

    [Fact]
    public void RepeatButton_WithANoteRightOfTheBox_MovesAboveOrBelow_SoThatNoteCanBeClicked()
    {
        var screen = Open(":8 0.6 0.6 r r r r r r |");
        var model = ModelOf(screen.Score);
        var view = ViewOf(model);
        var notes = Sorted(model);
        double middleOfSecond = view.XOf(Eighth + (Eighth / 2));
        double rowMiddle = view.YOf(notes[1].Pitch) + (view.RowHeight / 2);

        var button = RollSelectionExtras.RepeatButtonFor(model, view, [notes[0]], RollTool.Select);

        Assert.NotNull(button);
        Assert.False(button.Contains(middleOfSecond, rowMiddle));
        Assert.True(button.Bottom <= view.YOf(notes[0].Pitch) || button.Top >= view.YOf(notes[0].Pitch) + view.RowHeight);
    }

    [Theory]
    [InlineData(RollModifiers.None, true)]
    [InlineData(RollModifiers.Ctrl, false)]
    [InlineData(RollModifiers.Shift, false)]
    public void RepeatButton_NeverTakesAPressWithCtrlOrShift(RollModifiers modifiers, bool isTaken)
    {
        var button = new RollScreenRect(10, 10, 28, 28);

        Assert.Equal(isTaken, RollSelectionExtras.TakesPress(button, 15, 15, modifiers));
    }

    // ----- The roll and the Select switch (R2-B11-009), and Enter on the note at the cursor (R1-U09-005) -----

    [Fact]
    public void ClickAndBoxOfTheRoll_FollowTheSelectSwitch()
    {
        string source = AppSource.File("ViewModels", "PianoRollViewModel.Clipboard.cs");

        Assert.Contains("var mode = select.Mode == SelectionMode.New ? screen!.Selection.Mode : select.Mode;", source);
        Assert.Contains("isPlainClick && mode == SelectionMode.New && NoteUnderneathOfRepeatedClick", source);
        Assert.Contains("host.SelectFromRoll(select.Items, mode);", source);
    }

    [Fact]
    public void DoubleClicksOfTheRoll_FollowTheSelectSwitch()
    {
        string source = AppSource.File("ViewModels", "PianoRollViewModel.Extras.cs");

        Assert.Equal(2, source.Split("host.SelectFromRoll(items, screen!.Selection.Mode);").Length - 1);
        Assert.Contains("selected now.", source);
    }

    [Fact]
    public void AClickOnAnEmptyPlace_ClearsOnlyWithTheSwitchOnNew_AndSelectAllAlwaysSelectsAll()
    {
        Assert.Contains("case RollClearSelection when screen?.Selection.Mode == SelectionMode.New:", AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs"));
        Assert.Contains("host.SelectFromRoll(RollKeyEdits.SelectAll(Model), SelectionMode.New);", AppSource.File("ViewModels", "PianoRollViewModel.Keys.cs"));
    }

    [Fact]
    public void Enter_WithoutTheStampTool_SelectsTheNoteAtTheCursorAndSaysIt()
    {
        Assert.Contains("return SelectNoteAtCursor();", AppSource.File("ViewModels", "PianoRollViewModel.Scale.cs"));
        string keys = AppSource.File("ViewModels", "PianoRollViewModel.Keys.cs");
        Assert.Contains("screen.Selection.SelectNote(note);", keys);
        Assert.Contains("selected.\";", keys);
        Assert.Contains("\"Select the note at the cursor\", \"Enter\"", AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs"));
        var enter = Assert.Single(EditorKeys.All, row => row.Action == EditorAction.RollStampPlace);
        Assert.Contains("select the note at the cursor", enter.Words);
    }

    [Fact]
    public void TheNoteAtTheCursor_OfAChord_IsSelectedAlone()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 (3.1 3.2 3.3 3.4 3.5 3.6) r r r |"), "", SongPlace.New, [], []));

        screen.Selection.SelectNote(screen.Cursor.MatchingNote!);

        Assert.Single(screen.Selection.Items);
    }

    // ----- Fold: notes on hidden rows -----

    private static RollViewport FoldedViewOf(RollModel model)
    {
        var view = ViewOf(model);
        view.FoldTo(RollFold.Of(RollScale.MajorOn(0)));
        return view;
    }

    [Theory]
    [InlineData(":4 2.6 3.5 r r")]
    [InlineData(":4 3.5 2.1 r r")]
    public void WithFoldOn_ABoxWithAHiddenLowestOrHighestNote_StaysOnShownRows(string bar)
    {
        var model = ModelOf(Open(bar).Score);
        var view = FoldedViewOf(model);

        var area = RollSelectionExtras.AreaOf(view, RollNoteBox.Of(Sorted(model))!);

        Assert.True(area.Top < area.Bottom);
        Assert.NotEqual(-1, view.ValueOf(48));
        // From the C to the row next to the F sharp, never to the end of the whole roll.
        Assert.InRange(area.Height / view.RowHeight, 2, 14);
        Assert.InRange(view.YOf(48), area.Top - 0.001, area.Bottom);
    }

    [Fact]
    public void WithFoldOn_OnlyHiddenNotesSelected_HaveNoBoxAndNoVibratoLine()
    {
        var model = ModelOf(Open(":4 2.6 3.5 r r").Score);
        var view = FoldedViewOf(model);
        var hidden = Sorted(model)[0];
        var selection = new HashSet<SelectedItem> { hidden.Item };
        double x = RollHitTest.DrawnLeft(view, hidden) + 1;

        Assert.Null(RollSelectionExtras.ChromeOf(model, view, selection, isDrumStaff: false));
        Assert.Empty(RollVibratoHandle.NotesWithALine(model, view, selection));
        Assert.Null(RollVibratoHandle.At(model, view, selection, x, RollVibratoHandle.LineY(view, hidden)));
    }

    [Fact]
    public void TimeHandle_OfAStretchFromBarOne_HasItsStartArrowInsideTheStretch()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(TwoNotes));
        var view = RulerView(time);
        var selection = new RollTimeRange(0, 2 * Quarter);

        var start = RollSelectionExtras.TimeHandleArea(view, selection, RollTimeHandle.Start);

        Assert.Equal((RollViewport.KeyColumnWidth, RollViewport.KeyColumnWidth + RollSelectionExtras.ArrowWidth), (start.Left, start.Right));
        Assert.Equal(RollTimeHandle.Start, RollSelectionExtras.TimeHandleAt(view, selection, start.MiddleX, start.MiddleY));
    }

    [Fact]
    public void TimeHandle_OfAVeryShortStretchFromBarOne_KeepsTheEndArrowInReach()
    {
        var time = RollTimeMap.From(TestSongs.FromAlphaTex(TwoNotes));
        var view = RulerView(time);
        var selection = new RollTimeRange(0, 60);
        var end = RollSelectionExtras.TimeHandleArea(view, selection, RollTimeHandle.End);

        Assert.Equal(view.XOf(60), end.Left);
        Assert.Equal(RollTimeHandle.End, RollSelectionExtras.TimeHandleAt(view, selection, end.Left + 1, end.MiddleY));
    }

    // A chord of two 1/32 notes: the box is narrower than the smallest one a drag leaves.
    [Theory]
    [InlineData(RollBoxHandle.Right, 3840, 3840, 3960)]
    [InlineData(RollBoxHandle.Left, 3960, 3840, 3960)]
    [InlineData(RollBoxHandle.Left, 3900, 3840, 3960)]
    [InlineData(RollBoxHandle.Right, 4080, 3840, 4080)]
    public void Dragged_ABoxThatIsAlreadyNarrower_KeepsItsSize_AndCanStillGrow(RollBoxHandle handle, long tick, long start, long end)
    {
        var box = new RollNoteBox(3840, 3960, 40, 50);

        Assert.Equal(new RollNoteBox(start, end, 40, 50), RollSelectionExtras.Dragged(box, handle, tick, 45));
    }

}
