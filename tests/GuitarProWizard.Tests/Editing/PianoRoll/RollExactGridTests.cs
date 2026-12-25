using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Midi;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A 7:4 sixteenth is 137.14 ticks: every tool counts its places from the bar start with that step, so seven of them are a quarter (R1-C10-011).</summary>
public class RollExactGridTests
{
    private const int Step = 137;
    private const int HiHat = 42;
    private const string EmptyDrumBars = "\\track \"D\" \\instrument percussion r.1 | r.1 | r.1 |";

    private static readonly GridTuplet SevenInFour = new(7, 4);

    /// <summary>The start of place <paramref name="place"/> of the 7:4 grid, counted from the song start (the bars are 4/4: 28 places each).</summary>
    private static long Place(int place) => (long)Math.Round(place * 960 / 7.0);

    private static List<long> Starts(EditorScreen screen, int bar = 0) =>
        [.. ModelOf(screen).NotesInBar(bar).OrderBy(note => note.Start).Select(note => note.Start)];

    private static List<long> Places(int first, int count) => [.. Enumerable.Range(first, count).Select(Place)];

    private static void AssertSevens(EditorScreen screen, int bar)
    {
        var withNotes = NoteBeats(screen.Score, bar);
        Assert.All(withNotes, beat => Assert.Equal((7, 4), ((int)beat.TupletNumerator, (int)beat.TupletDenominator)));
        Assert.All(withNotes, beat => Assert.Equal(Duration.Sixteenth, beat.Duration));
    }

    [Fact]
    public void FillDrumRow_OnA74Grid_WritesGroupsOfSeven()
    {
        var screen = Screen(EmptyDrumBars);
        var made = RollOperations.FillDrumRow(screen.Score, ModelOf(screen), HiHat, 1, Step, new RollTimeRange(0, 3840), SevenInFour);

        ApplyAndCheckUndo(screen, made.Command);

        Assert.Equal(Places(0, 28), Starts(screen));
        Assert.Equal(28, NoteBeats(screen.Score).Count);
        AssertSevens(screen, 0);
    }

    [Fact]
    public void PaintOverABarLine_OnA74Grid_WritesGroupsOfSevenInBothBars()
    {
        var screen = Screen(EmptyDrumBars);
        var model = ModelOf(screen);
        var view = new RollViewport { Width = 900, Height = 2000 };
        view.SetSong(model.Time);
        view.DrumRows = RollDrumRows.Build(screen.Score.Tracks[0].Staves[0], model, false);
        view.BeatWidth = 96;
        view.RowHeight = 14;
        var gestures = new RollGestures(model, view) { Tool = RollTool.Pencil, GridStepTicks = Step, TripletGrid = SevenInFour, IsDrumStaff = true };
        double y = view.YOf(HiHat) + 7;
        double from = view.XOf(Place(21)) + 1;
        double to = view.XOf(Place(34)) + 1;

        gestures.Press(from, y, RollButton.Left, RollModifiers.None, 1);
        gestures.Move(to, y, RollModifiers.None);
        gestures.Release(to, y);
        var edit = Assert.IsType<RollEdit>(gestures.Finished);
        ApplyAndCheckUndo(screen, edit.Command);

        Assert.Equal(Places(21, 7), Starts(screen));
        Assert.Equal(Places(28, 7), Starts(screen, 1));
        AssertSevens(screen, 0);
        AssertSevens(screen, 1);
    }

    [Fact]
    public void SplitAtGrid_OnA74Grid_CutsAtTheExactPlaces()
    {
        var screen = Screen(":1 3.6 | r |");
        var made = RollOperations.SplitAtGrid(screen.Score, ModelOf(screen), AllItems(screen), Step, SevenInFour);

        ApplyAndCheckUndo(screen, made.Command);

        Assert.Equal(Places(0, 28), Starts(screen));
        AssertSevens(screen, 0);
    }

    [Fact]
    public void RightKey_SevenTimesOnA74Grid_MovesAQuarter()
    {
        var screen = Screen(":1 r | r |");
        var context = Keys with { GridStepTicks = Step, TripletGrid = SevenInFour };
        Assert.True(screen.Apply(Command([NewNote(0, Step)], Step, SevenInFour)).Success);

        for (int press = 1; press <= 7; press++)
        {
            var edit = RollKeyEdits.MoveInTime(ModelOf(screen), AllItems(screen), context, 1, byBeat: false);
            var moved = screen.Apply(edit.Command!);
            Assert.True(moved.Success, moved.Message);
            Assert.Equal([Place(press)], Starts(screen));
        }
    }

    [Fact]
    public void StepEntry_SevenChordsOnA74Grid_WriteOneGroup()
    {
        var screen = Screen(":1 r | r |");
        var context = Keys with { GridStepTicks = Step, TripletGrid = SevenInFour };
        long tick = 0;

        for (int chord = 0; chord < 7; chord++)
        {
            var model = ModelOf(screen);
            Assert.True(screen.Apply(RollStepEntry.EnterChord(model, context, tick, [OpenLowA], 80).Command!).Success);
            tick = RollStepEntry.TickAfterRest(model.Time, tick, context);
        }

        Assert.Equal(Quarter, tick);
        Assert.Equal(Places(0, 7), Starts(screen));
        AssertSevens(screen, 0);
    }

    [Fact]
    public void RulerAndArrows_OnA76Grid_LandOnTheDrawnLines()
    {
        // 7:6 of a sixteenth is 205.71 ticks: the seventh line after the start is at 1440, not at 1442.
        var step = RollGrid.WithTuplet(RollChoices.GridStepNamed("1/16"), new GridTuplet(7, 6));
        var time = ModelOf(Screen(":1 r |")).Time;
        var view = new RollViewport { Width = 900, Height = 400 };
        view.SetSong(time);
        view.BeatWidth = 96;
        var drag = new RollRulerDrag();

        drag.Press(view.XOf(1440) + 1, view, time, new RollRulerSettings(null, step.ExactTicks, true));
        var selected = drag.Release(view.XOf(3840) - 1, false);
        var resized = RollSelectionExtras.ResizeTime(new RollTimeRange(0, 3840), RollTimeHandle.Start, 1445, time, step.ExactTicks, snaps: true);

        Assert.Equal(new RollTimeRange(1440, 3840), selected.Range);
        Assert.Equal(1440, resized.Start);
    }

    [Fact]
    public void DroppedMidiFile_OnA74Grid_WritesGroupsOfSeven()
    {
        var screen = Screen(":1 r | r |");
        var part = new MidiPart { Name = "Part" };
        part.Notes.AddRange(Enumerable.Range(0, 14).Select(place => new MidiNote(Place(place), Place(place + 1), 45, 80)));
        var song = new MidiSong { TicksPerQuarter = 960 };
        song.Parts.Add(part);
        var context = Keys with { GridStepTicks = Step, TripletGrid = SevenInFour };

        ApplyAndCheckUndo(screen, RollMidiImport.Drop(ModelOf(screen), context, song, 0).Command);

        Assert.Equal(Places(0, 14), Starts(screen));
        Assert.Equal(14, NoteBeats(screen.Score).Count);
        AssertSevens(screen, 0);
    }

    [Fact]
    public void DuplicateAfter_OfAGroupEndingOnAQuarter_StartsOnThatQuarter()
    {
        var screen = Screen(":1 r | r |");
        var notes = Enumerable.Range(1, 6).Select(place => NewNote(Place(place), (int)(Place(place + 1) - Place(place)))).ToList();
        Assert.True(screen.Apply(Command(notes, Step, SevenInFour)).Success);

        var made = RollOperations.DuplicateAfter(screen.Score, ModelOf(screen), AllItems(screen), Step, SevenInFour);
        ApplyAndCheckUndo(screen, made.Command);

        Assert.Equal([.. Places(1, 6), .. Places(7, 6)], Starts(screen));
    }
}
