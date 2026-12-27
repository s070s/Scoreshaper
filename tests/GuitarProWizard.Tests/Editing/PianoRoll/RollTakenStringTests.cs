using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// A moved, copied or pasted note whose string is taken goes to another one (R18-X08-003), and a note that needs a string keeps off the one the
/// other voice sounds on (R18-VX04-002). Places are "fret.string" as in alphaTex: string 1 is the highest.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class RollTakenStringTests
{
    private const int Quarter = 960;
    private const int G3 = 55;
    private const int D3 = 50;
    private const int C4 = 60;
    private const int CSharp4 = 61;
    private const int StringThree = 4; // alphaTab counts from the lowest string
    private const string Header = "\\title \"T\" . ";
    private const string OneNotWritten = "1 note was not written twice, because the same note was there already.";
    private static readonly RollKeyContext Context = new(0, 0, 0, false, 240, false);

    private static EditorScreen Open(string bars) =>
        new(new EditorSong(TestSongs.FromAlphaTex(Header + bars), "", SongPlace.New, [], []));

    private static RollModel ModelOf(EditorScreen screen, int track = 0) => RollModel.Build(screen.Score, track, 0);

    private static string Places(EditorScreen screen, int beat, int bar = 0, int track = 0)
    {
        var notes = screen.Score.Tracks[track].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes;
        return string.Join(" ", notes.OrderByDescending(note => note.String).Select(note => $"{(int)note.Fret}.{7 - (int)note.String}"));
    }

    private static List<SelectedItem> ItemsAt(EditorScreen screen, long start, int track = 0) =>
        [.. ModelOf(screen, track).NotesInBar((int)(start / (4 * Quarter))).Where(note => !note.IsFaint && note.WrittenStart == start).Select(note => note.Item)];

    private static RollAction? Drag(EditorScreen screen, long from, int pitch, long to, RollModifiers modifiers = RollModifiers.None)
    {
        var model = ModelOf(screen);
        var view = new RollViewport { Width = 900, Height = 400 };
        view.SetSong(model.Time);
        view.BeatWidth = 96;
        view.RowHeight = 14;
        view.TopPitch = 70;
        var gestures = new RollGestures(model, view) { Tool = RollTool.Pencil, GridStepTicks = 480, PencilTicks = Quarter };
        double row = view.YOf(pitch) + (view.RowHeight / 2);
        double fromX = view.XOf(from) + 48;
        double toX = view.XOf(to) + 48;
        gestures.Press(fromX, row, RollButton.Left, modifiers, 1);
        gestures.Move((fromX + toX) / 2, row, modifiers);
        gestures.Move(toX, row, modifiers);
        gestures.Release(toX, row);
        return gestures.Finished;
    }

    private static RollChangeCommand DragCommand(EditorScreen screen, long from, int pitch, long to, RollModifiers modifiers = RollModifiers.None) =>
        Assert.IsType<RollChangeCommand>(Assert.IsType<RollEdit>(Drag(screen, from, pitch, to, modifiers)).Command);

    private static void Apply(EditorScreen screen, IEditCommand command)
    {
        EditTestHelper.AssertUndoRestoresBytes(screen.Score, command);
        var result = screen.Apply(command);
        Assert.True(result.Success, result.Message);
    }

    private static void AssertRefused(EditorScreen screen, IEditCommand command, string words)
    {
        var before = EditTestHelper.SavedContent(screen.Score);

        var result = screen.Apply(command);

        Assert.False(result.Success);
        Assert.Contains(words, result.Message);
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ANoteDraggedOntoItsTakenString_GoesToAnotherString_AndTheNoteThereStays()
    {
        var screen = Open(":4 0.3 5.3 r r |");

        Apply(screen, DragCommand(screen, Quarter, C4, 0));

        Assert.Equal("1.2 0.3", Places(screen, 0));
        Assert.Equal("", Places(screen, 1));
    }

    [Fact]
    public void ANoteCopiedByShiftDragOntoItsTakenString_GoesToAnotherString()
    {
        var screen = Open(":4 0.3 5.3 r r |");

        Apply(screen, DragCommand(screen, Quarter, C4, 0, RollModifiers.Shift));

        Assert.Equal("1.2 0.3", Places(screen, 0));
        Assert.Equal("5.3", Places(screen, 1));
    }

    [Fact]
    public void ADragThatEndsWhereItBegan_IsNoEdit()
    {
        var screen = Open(":4 0.3 5.3 r r |");

        Assert.IsNotType<RollEdit>(Drag(screen, Quarter, C4, Quarter));
    }

    [Fact]
    public void ACopiedChord_PastedOntoABeatWithOneTakenString_IsWritten()
    {
        var screen = Open(":4 (5.3 5.2) 0.3 r r |");
        var copied = RollOperations.Copy(screen.Score, ModelOf(screen), ItemsAt(screen, 0));

        Apply(screen, RollOperations.PasteAt(ModelOf(screen), copied, Quarter).Command!);

        Assert.Equal("5.2 0.3 10.4", Places(screen, 1));
    }

    [Fact]
    public void APasteOverANoteThatStandsThereAlready_WritesTheOthers_AndCountsOne()
    {
        var screen = Open(":4 (5.3 5.2) 5.3 r r |");
        var copied = RollOperations.Copy(screen.Score, ModelOf(screen), ItemsAt(screen, 0));

        var made = RollOperations.PasteAt(ModelOf(screen), copied, Quarter);
        Apply(screen, made.Command!);

        Assert.Equal((1, OneNotWritten), (made.Joined, made.Skipped));
        Assert.Equal("5.2 5.3", Places(screen, 1));
    }

    [Theory]
    [InlineData("after")]
    [InlineData("repeat")]
    public void DuplicateAndRepeat_LeaveOutTheNoteThatStandsThere_AndCountIt(string tool)
    {
        var screen = Open(":4 (5.3 5.2) r r r | 5.3 r r r |");
        var items = ItemsAt(screen, 0);

        var made = tool == "after"
            ? RollOperations.DuplicateAfter(screen.Score, ModelOf(screen), items, Quarter)
            : RollOperations.Repeat(screen.Score, ModelOf(screen), items, 1, Quarter);
        Assert.False(made.IsRefused, made.Refusal);
        Apply(screen, made.Command!);

        Assert.Equal((1, OneNotWritten), (made.Joined, made.Skipped));
        Assert.Equal("5.2 5.3", Places(screen, 0, bar: 1));
    }

    [Fact]
    public void ADuplicateWhereEveryNoteIsThere_ChangesNothingAndSaysSo()
    {
        var screen = Open(":4 5.3 r r r | 5.3 r r r |");

        var made = RollOperations.DuplicateAfter(screen.Score, ModelOf(screen), ItemsAt(screen, 0), Quarter);

        Assert.True(made.IsRefused);
        Assert.Equal("These notes are there already.", made.Refusal);
    }

    [Theory]
    [InlineData("5.3", "5.3", OneNotWritten)]
    [InlineData("0.3", "1.2 0.3", "")]
    public void MoveToTrack_LeavesOutTheSameNote_AndMovesOffATakenString(string there, string expected, string sentence)
    {
        var screen = Open("\\track \"A\" :4 5.3 r r r | \\track \"B\" :4 " + there + " r r r |");

        var made = RollOperations.MoveToTrack(screen.Score, ModelOf(screen), ItemsAt(screen, 0), 1);
        Assert.True(made.Command is not null, made.Refusal);
        Apply(screen, made.Command!);

        Assert.Equal(sentence, made.Skipped);
        Assert.Equal("", Places(screen, 0));
        Assert.Equal(expected, Places(screen, 0, track: 1));
    }

    [Fact]
    public void ANoteWithNoFreeStringOnASixNoteChord_IsRefused_AndNothingChanges()
    {
        var screen = Open(":4 (0.1 0.2 0.3 0.4 0.5 0.6) 5.3 r r |");

        AssertRefused(screen, DragCommand(screen, Quarter, C4, 0), "cannot be played on a free string of this track");
    }

    [Fact]
    public void ANoteDraggedOntoTheSameNote_IsRefusedAsBefore()
    {
        var screen = Open(":4 5.3 5.3 r r |");

        AssertRefused(screen, DragCommand(screen, Quarter, C4, 0), "Two notes of one chord would be on string 3");
    }

    [Fact]
    public void MoveToStringOntoATakenString_IsRefusedAsBefore()
    {
        var screen = Open(":4 (0.3 1.2) r r r |");
        var model = ModelOf(screen);
        var item = model.NotesInBar(0).Single(note => note.Pitch == C4).Item;

        var edit = RollStrings.MoveToString(model, RollStrings.ViewOf(screen.Score.Tracks[0].Staves[0]), [item], Context, StringThree);

        if (edit.Command is not { } command)
        {
            Assert.Contains("String 3", edit.Message);
            return;
        }

        AssertRefused(screen, command, "Two notes of one chord would be on string 3");
    }

    [Fact]
    public void ShiftArrowPastATakenString_KeepsTheStringOfTheNote()
    {
        var screen = Open(":4 5.3 0.3 r r |");

        var edit = RollKeyEdits.MoveInTime(ModelOf(screen), ItemsAt(screen, 0), Context, 1, byBeat: true);
        if (edit.Command is { } command)
        {
            screen.Apply(command);
        }

        var places = Enumerable.Range(0, screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count).Select(beat => Places(screen, beat)).ToList();
        Assert.Contains(places, beat => beat.Contains("5.3", StringComparison.Ordinal));
        Assert.DoesNotContain(places, beat => beat.Contains("1.2", StringComparison.Ordinal));
    }

    [Fact]
    public void AHarmonicDraggedOntoItsTakenString_IsRefusedAsBefore()
    {
        var screen = Open(":4 0.3 12.3 r r |");
        var harmonic = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];
        harmonic.HarmonicType = HarmonicType.Natural;
        harmonic.HarmonicValue = 12;
        int pitch = ModelOf(screen).NotesInBar(0).Single(note => note.IsHarmonic).Pitch;

        AssertRefused(screen, DragCommand(screen, Quarter, pitch, 0), "Two notes of one chord would be on string 3");
    }

    [Fact]
    public void AMovedHarmonic_KeepsItsString_AlsoWhenTheNoteWithItFindsNone()
    {
        // The target has only strings 1 and 3 free; the G3 that moves with the harmonic can only be played on string 3, where the harmonic is.
        var screen = Open(":4 (0.2 0.4 0.5 0.6) (12.3 5.4) r r |");
        var harmonic = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes.Single(note => (int)note.String == StringThree);
        harmonic.HarmonicType = HarmonicType.Natural;
        harmonic.HarmonicValue = 12;
        var moved = ModelOf(screen).NotesInBar(0).Where(note => note.WrittenStart == Quarter)
            .Select(note => new RollNoteChange(0, Quarter, Quarter, note.Pitch, note.Item, note.StringNumber) { IsStringKept = true })
            .ToList();
        var command = new RollChangeCommand(0, 0, 0, ItemsAt(screen, Quarter), moved, "Move notes");

        AssertRefused(screen, command, "cannot be played on a free string of this track");
    }

    [Fact]
    public void AHarmonicOfAChordMovedToAUkulele_GivesUpItsStringToANoteThatNeedsIt()
    {
        var screen = Open("\\track \"A\" :1 (12.1 5.2 5.3) | \\track \"B\" \\tuning A4 E4 C4 G4 :1 r |");
        var harmonic = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes.Single(note => (int)note.Fret == 12);
        harmonic.HarmonicType = HarmonicType.Natural;
        harmonic.HarmonicValue = 12;

        var made = RollOperations.MoveToTrack(screen.Score, ModelOf(screen), ItemsAt(screen, 0), 1);
        Assert.True(made.Command is not null, made.Refusal);
        Apply(screen, made.Command!);

        Assert.Equal(3, screen.Score.Tracks[1].Staves[0].Bars[0].Voices[0].Beats[0].Notes.Count);
    }

    [Fact]
    public void ADeadNoteDraggedOntoATakenString_GoesToTheNearestFreeString()
    {
        var screen = Open(":4 3.5 5.5{x} r r |");
        int pitch = ModelOf(screen).NotesInBar(0).Single(note => note.IsDead).Pitch;

        Apply(screen, DragCommand(screen, Quarter, pitch, 0));

        Assert.Equal("3.5 0.6", Places(screen, 0));
    }

    [Fact]
    public void APasteOfARiffOnItself_IsLeftOutAndCounted()
    {
        var screen = Open(":4 (5.3 5.2) 0.3 r r |");
        var copied = RollOperations.Copy(screen.Score, ModelOf(screen), ItemsAt(screen, 0));

        var made = RollOperations.PasteAt(ModelOf(screen), copied, 0);

        Assert.Equal((2, "These notes are there already."), (made.Joined, made.Refusal));
    }

    [Fact]
    public void AMutedNoteThatDidNotChange_KeepsItsString()
    {
        var screen = Open(":4 3.5{x} 5.5 r r |");

        Apply(screen, DragCommand(screen, Quarter, D3, 0));

        Assert.Equal("0.4 3.5", Places(screen, 0));
    }

    [Fact]
    public void ANoteThatMovesOffItsString_LosesItsHammerOn_AndSaysSo()
    {
        var screen = Open(":4 0.3 r 5.3{h} 7.3 |");
        var command = DragCommand(screen, 2 * Quarter, C4, 0);

        Apply(screen, command);

        Assert.Equal("1.2 0.3", Places(screen, 0));
        Assert.Contains(LooseJoins.Sentence(1), command.Notice);
    }

    // ----- The other voice -----

    // Voice 1 plays with the hand at the sixth fret; voice 2 gives the second beat.
    private const string HandAtSix = "\\track \"A\" :4 6.4 r r r | r.1 | \\voice ";

    [Theory]
    [InlineData(":4 r 4.3 r r |", "2.2")]
    [InlineData(":1 4.3 |", "2.2")]
    [InlineData(":4 r (0.1 0.2 4.3 0.4 0.5 0.6) r r |", "6.3")]
    public void ADrawnNote_KeepsOffTheStringTheOtherVoiceSoundsOn_WhileAnotherPlaysIt(string secondVoice, string expected)
    {
        var screen = Open(HandAtSix + secondVoice);

        Apply(screen, new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(Quarter, Quarter, Quarter, CSharp4)], "Add note"));

        Assert.Equal(expected, Places(screen, 1));
    }

    [Fact]
    public void ARecordedNote_KeepsOffTheStringOfTheOtherVoice()
    {
        var screen = Open(HandAtSix + ":4 r 4.3 r r |");
        var played = new RecordedNote(CSharp4, 90, Quarter, Quarter, Quarter, Quarter);

        Apply(screen, new RollRecordTakeCommand(0, 0, 0, new RollTake(Quarter, 2 * Quarter, [played], []), 240));

        Assert.Equal("2.2", Places(screen, 1));
    }

    [Fact]
    public void ADraggedNote_TakesTheStringNeitherVoiceUses()
    {
        var screen = Open("\\track \"A\" :4 0.3 5.3 r r | r.1 | \\voice :4 3.2 r r r |");

        Apply(screen, DragCommand(screen, Quarter, C4, 0));

        Assert.Equal("0.3 10.4", Places(screen, 0));
    }

    [Fact]
    public void APastedNote_TakesTheStringNeitherVoiceUses()
    {
        var screen = Open("\\track \"A\" :4 5.3 0.3 r r | r.1 | \\voice :4 r 3.2 r r |");
        var copied = RollOperations.Copy(screen.Score, ModelOf(screen), ItemsAt(screen, 0));

        Apply(screen, RollOperations.PasteAt(ModelOf(screen), copied, Quarter).Command!);

        Assert.Equal("0.3 10.4", Places(screen, 1));
        Assert.Equal(G3, ModelOf(screen).NotesInBar(0).Where(note => !note.IsFaint && note.WrittenStart == Quarter).Min(note => note.Pitch));
    }
}
