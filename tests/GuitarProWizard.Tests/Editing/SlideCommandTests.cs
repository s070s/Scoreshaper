using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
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
        Assert.Equal("Skipped 1 beat with no next note on the same string to slide to: bar 2 beat 1. Write the note to slide to after it, or choose a slide in or out.", partly.Message);
        AssertRefused(Song(Notes), Slide(SlideKind.Shift, (1, 0)), "Skipped 1 beat with no next note on the same string to slide to: bar 2 beat 1. Write the note to slide to after it, or choose a slide in or out.");
        Assert.Equal(SlideOutType.None, NoteAt(mixed, 1, 0).SlideOutType);
    }
}
