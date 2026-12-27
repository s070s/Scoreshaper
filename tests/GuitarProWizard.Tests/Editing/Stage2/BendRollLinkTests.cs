using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.Stage2.Stage2MarkHelper;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Shape in piano roll (SS-ED2-BEND-ROLL): the Bend line opens the roll on the selected note, and a drag of a point of its bend repaints the bar of the note.</summary>
[Collection(AlphaTabCollection.Name)]
public class BendRollLinkTests
{
    private const string TwoBars = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 r r | :4 5.6 6.6 r r | \\track \"P\" \\instrument piano :4 C4 D4 E4 F4 |";
    private const int PianoTrack = 1;
    private const int SecondBar = 1;
    private const int DraggedPoint = 1;
    private const int PointTick = 240;
    private const int OneSemitone = RollCurves.SemitoneWheel;

    private static EditorScreen Open() => new(new EditorSong(TestSongs.FromAlphaTex(TwoBars), "", SongPlace.New, [], []));

    private static EditResult Run(EditorScreen screen)
    {
        var tool = EditorTools.Registry.ForId(GuitarBendTool.ShapeInRollId)!;
        return tool.Run(screen, ToolValues.Defaults(tool.Fields));
    }

    private static Note NoteIn(Score score, int track, int bar, int beat) => score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];

    [Fact]
    public void TheLine_IsRightUnderBend_InTheTechniqueMenu_WithNoKey()
    {
        var tool = EditorTools.Registry.ForId(GuitarBendTool.ShapeInRollId)!;

        Assert.Equal(["guitar-bend", GuitarBendTool.ShapeInRollId], TechniqueMenu.Groups[0].ToolIds.Take(2));
        Assert.Equal("Shape in piano roll", tool.Label);
        Assert.StartsWith(EditorKeys.NoKey, tool.Key.Keys, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLine_PutsTheCursorOnTheFirstSelectedNote_AndAsksTheRollToOpenOnIt_WithNoUndoStep()
    {
        var screen = Open();
        var roll = new CountingRoll();
        screen.RollView = roll;
        screen.Selection.SelectNotes([NoteIn(screen.Score, GuitarTrack, SecondBar, 1), NoteIn(screen.Score, GuitarTrack, SecondBar, 0)]);

        var result = Run(screen);

        Assert.True(result.Success, result.Message);
        Assert.Equal(1, roll.Opened);
        // The first in the music, not the first clicked.
        Assert.Equal((GuitarTrack, SecondBar, 0), (screen.Cursor.Track, screen.Cursor.Bar, screen.Cursor.Beat));
        Assert.Equal(0, screen.History.UndoSteps);
    }

    [Fact]
    public void TheLine_IsRefused_WithNoNote_NoRoll_AKeyboardTrack_OrADrumTrack()
    {
        var screen = Open();
        Assert.Equal("Select a note to shape its bend.", Run(screen).Message);

        screen.Selection.SelectNote(NoteIn(screen.Score, GuitarTrack, 0, 0));
        Assert.Equal(RollViewTools.ShowRollFirst, Run(screen).Message);

        var roll = new CountingRoll();
        screen.RollView = roll;
        screen.Selection.SelectNote(NoteIn(screen.Score, PianoTrack, 0, 0));
        Assert.Equal("This bend needs a track with strings. Bend and vibrato (Tools, Pitch bend) works on this track.", Run(screen).Message);

        var drums = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(GuitarAndDrums), "", SongPlace.New, [], [])) { RollView = roll };
        drums.Selection.SelectNote(NoteIn(drums.Score, DrumTrack, 0, 0));
        Assert.Equal("A drum track has no bends.", Run(drums).Message);
        Assert.Equal(0, roll.Opened);
    }

    [Fact]
    public void ADragOfAPointOfTheBend_ChangesOnlyTheBarOfTheNote_AsOneUndoStep()
    {
        var screen = Open();
        Assert.True(screen.Apply(new GuitarBendCommand([Beat(GuitarTrack, SecondBar, 0)], GuitarBendSettings.Default)).Success);
        var note = NoteIn(screen.Score, GuitarTrack, SecondBar, 0);
        var item = new SelectedItem(BeatPosition.Of(note.Beat), null);
        int steps = screen.History.UndoSteps;

        var result = screen.Apply(new RollCurvePointCommand(item, CurveEdit.Move, DraggedPoint, PointTick, OneSemitone, RollCurveLimit.Guitar));

        Assert.True(result.Success, result.Message);
        Assert.Equal([SecondBar], result.ChangedBars);
        Assert.Equal(steps + 1, screen.History.UndoSteps);
        Assert.Equal(OneSemitone, NotePerformances.Get(note)!.Wheel[DraggedPoint].Value);
    }

    /// <summary>A roll that only counts how often it was asked to open.</summary>
    private sealed class CountingRoll : IRollViewHost
    {
        public int Opened { get; private set; }

        public EditResult LoopTimeSelection() => EditResult.Done([]);

        public EditResult ClearLoop() => EditResult.Done([]);

        public EditResult StopAllSound() => EditResult.Done([]);

        public EditResult ToggleHideEmptyDrumRows() => EditResult.Done([]);

        public EditResult ShowKeyGuesses() => EditResult.Done([]);

        public EditResult ShowOutOfScaleList() => EditResult.Done([]);

        public EditResult ToggleFoldToScale() => EditResult.Done([]);

        public EditResult ShapeBendInRoll()
        {
            Opened++;
            return EditResult.Done([]);
        }
    }

    [Fact]
    public void TheLine_TakesANoteSelectedAsAWholeBeat_TheFirstInTheMusic_AndRefusesASelectedRest()
    {
        var screen = Open();
        var roll = new CountingRoll();
        screen.RollView = roll;
        var bars = screen.Score.Tracks[GuitarTrack].Staves[0].Bars;
        screen.Selection.SelectBeat(bars[SecondBar].Voices[0].Beats[1]);

        var result = Run(screen);

        Assert.True(result.Success, result.Message);
        Assert.Equal((GuitarTrack, SecondBar, 1), (screen.Cursor.Track, screen.Cursor.Bar, screen.Cursor.Beat));

        screen.Selection.SelectBeat(bars[SecondBar].Voices[0].Beats[2]);
        Assert.Equal("Select a note to shape its bend.", Run(screen).Message);
        Assert.Equal(1, roll.Opened);
    }
}
