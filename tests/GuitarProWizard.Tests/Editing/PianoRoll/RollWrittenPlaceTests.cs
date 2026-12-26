using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Midi;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>A note that sounds a little late or early is still the note written at its place (R3-D03-003).</summary>
public class RollWrittenPlaceTests
{
    private const int Eighth = 480;
    private const int HiHat = 42;
    private const int OpenB = 59;
    private const int HighE = 64;
    private const string LateDrums = "\\track \"D\" \\instrument percussion :8 42 r r r r r r r |";
    private const string LateString = ":4 0.2 r r r |";

    /// <summary>A song whose first note sounds <paramref name="offset"/> ticks beside its written place.</summary>
    private static EditorScreen Offset(string bars, int offset)
    {
        var screen = Screen(bars);
        var note = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        NotePerformances.Set(note, new NotePerformance().WithOffset(offset));
        return screen;
    }

    private static RollKeyContext DrumKeys(EditorScreen screen) =>
        new(0, 0, 0, true, Eighth, default, RollDrumRows.Build(screen.Score.Tracks[0].Staves[0], ModelOf(screen), false));

    private static List<string> Written(EditorScreen screen) =>
        [.. ModelOf(screen).NotesInBar(0).OrderBy(note => note.WrittenStart).ThenBy(note => note.Pitch).Select(note => $"{note.WrittenStart}:{note.Pitch}")];

    private static MidiSong MidiOf(params int[] pitches)
    {
        var part = new MidiPart { Name = "Part" };
        part.Notes.AddRange(pitches.Select(pitch => new MidiNote(0, 960, pitch, 80)));
        var song = new MidiSong { TicksPerQuarter = 960 };
        song.Parts.Add(part);
        return song;
    }

    [Theory]
    [InlineData(20)]
    [InlineData(-20)]
    public void FillDrumRow_LeavesOutThePlaceOfAHitBesideItsPlace(int offset)
    {
        var screen = Offset(LateDrums, offset);
        var made = RollOperations.FillDrumRow(screen.Score, ModelOf(screen), HiHat, 1, Eighth, null);

        ApplyAndCheckUndo(screen, made.Command);

        Assert.Equal(Enumerable.Range(0, 8).Select(place => $"{place * Eighth}:{HiHat}"), Written(screen));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(-20)]
    public void PaintAlongTheRow_LeavesOutThePlaceOfAHitBesideItsPlace(int offset)
    {
        var screen = Offset(LateDrums, offset);
        var model = ModelOf(screen);
        var view = new RollViewport { Width = 900, Height = 400 };
        view.SetSong(model.Time);
        view.DrumRows = RollDrumRows.Build(screen.Score.Tracks[0].Staves[0], model, false);
        view.BeatWidth = 96;
        view.RowHeight = 14;
        var gestures = new RollGestures(model, view) { Tool = RollTool.Pencil, GridStepTicks = Eighth, IsDrumStaff = true };
        double y = view.YOf(HiHat) + 7;

        gestures.Press(view.XOf(Eighth * 2) + 1, y, RollButton.Left, RollModifiers.None, 1);
        gestures.Move(view.XOf(0) + 1, y, RollModifiers.None);
        gestures.Release(view.XOf(0) + 1, y);
        var edit = Assert.IsType<RollEdit>(gestures.Finished);
        ApplyAndCheckUndo(screen, edit.Command);

        Assert.Equal([$"0:{HiHat}", $"{Eighth}:{HiHat}", $"{2 * Eighth}:{HiHat}"], Written(screen));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(-20)]
    public void InsertOfAHit_IsRefusedOnThePlaceOfAHitBesideItsPlace(int offset)
    {
        var screen = Offset(LateDrums, offset);

        var edit = RollKeyEdits.Insert(ModelOf(screen), DrumKeys(screen), 0, HiHat, Eighth);

        Assert.Null(edit.Command);
        Assert.Equal("There is already a note here.", edit.Message);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(-20)]
    public void StepEntryAndInsert_OfANoteThatSoundsBesideItsPlace_ChangeNothing(int offset)
    {
        var screen = Offset(LateString, offset);

        var stepped = RollStepEntry.EnterChord(ModelOf(screen), Keys, 0, [OpenB], 80);
        var inserted = RollKeyEdits.Insert(ModelOf(screen), Keys, 0, OpenB, 960);

        Assert.Null(stepped.Command);
        Assert.Equal("These notes are already there.", stepped.Message);
        Assert.Null(inserted.Command);
        Assert.Equal("There is already a note here.", inserted.Message);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(-20)]
    public void StepEntry_AddsOnlyTheNoteThatIsMissing(int offset)
    {
        var screen = Offset(LateString, offset);
        var context = Keys with { GridStepTicks = 960 };

        ApplyAndCheckUndo(screen, RollStepEntry.EnterChord(ModelOf(screen), context, 0, [OpenB, HighE], 80).Command);

        Assert.Equal([$"0:{OpenB}", $"0:{HighE}"], Written(screen));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(-20)]
    public void MergedMidiFile_AddsOnlyTheNotesThatAreMissing(int offset)
    {
        var screen = Offset(LateString, offset);
        var context = Keys with { GridStepTicks = 960 };

        ApplyAndCheckUndo(screen, RollMidiImport.Merge(ModelOf(screen), context, MidiOf(OpenB, HighE), screen.Score).Command);

        Assert.Equal([$"0:{OpenB}", $"0:{HighE}"], Written(screen));
    }

    [Fact]
    public void PencilJustBeforeALateNote_AddsNothing()
    {
        var screen = Offset(LateString, 200);
        var rig = new Rig(screen, 960, default);

        rig.Gestures.Press(rig.X(0), rig.Y(OpenB), RollButton.Left, RollModifiers.None, 1);
        rig.Gestures.Release(rig.X(0), rig.Y(OpenB));

        Assert.False(rig.Gestures.Finished is RollEdit, "a second B was drawn");
    }
}
