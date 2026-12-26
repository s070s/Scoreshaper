using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

public class SlideCommandTests
{
    // Frets 5 and 7 on the lowest string in bar 1, fret 9 in bar 2.
    private const string Notes = "5.6 7.6 r.2 | 9.6.1 |";

    internal static SlideCommand Slide(SlideKind kind, params (int Bar, int Beat)[] places) =>
        new([.. (places.Length == 0 ? [(0, 0)] : places).Select(place => new SelectedItem(Beat(place.Bar, place.Beat), null))], kind);

    private static Note NoteAt(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes[0];

    [Theory]
    [InlineData(SlideKind.Shift, SlideInType.None, SlideOutType.Shift)]
    [InlineData(SlideKind.Legato, SlideInType.None, SlideOutType.Legato)]
    [InlineData(SlideKind.InFromBelow, SlideInType.IntoFromBelow, SlideOutType.None)]
    [InlineData(SlideKind.InFromAbove, SlideInType.IntoFromAbove, SlideOutType.None)]
    [InlineData(SlideKind.OutDown, SlideInType.None, SlideOutType.OutDown)]
    [InlineData(SlideKind.OutUp, SlideInType.None, SlideOutType.OutUp)]
    public void Run_SetsTheMark_SavesInGuitarProAndMidi_AndUndoRestoresTheFile(SlideKind kind, SlideInType inType, SlideOutType outType)
    {
        var score = TestSongs.FromAlphaTex(Song(Notes));

        var command = Slide(kind);
        Assert.True(command.Apply(score).Success);

        var note = NoteAt(score, 0, 0);
        Assert.Equal(inType, note.SlideInType);
        Assert.Equal(outType, note.SlideOutType);
        Assert.Equal(kind is SlideKind.Shift or SlideKind.Legato ? NoteAt(score, 0, 1) : null, note.SlideTarget);
        var reopened = NoteAt(TestSongs.RoundTrip(score), 0, 0);
        Assert.Equal(inType, reopened.SlideInType);
        Assert.Equal(outType, reopened.SlideOutType);

        command.Undo(score);
        Assert.Equal(SlideOutType.None, NoteAt(score, 0, 0).SlideOutType);
        Assert.Null(NoteAt(score, 0, 1).SlideOrigin);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(Song(Notes)), Slide(kind));
        EditTestHelper.AssertSavesAsMidi(TestSongs.FromAlphaTex(Song(Notes)), Slide(kind));
    }

    [Fact]
    public void Run_ReplacesTheOutMarkKeepsTheInMark_AndNoneTakesBothOffAndUnlinksTheTarget()
    {
        var score = TestSongs.FromAlphaTex(Song(Notes));
        Assert.True(Slide(SlideKind.InFromBelow).Apply(score).Success);
        Assert.True(Slide(SlideKind.Shift).Apply(score).Success);
        Assert.True(Slide(SlideKind.OutUp).Apply(score).Success);

        var note = NoteAt(score, 0, 0);
        Assert.Equal(SlideInType.IntoFromBelow, note.SlideInType);
        Assert.Equal(SlideOutType.OutUp, note.SlideOutType);
        Assert.Null(note.SlideTarget);
        Assert.Null(NoteAt(score, 0, 1).SlideOrigin);

        Assert.True(Slide(SlideKind.Legato).Apply(score).Success);
        Assert.Same(note, NoteAt(score, 0, 1).SlideOrigin);
        Assert.True(Slide(SlideKind.None).Apply(score).Success);
        Assert.Equal(SlideInType.None, note.SlideInType);
        Assert.Equal(SlideOutType.None, note.SlideOutType);
        Assert.Null(NoteAt(score, 0, 1).SlideOrigin);
        Assert.False(Slide(SlideKind.None).Apply(score).Success);
    }

    [Fact]
    public void Run_SlidesToANoteInTheNextBar_AndSkipsAShiftWithNoNoteAfterIt_NamingTheBeat()
    {
        var score = TestSongs.FromAlphaTex(Song(Notes));

        var result = Slide(SlideKind.Shift, (0, 1)).Apply(score);
        Assert.True(result.Success, result.Message);
        Assert.Same(NoteAt(score, 1, 0), NoteAt(score, 0, 1).SlideTarget);
        Assert.Equal(SlideOutType.Shift, TestSongs.RoundTrip(score).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0].SlideOutType);

        var mixed = TestSongs.FromAlphaTex(Song(Notes));
        var partly = Slide(SlideKind.Legato, (0, 0), (1, 0)).Apply(mixed);
        Assert.True(partly.Success, partly.Message);
        Assert.Equal("Skipped 1 beat with no next note on the same string to slide to: bar 2, beat 1. Write the note to slide to after it, or choose a slide in or out.", partly.Message);
        AssertRefused(Song(Notes), Slide(SlideKind.Shift, (1, 0)), "Skipped 1 beat with no next note on the same string to slide to: bar 2, beat 1. Write the note to slide to after it, or choose a slide in or out.");
        Assert.Equal(SlideOutType.None, NoteAt(mixed, 1, 0).SlideOutType);
    }

    // A legato slide goes from the last note of bar 1 to the first note of bar 2.
    private const string SlideIntoNextBar = "r r r 5.6 | 9.6 r r r | r r r r |";

    // The MIDI of the open song must be what the saved and reopened song plays.
    private static void AssertSoundsAsReopened(Score score) => Assert.Equal(MidiWriter.ToBytes(TestSongs.RoundTrip(score)), MidiWriter.ToBytes(score));

    private static void AssertLinked(Score score, Note origin, Note target)
    {
        Assert.Same(target, origin.SlideTarget);
        Assert.Same(origin, target.SlideOrigin);
        AssertSoundsAsReopened(score);
    }

    private static IEditCommand DeleteFirstNote(string way) => way switch
    {
        "note" => new DeleteSelectionCommand([new SelectedItem(Beat(0, 3), 1)]),
        "beat" => new DeleteSelectionCommand([new SelectedItem(Beat(0, 3), null)]),
        "cut" => new CutCommand([new SelectedItem(Beat(0, 3), null)]),
        _ => new DeleteBarsCommand(0, 0),
    };

    [Theory]
    [InlineData(1, "note")]
    [InlineData(1, "beat")]
    [InlineData(1, "cut")]
    [InlineData(1, "bar")]
    [InlineData(2, "note")]
    [InlineData(2, "beat")]
    [InlineData(2, "cut")]
    [InlineData(2, "bar")]
    public void DeletingTheFirstNoteOfALegatoSlide_LeavesTheTargetAudible_AndUndoBringsTheSlideBack(int targetBar, string way)
    {
        var score = TestSongs.FromAlphaTex(Song(SlideIntoNextBar));
        Assert.True(Slide(SlideKind.Legato, (0, 3)).Apply(score).Success);
        // A slide gets two bars on only by a bar put in between: the Slide command refuses one, and opening a file does not link it.
        if (targetBar == 2)
        {
            Assert.True(new InsertBarsCommand(1, 1).Apply(score).Success);
        }

        var target = NoteAt(score, targetBar, 0);
        Assert.Same(target, NoteAt(score, 0, 3).SlideTarget);
        var before = EditTestHelper.SavedContent(score);
        var command = DeleteFirstNote(way);

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Null(target.SlideOrigin);
        AssertSoundsAsReopened(score);

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Same(target, NoteAt(score, 0, 3).SlideTarget);
        Assert.Same(NoteAt(score, 0, 3), target.SlideOrigin);
        if (targetBar == 1)
        {
            AssertSoundsAsReopened(score);
        }
    }

    [Theory]
    [InlineData("{ss}")]
    [InlineData("{sl}")]
    public void DeletingTheTargetOfASlide_TakesTheSlideOff_AndUndoBringsItBack(string mark)
    {
        var score = TestSongs.FromAlphaTex(Song($"5.6{mark} 9.6 r.2 |"));
        var origin = NoteAt(score, 0, 0);
        var command = new DeleteSelectionCommand([new SelectedItem(Beat(0, 1), 1)]);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(command.Apply(score).Success);

        Assert.Null(origin.SlideTarget);
        Assert.Equal(SlideOutType.None, origin.SlideOutType);
        AssertSoundsAsReopened(score);

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        AssertLinked(score, origin, NoteAt(score, 0, 1));
    }

    [Fact]
    public void ANoteTypedInBetween_BecomesTheTargetOfTheSlide_AndUndoLinksTheOldOneAgain()
    {
        var score = TestSongs.FromAlphaTex(Song("5.6{sl} r 9.6 r |"));
        var origin = NoteAt(score, 0, 0);
        var oldTarget = NoteAt(score, 0, 2);
        var command = new SetFretCommand(Beat(0, 1), 1, 7);

        Assert.True(command.Apply(score).Success);

        AssertLinked(score, origin, NoteAt(score, 0, 1));
        Assert.Null(oldTarget.SlideOrigin);

        command.Undo(score);
        AssertLinked(score, origin, oldTarget);
    }

    [Fact]
    public void ATargetMovedToAnotherString_IsNoTargetAnyMore_AndUndoBringsTheSlideBack()
    {
        var score = TestSongs.FromAlphaTex(Song("5.6{ss} 9.6 r.2 |"));
        var origin = NoteAt(score, 0, 0);
        var command = MoveNoteCommand.ToOtherString(Beat(0, 1), 1, 2, 4);

        Assert.True(command.Apply(score).Success);

        Assert.Null(origin.SlideTarget);
        AssertSoundsAsReopened(score);

        command.Undo(score);
        AssertLinked(score, origin, NoteAt(score, 0, 1));
    }

    [Fact]
    public void DeletingTheBarWithTheTarget_TakesTheSlideOff_AndUndoBringsItBack()
    {
        var score = TestSongs.FromAlphaTex(Song("r r r 5.6{ss} | 9.6 r r r | r r r r |"));
        var origin = NoteAt(score, 0, 3);
        var command = new DeleteBarsCommand(1, 1);
        var before = EditTestHelper.SavedContent(score);

        Assert.True(command.Apply(score).Success);

        Assert.Null(origin.SlideTarget);
        AssertSoundsAsReopened(score);

        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        AssertLinked(score, origin, NoteAt(score, 1, 0));
    }

    [Theory]
    [InlineData("{ss}")]
    [InlineData("{sl}")]
    public void ChangingTheTargetsFretAndUndo_KeepsTheSlideOnTheNoteOfTheSong(string mark)
    {
        var score = TestSongs.FromAlphaTex(Song($"r r r 5.6{mark} | 9.6 r r r |"));
        var command = new SetFretCommand(Beat(1, 0), 1, 11);
        Assert.True(command.Apply(score).Success);
        AssertLinked(score, NoteAt(score, 0, 3), NoteAt(score, 1, 0));

        command.Undo(score);

        Assert.Equal(9, NoteAt(score, 1, 0).Fret);
        AssertLinked(score, NoteAt(score, 0, 3), NoteAt(score, 1, 0));
    }

    [Fact]
    public void ASlideWithoutStrings_ThatFinishingWouldNotFind_StaysUntilItsTargetIsDeleted_AndUndoLinksItAgain()
    {
        // As the MusicXML reader does: it links the notes itself, here past the note in between.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"P\" \\instrument piano :4 C4 D4 E4 r |");
        var origin = NoteAt(score, 0, 0);
        var target = NoteAt(score, 0, 2);
        origin.SlideOutType = SlideOutType.Legato;
        origin.SlideTarget = target;
        target.SlideOrigin = origin;

        BarRules.Finish(score.Tracks[0].Staves[0].Bars);

        Assert.Same(target, origin.SlideTarget);
        Assert.Same(origin, target.SlideOrigin);
        var command = DeleteBeatsCommand.LeaveRests([Beat(0, 2)]);
        Assert.True(command.Apply(score).Success);
        Assert.Null(origin.SlideTarget);
        Assert.Equal(SlideOutType.None, origin.SlideOutType);

        command.Undo(score);
        Assert.Same(target, origin.SlideTarget);
        Assert.Same(origin, target.SlideOrigin);
        Assert.Equal(SlideOutType.Legato, origin.SlideOutType);
    }

    // ----- Slides over a tie -----

    private const string HeldThenHigher = "5.3.4 -.3.4 7.3.4 r.4 |";

    private static List<SlideOutType> SlideOuts(Score score) =>
        [.. Enumerable.Range(0, 3).Select(beat => NoteAt(score, 0, beat).SlideOutType)];

    [Theory]
    [InlineData(SlideKind.Legato, SlideOutType.Legato, 0)]
    [InlineData(SlideKind.Legato, SlideOutType.Legato, 1)]
    [InlineData(SlideKind.Shift, SlideOutType.Shift, 0)]
    public void Run_SlidesFromTheLastPartOfAHeldNote_AndNoneTakesItOffFromEitherPart(SlideKind kind, SlideOutType outType, int selected)
    {
        var score = TestSongs.FromAlphaTex(Song(HeldThenHigher));
        EditTestHelper.AssertUndoRestoresBytes(score, Slide(kind, (0, selected)));

        var result = Slide(kind, (0, selected)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([SlideOutType.None, outType, SlideOutType.None], SlideOuts(score));
        Assert.Same(NoteAt(score, 0, 2), NoteAt(score, 0, 1).SlideTarget);
        Assert.Equal(outType, RollModel.Build(score, 0, 0).NotesInBar(0)[0].SlideOut);
        Assert.True(Slide(SlideKind.None, (0, 1 - selected)).Apply(score).Success);
        Assert.Equal([SlideOutType.None, SlideOutType.None, SlideOutType.None], SlideOuts(score));
    }

    [Fact]
    public void Run_TakesOffASlideAFileHasOnTheFirstPart()
    {
        var score = TestSongs.FromAlphaTex(Song(HeldThenHigher));
        NoteAt(score, 0, 0).SlideOutType = SlideOutType.Legato;

        var result = Slide(SlideKind.None, (0, 1)).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal([SlideOutType.None, SlideOutType.None, SlideOutType.None], SlideOuts(score));
    }
}
