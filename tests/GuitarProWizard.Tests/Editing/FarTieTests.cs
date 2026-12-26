using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Ties that reach over beats or into bars the edit does not take along.</summary>
public class FarTieTests
{
    private static Note NoteAt(Score score, int bar, int voice, int beat = 0) => score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats[beat].Notes[0];

    private static BeatPosition InBar(int bar) => new(0, 0, bar, 0, 0);

    private static IEditCommand VoiceChange(string way) => way switch
    {
        "remove" => new RemoveVoiceCommand(InBar(1), 1, 2),
        "copy" => new CopyVoiceCommand(0, 0, 1, 1, 1, 2, false),
        _ => new CopyVoiceCommand(0, 0, 1, 1, 1, 2, true),
    };

    [Fact]
    public void ATieOverABeatWithoutItsString_StaysThroughAnEdit_Undo_AndASave()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6 5.1 -.6 r |"));
        var held = NoteAt(score, 0, 0, 2);
        var command = new SetFretCommand(Beat(0, 1), 6, 7);
        Assert.True(held.IsTieDestination);

        Assert.True(command.Apply(score).Success);
        Assert.True(held.IsTieDestination);
        Assert.True(NoteAt(TestSongs.RoundTrip(score), 0, 0, 2).IsTieDestination);
        command.Undo(score);

        Assert.Same(NoteAt(score, 0, 0), held.TieOrigin);
    }

    [Fact]
    public void ANoteHeldOverAWholeBar_FollowsANewFretOfItsStart_AndUndo()
    {
        var score = TestSongs.FromAlphaTex(Song("3.6.1 | 5.1.1 | -.6.1 |"));
        var held = NoteAt(score, 2, 0);
        // Not a typed fret: that one takes the tie off by itself.
        var command = new TestEditCommand(0, 0, 0, beat => beat.Notes[0].Fret = 5, "Set fret 5");
        byte[] before = MidiWriter.ToBytes(score);

        Assert.True(command.Apply(score).Success);
        Assert.Equal(5, (int)held.Fret);
        command.Undo(score);

        Assert.Same(NoteAt(score, 0, 0), held.TieOrigin);
        Assert.Equal(before, MidiWriter.ToBytes(score));
    }

    [Theory]
    [InlineData("remove")]
    [InlineData("copy")]
    [InlineData("swap")]
    public void AVoiceChange_LetsGoOfANoteHeldInFromTheBarBefore_AndUndoTiesItAgain(string way)
    {
        const string song = "\\title \"T\" . 1.1.1 | 1.1.1 | \\voice 3.6.1 | -.6.1 |";
        var score = TestSongs.FromAlphaTex(song);
        var start = NoteAt(score, 0, 1);
        Assert.NotNull(start.TieDestination);

        var result = VoiceChange(way).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Null(start.TieDestination);
        Assert.Equal(MidiWriter.ToBytes(TestSongs.RoundTrip(score)), MidiWriter.ToBytes(score));
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), VoiceChange(way));
    }

    [Theory]
    [InlineData("remove")]
    [InlineData("copy")]
    [InlineData("swap")]
    public void AVoiceChange_StrikesTheNoteOfTheBarAfter_AndUndoTiesItAgain(string way)
    {
        const string song = "\\title \"T\" . 1.1.1 | 1.1.1 | 1.1.1 | \\voice 3.6.1 | 3.6.1 | -.6.1 |";
        var score = TestSongs.FromAlphaTex(song);
        var held = NoteAt(score, 2, 1);

        var result = VoiceChange(way).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.False(held.IsTieDestination);
        Assert.Null(NoteAt(score, 0, 1).TieDestination);
        EditTestHelper.AssertUndoRestoresBytes(TestSongs.FromAlphaTex(song), VoiceChange(way));
    }

    [Fact]
    public void ACopiedHeldNoteWhoseStartIsNotCopied_IsStruck()
    {
        const string song = "\\title \"T\" . 1.1.1 | 3.6.1 | 1.1.1 | \\voice r.1 | 3.6.1 | -.6.1 |";
        var score = TestSongs.FromAlphaTex(song);

        var result = new CopyVoiceCommand(0, 0, 2, 2, 2, 1, false).Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.False(NoteAt(score, 2, 0).IsTieDestination);
    }
}
