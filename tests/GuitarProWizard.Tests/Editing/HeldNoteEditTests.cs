using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A typed fret, a harmonic and a trill on held notes (R11-M07-002, R7-H10-004). Fret 14 on the G string is pitch 69.</summary>
[Collection(AlphaTabCollection.Name)]
public class HeldNoteEditTests
{
    private const int GString = 4;
    private const int DString = 3;
    private const int ThreeParts = 3;

    private static string BentTie => Song("14.3{b (0 4)} -.3{b (4 4)} -.3{b (4 0)} r |");

    private static string TiedOverTheBar => Song("5.6.2 12.3.2 | -.3.2 -.3.2 |");

    private static Beat BeatOf(Score score, int bar, int beat) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat];

    private static int BendPointsOf(Score score, int beat, int stringNumber = GString) => BeatOf(score, 0, beat).GetNoteOnString(stringNumber)!.BendPoints?.Count ?? 0;

    private static Score Applied(string song, IEditCommand command)
    {
        var score = TestSongs.FromAlphaTex(song);
        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), command);
        return score;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TypedFret_OnAHeldPartOfABentNote_TakesTheCarriedBendOff_AndTheFirstKeepsItsBend(int beat)
    {
        var score = Applied(BentTie, new SetFretCommand(Beat(0, beat), GString, 12));

        Assert.Equal(0, BendPointsOf(score, beat));
        Assert.NotEqual(0, BendPointsOf(score, 0));
    }

    [Fact]
    public void TypedFret_OnTheFirstNoteOfTheTie_KeepsEveryBend()
    {
        var score = Applied(BentTie, new SetFretCommand(Beat(0, 0), GString, 12));

        Assert.All(Enumerable.Range(0, ThreeParts), beat => Assert.NotEqual(0, BendPointsOf(score, beat)));
    }

    [Fact]
    public void TheSameFretTypedAgain_AndAnotherStringAtThatPitch_KeepTheBend()
    {
        var same = Applied(BentTie, new SetFretCommand(Beat(0, 1), GString, 14));
        var moved = Applied(BentTie, MoveNoteCommand.ToOtherString(Beat(0, 1), GString, DString, 19));

        Assert.NotEqual(0, BendPointsOf(same, 1));
        Assert.NotEqual(0, BendPointsOf(moved, 1, DString));
    }

    [Fact]
    public void FretAndPitchOfDetails_TakeTheCarriedBendOffToo()
    {
        var fret = Applied(BentTie, MoveNoteCommand.ToFret(Beat(0, 1), GString, 12));
        var pitch = Applied(BentTie, new SetPitchCommand(Beat(0, 1), 67, GString));
        var name = Applied(BentTie, new SetNotePitchCommand([new SelectedItem(Beat(0, 1), GString)], 7, null));

        Assert.Equal(0, BendPointsOf(fret, 1));
        Assert.Equal(0, BendPointsOf(pitch, 1));
        Assert.Equal(0, BendPointsOf(name, 1));
    }

    [Fact]
    public void AHeldNoteWhoseBendStartsAtThePitch_KeepsIt()
    {
        var score = Applied(Song("14.3{b (0 4)} -.3{b (0 4)} r.2 |"), new SetFretCommand(Beat(0, 1), GString, 12));

        Assert.NotEqual(0, BendPointsOf(score, 1));
    }

    [Theory]
    [InlineData("14.3{tb (0 -4)} -.3{tb (-4 -4)} r.2 |", 0)]
    [InlineData("(14.3 7.4){tb (0 -4)} (-.3 -.4){tb (-4 -4)} r.2 |", 2)]
    public void TheWhammyBar_GoesWithTheTypedNote_UnlessAnotherNoteOfTheChordIsStillHeld(string bars, int pointsLeft)
    {
        var score = Applied(Song(bars), new SetFretCommand(Beat(0, 1), GString, 12));

        Assert.Equal(pointsLeft, BeatOf(score, 0, 1).WhammyBarPoints?.Count ?? 0);
    }

    private static List<Note> TiedParts(Score score) => [BeatOf(score, 0, 1).Notes[0], BeatOf(score, 1, 0).Notes[0], BeatOf(score, 1, 1).Notes[0]];

    [Fact]
    public void Harmonic_FromOneHeldPart_IsSetOnTheWholeTie_KeptByASave_AndTakenOffAgain()
    {
        var items = new[] { new SelectedItem(Beat(1, 0), null) };
        var score = Applied(TiedOverTheBar, new HarmonicCommand(items, HarmonicType.Natural));

        Assert.All(TiedParts(score), note => Assert.Equal(HarmonicType.Natural, note.HarmonicType));
        var reopened = TiedParts(TestSongs.RoundTrip(score));
        Assert.All(reopened, note => Assert.Equal((HarmonicType.Natural, 12.0), (note.HarmonicType, note.Fret)));
        Assert.All(reopened.Skip(1), note => Assert.True(note.IsTieDestination));

        var again = new HarmonicCommand(items, HarmonicType.Natural).Apply(score);
        Assert.False(again.Success);
        Assert.True(new HarmonicCommand([new SelectedItem(Beat(1, 1), null)], HarmonicType.None).Apply(score).Success);
        Assert.All(TiedParts(score), note => Assert.Equal(HarmonicType.None, note.HarmonicType));
    }

    [Fact]
    public void Harmonic_OnAChordWithOneNoteHeld_LeavesTheOtherBeatsNotesOfTheHeldChordAlone()
    {
        var score = Applied(Song("(12.3 7.4).2 (-.3 7.4).2 |"), new HarmonicCommand([new SelectedItem(Beat(0, 1), null)], HarmonicType.Natural));

        Assert.Equal(HarmonicType.Natural, BeatOf(score, 0, 0).GetNoteOnString(GString)!.HarmonicType);
        Assert.Equal(HarmonicType.None, BeatOf(score, 0, 0).GetNoteOnString(DString)!.HarmonicType);
        Assert.Equal(HarmonicType.Natural, BeatOf(score, 0, 1).GetNoteOnString(DString)!.HarmonicType);
    }

    [Fact]
    public void RollHarmonic_GoesOnTheWholeTie_AndOffAgain()
    {
        var score = TestSongs.FromAlphaTex(Song("12.3.2 -.3.2 |"));
        var items = new[] { new SelectedItem(Beat(0, 0), GString) };

        Assert.True(new RollMarkCommand(items, RollMark.NaturalHarmonic, true).Apply(score).Success);
        Assert.All(Enumerable.Range(0, 2), beat => Assert.Equal(HarmonicType.Natural, BeatOf(score, 0, beat).Notes[0].HarmonicType));

        Assert.True(new RollMarkCommand(items, RollMark.AnyHarmonic, false).Apply(score).Success);
        Assert.All(Enumerable.Range(0, 2), beat => Assert.Equal(HarmonicType.None, BeatOf(score, 0, beat).Notes[0].HarmonicType));
    }

    [Fact]
    public void Trill_FromTheHeldPart_IsWrittenOnEveryPart_AndTheRollTakesItOffAll()
    {
        var command = TrillCommandTests.Trill(TrillSecond.SemitoneUp, 0, Duration.Sixteenth, 1);
        var score = Applied(Song("12.3.2 -.3.2 |"), command);

        var parts = new[] { BeatOf(score, 0, 0).Notes[0], BeatOf(score, 0, 1).Notes[0] };
        Assert.All(parts, note => Assert.Equal((68.0, Duration.Sixteenth), (note.TrillValue, note.TrillSpeed)));
        var reopened = TestSongs.RoundTrip(score);
        Assert.True(BeatOf(reopened, 0, 1).Notes[0].IsTieDestination);
        Assert.All(Enumerable.Range(0, 2), beat => Assert.Equal(68.0, BeatOf(reopened, 0, beat).Notes[0].TrillValue));

        Assert.True(new RollMarkCommand([new SelectedItem(Beat(0, 0), GString)], RollMark.Trill, false).Apply(score).Success);
        Assert.All(parts, note => Assert.False(note.IsTrill));
    }
}
