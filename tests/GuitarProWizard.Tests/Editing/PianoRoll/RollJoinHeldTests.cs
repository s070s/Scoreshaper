using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Join notes on the shared note of two chords holds it under the other notes (R4-E14-003).</summary>
public class RollJoinHeldTests
{
    private const int LowC = 48;
    private const string Piano = "\\track \"P\" \\instrument piano \\tuning piano ";

    private static RollOperationResult JoinTheCs(EditorScreen screen)
    {
        var model = ModelOf(screen);
        var items = Enumerable.Range(0, model.Time.BarCount).SelectMany(model.NotesInBar).Where(note => note.Pitch == LowC).Select(note => note.Item).ToList();
        return RollOperations.Join(screen.Score, model, items);
    }

    [Theory]
    [InlineData(":4 (3.5 2.4) (3.5 3.4) r r |")]
    [InlineData(Piano + ":4 (C3 E3) (C3 F3) r r |")]
    public void TheSharedNote_IsTiedIntoTheSecondChord(string bars)
    {
        var screen = Screen(bars);

        ApplyAndCheckUndo(screen, JoinTheCs(screen).Command);

        Assert.Equal("0+960:48,52 960+960:~48,53 1920+1920:r", Ties(screen.Score));
    }

    [Theory]
    [InlineData(":4 (3.5 2.4) 3.5 r r |")]
    [InlineData(Piano + ":4 (C3 E3) C3 r r |")]
    public void AnUnsharedNote_StaysAQuarter(string bars)
    {
        var screen = Screen(bars);

        ApplyAndCheckUndo(screen, JoinTheCs(screen).Command);

        Assert.Equal("0+960:48,52 960+960:~48 1920+1920:r", Ties(screen.Score));
    }

    [Theory]
    [InlineData(":4 (3.5 2.4) (3.5 3.4) (3.5 0.3) r |")]
    [InlineData(Piano + ":4 (C3 E3) (C3 F3) (C3 G3) r |")]
    public void ThreeChords_HoldTheSharedNoteUnderAll(string bars)
    {
        var screen = Screen(bars);

        ApplyAndCheckUndo(screen, JoinTheCs(screen).Command);

        Assert.Equal("0+960:48,52 960+960:~48,53 1920+960:~48,55 2880+960:r", Ties(screen.Score));
    }

    [Theory]
    [InlineData(":4 r r r (3.5 2.4) | (3.5 3.4) r r r |")]
    [InlineData(Piano + ":4 r r r (C3 E3) | (C3 F3) r r r |")]
    public void AJoinOverABarLine_IsTiedIntoTheNextBar(string bars)
    {
        var screen = Screen(bars);

        ApplyAndCheckUndo(screen, JoinTheCs(screen).Command);

        Assert.Equal("0+2880:r 2880+960:48,52", Ties(screen.Score));
        Assert.Equal("0+960:~48,53 960+960:r 1920+1920:r", Ties(screen.Score, 1));
    }

    [Fact]
    public void ANoteOnTheSameStringBetween_IsRefused_AndNothingChanges()
    {
        // The second chord has its C on the sixth string and an F on the fifth, the string of the first C.
        var screen = Screen(":4 (3.5 2.4) (8.6 8.5) r r |");

        var made = JoinTheCs(screen);

        Assert.Null(made.Command);
        Assert.Contains("same string", made.Refusal);
    }
}
