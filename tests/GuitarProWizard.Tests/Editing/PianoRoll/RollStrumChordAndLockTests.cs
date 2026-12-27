using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Strummed notes, long bars, Chop notes, Scale lock, Stamp: build chord and the chord name at the cursor.</summary>
public class RollStrumChordAndLockTests
{
    private const int Quarter = 960;
    private const int BarTicks = 3840;
    private const string Piano = "\\title \"P\" . \\track \"Piano\" \\instrument 0 ";

    private static EditorScreen ScreenOf(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static EditorScreen GuitarOf(string bars) => ScreenOf("\\title \"T\" . " + bars);

    private static RollModel ModelOf(EditorScreen screen) => RollModel.Build(screen.Score, 0, 0);

    private static List<RollNote> NotesOf(EditorScreen screen) =>
        [.. ModelOf(screen).NotesIn(0, 100 * BarTicks, 0, 127).OrderBy(note => note.WrittenStart).ThenBy(note => note.Pitch)];

    private static IReadOnlyList<Beat> BeatsOf(EditorScreen screen, int bar) => [.. screen.Score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats];

    private static string Pitches(EditorScreen screen) => string.Join(" ", NotesOf(screen).Select(note => note.Pitch).Order());

    private static void SetOffsets(EditorScreen screen, int beat, params int[] offsets)
    {
        var notes = BeatsOf(screen, 0)[beat].Notes;
        for (int index = 0; index < offsets.Length; index++)
        {
            NotePerformances.Set(notes[index], new NotePerformance(OffsetTicks: offsets[index]));
        }
    }

    private static void ApplyAndUndo(EditorScreen screen, IEditCommand command)
    {
        var saved = EditTestHelper.SavedContent(screen.Score);
        var result = screen.Apply(command);
        Assert.True(result.Success, result.Message);
        screen.Undo();
        Assert.Equal(saved, EditTestHelper.SavedContent(screen.Score));
        screen.Redo();
    }

    [Theory]
    [InlineData(":4 r r r :8 r (0.6 2.5 2.4) | r.1", 4, true)]
    [InlineData(":4 r r r :8 r (0.6 2.5 2.4) | r.1", 4, false)]
    [InlineData(":4 r r r :8 r :16 r (0.6 2.5) | r.1", 5, false)]
    public void TheLastNoteOfASlowStrum_IsDeletedAndMovedInItsOwnBar(string bars, int beat, bool deletes)
    {
        var screen = GuitarOf(bars);
        SetOffsets(screen, beat, beat == 4 ? [0, 240, 480] : [0, 240]);
        var last = NotesOf(screen).Single(note => note.Start == BarTicks);
        var moved = new RollNoteChange(last.Start, last.WrittenTicks, last.SoundTicks, last.Pitch + 1, last.Item, WrittenStart: last.WrittenStart);

        ApplyAndUndo(screen, new RollChangeCommand(0, 0, 0, [last.Item], deletes ? [] : [moved], "Change", 240));

        Assert.DoesNotContain(NotesOf(screen), note => note.Pitch == last.Pitch);
        Assert.Equal(!deletes, NotesOf(screen).Any(note => note.Pitch == last.Pitch + 1 && note.WrittenStart == last.WrittenStart));
    }

    [Fact]
    public void ANewNoteWrittenBeforeTheBarLineThatSoundsAfterIt_IsWrittenInItsBar()
    {
        var screen = GuitarOf(":4 r r r r | r.1");
        var note = new RollNoteChange(BarTicks, 240, 240, 52, WrittenStart: BarTicks - 60);

        ApplyAndUndo(screen, new RollChangeCommand(0, 0, 0, [], [note], "Add", 60));

        Assert.Contains(NotesOf(screen), added => added.Pitch == 52 && added.WrittenStart == BarTicks - 60);
    }

    [Fact]
    public void ABarThatIsTooLong_LeavesTheBarsBesideItFree()
    {
        var screen = GuitarOf(":4 3.6 3.6 3.6 3.6 | 5.6 5.6 5.6 5.6 5.6 | 7.6 7.6 7.6 7.6");
        var first = NotesOf(screen)[0];
        var long2 = BeatsOf(screen, 1);

        ApplyAndUndo(screen, new RollChangeCommand(0, 0, 0, [first.Item], [], "Delete", 240));
        var third = NotesOf(screen).First(note => note.Position.Bar == 2);
        var moved = new RollNoteChange(third.Start, third.WrittenTicks, third.SoundTicks, third.Pitch + 1, third.Item, WrittenStart: third.WrittenStart);
        ApplyAndUndo(screen, new RollChangeCommand(0, 0, 0, [third.Item], [moved], "Move", 240));

        Assert.True(long2.SequenceEqual(BeatsOf(screen, 1)));
    }

    [Fact]
    public void AfterAPickupOfATripletEighth_BarTwoCanBeChanged()
    {
        var screen = GuitarOf("\\ac :8 3.6{tu 3} | :4 3.6 3.6 3.6 3.6");
        var second = NotesOf(screen)[1];
        var pickup = BeatsOf(screen, 0);
        var moved = new RollNoteChange(second.Start, second.WrittenTicks, second.SoundTicks, second.Pitch + 1, second.Item, WrittenStart: second.WrittenStart);

        ApplyAndUndo(screen, new RollChangeCommand(0, 0, 0, [second.Item], [moved], "Move", 240));

        Assert.True(pickup.SequenceEqual(BeatsOf(screen, 0)));
        Assert.Equal([Quarter, Quarter, Quarter, Quarter], BeatsOf(screen, 1).Select(beat => (int)beat.PlaybackDuration));
        Assert.Equal(second.WrittenStart, NotesOf(screen)[1].WrittenStart);
    }

    [Theory]
    [InlineData(":8 r :4 3.6 :8 3.6 :2 r", 3)]
    [InlineData(":4 r :2 3.6 :4 r", 3)]
    [InlineData(":8 r :2 3.6 :8 r :4 r", 6)]
    [InlineData(":16 r :4 3.6 :16 r r r :2 r", 6)]
    [InlineData(":32 r :4 3.6 :32 r r r r r r r :2 r", 12)]
    [InlineData("\\ts 7 8 :8 r :4 3.6 :8 r r r r", 3)]
    public void ChopInTripletParts_WritesTripletsFromTheNotesOwnStart(string bars, int parts)
    {
        var screen = GuitarOf(bars);
        var note = NotesOf(screen)[0];
        int barLength = (int)screen.Score.MasterBars[0].CalculateDuration();

        ApplyAndUndo(screen, RollOperations.Chop(screen.Score, ModelOf(screen), [note.Item], parts).Command!);

        var pieces = BeatsOf(screen, 0).Where(beat => beat.PlaybackStart >= note.WrittenStart && beat.PlaybackStart < note.WrittenStart + note.WrittenTicks).ToList();
        Assert.Equal(parts, pieces.Count);
        Assert.All(pieces, beat => Assert.Equal((3, 2), ((int)beat.TupletNumerator, (int)beat.TupletDenominator)));
        Assert.InRange(BeatsOf(screen, 0).Sum(beat => beat.PlaybackDuration), barLength - 2, barLength + 2);
    }

    [Fact]
    public void ChopInThree_OfADottedQuarter_WritesPlainEighths()
    {
        var screen = GuitarOf(":4 3.6{d} :8 r :2 r");

        ApplyAndUndo(screen, RollOperations.Chop(screen.Score, ModelOf(screen), [NotesOf(screen)[0].Item], 3).Command!);

        Assert.Equal(3, NotesOf(screen).Count);
        Assert.All(BeatsOf(screen, 0), beat => Assert.False(beat.HasTuplet));
    }

    [Theory]
    [InlineData(true, "60 67 71")]
    [InlineData(false, "60 66 71")]
    public void TheSelectionBox_WithScaleLock_StretchesOnlyOntoScaleNotes(bool isLocked, string expected)
    {
        var screen = ScreenOf(Piano + ":4 (c4 e4 g4) r r r");
        var notes = NotesOf(screen);
        var box = RollNoteBox.Of(notes)!;
        var target = box with { HighPitch = 71 };
        var scale = isLocked ? new RollScale(0, ScaleTable.All[0]) : null;

        var ghosts = RollSelectionExtras.StretchGhosts(notes, box, target, scale);
        ApplyAndUndo(screen, RollOperations.StretchBox(screen.Score, ModelOf(screen), [.. notes.Select(note => note.Item)], target, scale).Command!);

        Assert.Equal(expected, Pitches(screen));
        Assert.Equal(expected, string.Join(" ", ghosts.Select(ghost => ghost.Pitch).Order()));
    }

    [Fact]
    public void AStretchInTime_WithScaleLock_ChangesNoPitch()
    {
        var screen = ScreenOf(Piano + ":4 (c4 f#4) r r r");
        var notes = NotesOf(screen);
        var box = RollNoteBox.Of(notes)!;

        var result = RollOperations.StretchBox(
            screen.Score, ModelOf(screen), [.. notes.Select(note => note.Item)], box with { EndTick = 2 * Quarter }, new RollScale(0, ScaleTable.All[0]));
        ApplyAndUndo(screen, result.Command!);

        Assert.Equal("60 66", Pitches(screen));
    }

    [Fact]
    public void Insert_WithScaleLockOnATab_WritesTheLowestScaleFretOfTheString_AndNamesIt()
    {
        var screen = GuitarOf("r.1");
        var context = new RollKeyContext(0, 0, 0, false, 240, false);
        screen.Cursor.MoveTo(screen.Cursor.CurrentBeat!, StaffKind.Tab, 5, null);

        var edit = RollKeyEdits.InsertAtCursor(ModelOf(screen), context, 0, screen.Cursor, Quarter, new RollScale(5, ScaleTable.All[0]));
        ApplyAndUndo(screen, edit.Command!);

        var note = Assert.Single(NotesOf(screen));
        Assert.Equal((5, 1), (note.StringNumber!.Value, note.Fret!.Value));
        Assert.StartsWith("Scale lock: wrote ", edit.Message, StringComparison.Ordinal);
    }

    private static RollOperationResult BuildOn(EditorScreen screen, params int[] pitches) => BuildOn(screen, 0, ChordVoicing.GuitarShape, pitches);

    private static RollOperationResult BuildOn(EditorScreen screen, int inversion, ChordVoicing voicing, params int[] pitches)
    {
        var selection = NotesOf(screen).Where(note => pitches.Contains(note.Pitch)).Select(note => note.Item).ToList();
        return RollChordStamp.BuildChordOn(screen.Score, ModelOf(screen), selection, RollChordStamp.DefaultType, inversion, voicing);
    }

    [Theory]
    [InlineData(new[] { 60 }, "64 67 72")]
    [InlineData(new[] { 60, 64 }, "64 67 68 71 72 76")]
    public void BuildChord_InTheFirstInversion_KeepsARootThatAnotherChordHolds(int[] selected, string expected)
    {
        var screen = ScreenOf(Piano + (selected.Length == 1 ? ":4 c4 r r r" : ":4 (c4 e4) r r r"));

        ApplyAndUndo(screen, BuildOn(screen, 1, ChordVoicing.GuitarShape, selected).Command!);

        Assert.Equal(expected, Pitches(screen));
    }

    [Fact]
    public void BuildChord_InTheFirstInversionOnAGuitar_RemovesNoNoteTwice()
    {
        var screen = GuitarOf(":4 (3.5 2.4) r r r");
        var result = BuildOn(screen, 1, ChordVoicing.GuitarShape, 48, 52);

        string message = result.Command is { } command ? screen.Apply(command).Message : result.Refusal;

        Assert.DoesNotContain("There is no note to remove", message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(new[] { 60 }, "60 64 67")]
    [InlineData(new[] { 60, 64 }, "60 64 67 68 71")]
    public void BuildChord_AddsOnlyTheNotesTheBeatDoesNotHold(int[] selected, string expected)
    {
        var screen = ScreenOf(Piano + ":4 (c4 e4) r r r");

        ApplyAndUndo(screen, BuildOn(screen, selected).Command!);

        Assert.Equal(expected, Pitches(screen));
    }

    [Fact]
    public void BuildChord_OnAPowerChord_MovesTheFifthToTheChordsString()
    {
        var screen = GuitarOf(":4 (3.5 5.4) r r r");

        ApplyAndUndo(screen, BuildOn(screen, 0, ChordVoicing.Close, 48).Command!);

        var places = BeatsOf(screen, 0)[0].Notes.Select(note => ((int)note.String, (int)note.Fret)).Order();
        Assert.Equal([(2, 3), (3, 2), (4, 0)], places);
    }

    [Fact]
    public void BuildChord_LeavesABentNoteOnItsString()
    {
        var screen = GuitarOf(":4 (3.5 5.4{b (0 4)}) r r r");

        ApplyAndUndo(screen, BuildOn(screen, 48).Command!);

        var bent = BeatsOf(screen, 0)[0].Notes.Single(note => note.HasBend);
        Assert.Equal((3, 5), ((int)bent.String, (int)bent.Fret));
        Assert.Contains(NotesOf(screen), note => note.Pitch == 52);
    }

    [Fact]
    public void BuildChord_WhenTheChordIsThere_SaysSo()
    {
        var screen = ScreenOf(Piano + ":4 (c4 e4 g4) r r r");

        Assert.Equal("The chord is there already.", BuildOn(screen, 60).Refusal);
    }

    [Fact]
    public void TheStamp_OnABeatWithOneNoteOfTheChord_AddsTheOthers()
    {
        var screen = ScreenOf(Piano + ":4 e4 r r r");

        var edit = RollChordStamp.StampEdit(
            screen.Score.Tracks[0].Staves[0], ModelOf(screen), 0, Quarter, 60, RollChordStamp.DefaultType, 0, ChordVoicing.GuitarShape, 240, default);
        ApplyAndUndo(screen, edit!.Command);

        Assert.Equal("60 64 67", Pitches(screen));
    }

    [Fact]
    public void TheCursorsChordName_CountsTheNotesWrittenThere_AlsoWhenTheySoundLater()
    {
        var screen = ScreenOf(Piano + ":4 (c4 e4 g4 bb4) r r r");
        SetOffsets(screen, 0, 0, -6, 4, 60);

        Assert.Equal("C7", RollChordNames.NameAtCursor(ModelOf(screen), 0, 0));
    }

    [Fact]
    public void TheCursorsChordName_LeavesOutANoteThatRingsOnFromBefore()
    {
        var screen = ScreenOf(Piano + ":4 f#4 (c4 e4 g4) r r");
        SetOffsets(screen, 0, 20);

        Assert.Equal("C", RollChordNames.NameAtCursor(ModelOf(screen), Quarter, 0));
    }
}
