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

    [Fact]
    public void ATieIntoALongHeldNote_GivesEveryPartTheNewFret_AndUndoTheOldOne()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :1 5.3 | 3.3 | -.3 | -.3 | -.3 | -.3 | -.3 |");
        var command = new TieCommand([Beat(1, 0)]);
        int[] Frets() => [.. Enumerable.Range(1, 6).Select(bar => (int)NoteAt(score, bar, 0).Fret)];

        var result = command.Apply(score);

        Assert.True(result.Success, result.Message);
        Assert.Equal(Enumerable.Repeat(5, 6), Frets());
        Assert.All(Enumerable.Range(1, 6), bar => Assert.Contains(bar, result.ChangedBars));
        command.Undo(score);
        Assert.Equal(Enumerable.Repeat(3, 6), Frets());
        Assert.True(command.Apply(score).Success);
        Assert.Equal(Enumerable.Repeat(5, 6), Frets());
    }

    [Fact]
    public void ALongNoteTiedAndThenTypedOver_KeepsOneFretInAllItsParts_ThroughUndoAndRedo()
    {
        // In 5/8 the 3 goes on over two bar lines.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ts 5 8 :4 10.3 15.3 :8 3.3 | :2 -.3 :8 -.3 | :4 -.3 r r.8 |");
        var history = new EditHistory(score);
        Note[] Parts() => [NoteAt(score, 0, 0, 2), NoteAt(score, 1, 0, 0), NoteAt(score, 1, 0, 1), NoteAt(score, 2, 0, 0)];
        string Frets() => string.Join(" ", Parts().Select(note => (int)note.Fret));
        void AssertOneFretPerHeldNote() => Assert.All(Parts().Where(note => note.IsTieDestination), note => Assert.Equal(note.TieOrigin!.Fret, note.Fret));
        var states = new List<string> { Frets() };

        Assert.True(history.Do(new TieCommand([Beat(0, 2)])).Success);
        Assert.Equal("15 15 15 15", Frets());
        states.Add(Frets());
        Assert.True(history.Do(new SetFretCommand(Beat(0, 2), 4, 3)).Success);
        AssertOneFretPerHeldNote();
        states.Add(Frets());

        for (int step = 1; step >= 0; step--)
        {
            Assert.True(history.Undo().Success);
            AssertOneFretPerHeldNote();
            Assert.Equal(states[step], Frets());
        }

        for (int step = 1; step <= 2; step++)
        {
            Assert.True(history.Redo().Success);
            AssertOneFretPerHeldNote();
            Assert.Equal(states[step], Frets());
        }
    }
}
