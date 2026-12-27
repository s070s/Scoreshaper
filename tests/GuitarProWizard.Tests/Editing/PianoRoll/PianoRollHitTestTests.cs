using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

public class PianoRollHitTestTests
{
    private const int Quarter = 960;
    private const int LowE = 40;

    private const string Rest = "r r r r | ";

    /// <summary>Twenty bars of 4/4; bar one holds the quarter notes E, F#, G, E (pitches 40, 42, 43, 40).</summary>
    private static readonly string Plain =
        "\\title \"T\" . :4 0.6 2.6 3.6 0.6 | " + string.Concat(Enumerable.Repeat(Rest, 19));

    /// <summary>Two 64th notes (60 ticks) of the same pitch, 60 ticks apart, then rests to fill the bar.</summary>
    private static readonly string Tiny =
        "\\title \"T\" . :64 0.6 0.6 :2 r :4 r :8 r :16 r :32 r | :4 " + string.Concat(Enumerable.Repeat(Rest, 19));

    private static RollModel BuildModel(string alphaTex, int editedVoice = 0) =>
        RollModel.Build(TestSongs.FromAlphaTex(alphaTex), 0, 0, editedVoice);

    /// <summary>A viewport with 0.1 pixel per tick (a quarter is 96 px) and pitch 60 at the top.</summary>
    private static RollViewport ViewportFor(RollModel model, double beatWidth = 96, double laneHeight = 0)
    {
        var view = new RollViewport { Width = 848, Height = 424, LaneHeight = laneHeight };
        view.SetSong(model.Time);
        view.BeatWidth = beatWidth;
        view.TopPitch = 60;
        return view;
    }

    private static double RowMiddleY(RollViewport view, int pitch) => view.YOf(pitch) + (view.RowHeight / 2);

    [Fact]
    public void KeyColumn_IsHitLeftOfTheGrid()
    {
        var model = BuildModel(Plain);
        var view = ViewportFor(model);

        var hit = RollHitTest.At(model, view, 20, RowMiddleY(view, 55));

        Assert.Equal(RollHitKind.KeyColumn, hit.Kind);
        Assert.Equal(55, hit.Pitch);
        Assert.Null(hit.Note);
    }

    [Fact]
    public void Ruler_IsHitAboveTheGridWithItsTick()
    {
        var model = BuildModel(Plain);
        var view = ViewportFor(model);

        var hit = RollHitTest.At(model, view, 48 + 96, 10);

        Assert.Equal(RollHitKind.Ruler, hit.Kind);
        Assert.Equal(Quarter, hit.Tick);
    }

    [Fact]
    public void EmptySpace_IsEmptyWithTickAndPitch()
    {
        var model = BuildModel(Plain);
        var view = ViewportFor(model);

        var hit = RollHitTest.At(model, view, 48 + 96 + 40, RowMiddleY(view, 50));

        Assert.Equal(RollHitKind.Empty, hit.Kind);
        Assert.Equal(50, hit.Pitch);
        Assert.Equal(Quarter + 400, hit.Tick);
    }

    [Fact]
    public void Note_BodyAndBothEdgesAreTold()
    {
        var model = BuildModel(Plain);
        var view = ViewportFor(model);
        double y = RowMiddleY(view, LowE + 2);
        double noteLeft = view.XOf(Quarter);

        var start = RollHitTest.At(model, view, noteLeft + 2, y);
        var body = RollHitTest.At(model, view, noteLeft + 48, y);
        var end = RollHitTest.At(model, view, noteLeft + 94, y);

        Assert.Equal(RollHitKind.NoteStartEdge, start.Kind);
        Assert.Equal(RollHitKind.NoteBody, body.Kind);
        Assert.Equal(RollHitKind.NoteEndEdge, end.Kind);
        Assert.Equal(LowE + 2, body.Note!.Pitch);
        Assert.Equal(Quarter, body.Note.Start);
    }

    [Fact]
    public void Note_JustPastItsEndOrOtherPitchIsEmpty()
    {
        var model = BuildModel(Plain);
        var view = ViewportFor(model);
        double noteLeft = view.XOf(Quarter);

        var after = RollHitTest.At(model, view, noteLeft + 97, RowMiddleY(view, LowE + 2));
        var otherRow = RollHitTest.At(model, view, noteLeft + 48, RowMiddleY(view, LowE + 3));

        Assert.Equal(RollHitKind.Empty, after.Kind);
        Assert.Equal(RollHitKind.Empty, otherRow.Kind);
    }

    [Fact]
    public void VeryShortNote_IsDrawnThreePixelsWideAndCanBeHit()
    {
        var model = BuildModel(Tiny);
        var view = ViewportFor(model, beatWidth: 24);
        double y = RowMiddleY(view, LowE);
        double left = view.XOf(0);

        Assert.Equal(RollHitKind.NoteStartEdge, RollHitTest.At(model, view, left + 0.2, y).Kind);
        Assert.Equal(RollHitKind.NoteBody, RollHitTest.At(model, view, left + 1.2, y).Kind);
        Assert.Equal(RollHitKind.Empty, RollHitTest.At(model, view, left + 5, y).Kind);
    }

    [Fact]
    public void OverlappingNotes_TheOneThatStartsLaterWins()
    {
        var model = BuildModel(Tiny);
        var view = ViewportFor(model, beatWidth: 24);
        double y = RowMiddleY(view, LowE);

        // The notes start at 0 and 60 ticks (1.5 px apart) and are both drawn 3 px wide, so they overlap.
        var hit = RollHitTest.At(model, view, view.XOf(0) + 2, y);

        Assert.NotNull(hit.Note);
        Assert.Equal(60, hit.Note.Start);
    }

    [Fact]
    public void FaintVoiceNote_IsNeverHit()
    {
        var model = BuildModel(Plain, editedVoice: 1);
        var view = ViewportFor(model);

        var hit = RollHitTest.At(model, view, view.XOf(Quarter) + 48, RowMiddleY(view, LowE + 2));

        Assert.Equal(RollHitKind.Empty, hit.Kind);
        Assert.Null(hit.Note);
    }

    [Fact]
    public void Lane_AndItsSplitterAreHitAtTheBottom()
    {
        var model = BuildModel(Plain);
        var view = ViewportFor(model, laneHeight: 100);

        var splitter = RollHitTest.At(model, view, 300, view.LaneTop + 1);
        var lane = RollHitTest.At(model, view, 300, view.LaneTop + 50);
        var aboveLane = RollHitTest.At(model, view, 300, view.LaneTop - 1);

        Assert.Equal(RollHitKind.LaneSplitter, splitter.Kind);
        Assert.Equal(RollHitKind.Lane, lane.Kind);
        Assert.Equal(RollHitKind.Empty, aboveLane.Kind);
        Assert.Equal(view.TickAt(300), lane.Tick);
    }

    [Fact]
    public void NoLane_MeansNoSplitterAtTheBottom()
    {
        var model = BuildModel(Plain);
        var view = ViewportFor(model);

        var hit = RollHitTest.At(model, view, 300, 423);

        Assert.Equal(RollHitKind.Empty, hit.Kind);
    }

    [Fact]
    public void BeyondTheArea_IsOutside()
    {
        var model = BuildModel(Plain);
        var view = ViewportFor(model);

        Assert.Equal(RollHitKind.Outside, RollHitTest.At(model, view, -1, 100).Kind);
        Assert.Equal(RollHitKind.Outside, RollHitTest.At(model, view, 848, 100).Kind);
        Assert.Equal(RollHitKind.Outside, RollHitTest.At(model, view, 100, 424).Kind);
        Assert.Equal(RollHitKind.Outside, RollHitTest.At(model, view, 100, -2).Kind);
    }

    // ----- Repeated click (FR-C16, R18-X12-001) -----

    /// <summary>Three quarter notes of one pitch in a row, each sounding for the given ticks.</summary>
    private static (RollModel Model, SelectedItem[] Notes) RepeatedNotes(int soundTicks)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 0.6 0.6 r |");
        foreach (var beat in score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Take(3))
        {
            NotePerformances.Set(beat.Notes[0], new NotePerformance(LengthTicks: soundTicks));
        }

        var model = RollModel.Build(score, 0, 0);
        return (model, [.. model.NotesIn(0, 4 * Quarter, LowE, LowE).OrderBy(note => note.Start).Select(note => note.Item)]);
    }

    /// <summary>What three repeated clicks at the tick select, starting with the note on top; as letters a, b, c.</summary>
    private static string ClicksOnTheTopNote(int soundTicks, long tick)
    {
        var (model, notes) = RepeatedNotes(soundTicks);
        var view = ViewportFor(model);
        var selected = notes[2];
        string heard = "c";
        for (int click = 0; click < 3; click++)
        {
            selected = RollHitTest.NoteBelowUnderClick(model, view, view.XOf(tick), notes[2], selected)!;
            heard += "abc"[Array.IndexOf(notes, selected)];
        }

        return heard;
    }

    [Fact]
    public void RepeatedClick_InARowOfOverlappingNotes_GoesOnlyThroughThoseUnderTheClick() =>
        Assert.Equal("cbcb", ClicksOnTheTopNote(soundTicks: 1440, tick: 2100));

    [Fact]
    public void RepeatedClick_OnThreeNotesThatAllOverlap_GivesAllThreeAndThenTheTop() =>
        Assert.Equal("cbac", ClicksOnTheTopNote(soundTicks: 2880, tick: 2100));

    [Fact]
    public void RepeatedClick_OnANoteAlone_HasNothingUnderIt()
    {
        var (model, notes) = RepeatedNotes(Quarter);
        var view = ViewportFor(model);

        Assert.Null(RollHitTest.NoteBelowUnderClick(model, view, view.XOf(100), notes[0], notes[0]));
    }

    [Fact]
    public void RepeatedClick_OnShortNotesThatOnlyTouchOnTheScreen_HasNothingUnderIt()
    {
        var model = BuildModel(Tiny);
        var view = ViewportFor(model, beatWidth: 24);
        var notes = model.NotesIn(0, Quarter, LowE, LowE).OrderBy(note => note.Start).ToList();
        double onBoth = view.XOf(notes[1].Start) + 0.5;

        Assert.Null(RollHitTest.NoteBelowUnderClick(model, view, onBoth, notes[1].Item, notes[1].Item));
    }

    [Fact]
    public void RepeatedClickOfTheRoll_AsksForTheNoteUnderTheMouse()
    {
        string source = AppSource.File("ViewModels", "PianoRollViewModel.Clipboard.cs");

        Assert.Contains(
            "RollHitTest.NoteBelowUnderClick(Model, View, lastPoint.X, clicked, current!.Item)",
            AppSource.Method(source, "private SelectedItem? NoteUnderneathOfRepeatedClick("));
    }
}
