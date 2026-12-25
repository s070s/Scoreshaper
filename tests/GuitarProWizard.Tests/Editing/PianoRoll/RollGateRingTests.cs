using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollTupletSupport;
using static GuitarProWizard.Tests.Editing.PianoRoll.RollWriteBackSupport;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>Fixed length percent above 100: a note rings on into the next one, up to the next note of its pitch or string (R3-D03-005).</summary>
public class RollGateRingTests
{
    private const string FourStrings = ":4 3.6 3.5 3.4 3.3 | r.1 |";
    private const string OnePitch = ":4 3.6 3.6 3.6 3.6 | r.1 |";
    private const string OneString = ":4 3.6 5.6 7.6 8.6 | r.1 |";

    private static RollOperationResult Gate(EditorScreen screen, IReadOnlyList<SelectedItem> items) =>
        RollOperations.SetGate(screen.Score, ModelOf(screen), items, 200);

    private static List<string> Sounds(EditorScreen screen) =>
        [.. ModelOf(screen).NotesInBar(0).OrderBy(note => note.Start).Select(note => $"{note.Start}+{note.SoundTicks}/{note.WrittenTicks}:{note.Pitch}")];

    [Fact]
    public void NotesOnDifferentStrings_AllRingIntoTheNext()
    {
        var screen = Screen(FourStrings);

        ApplyAndCheckUndo(screen, Gate(screen, AllItems(screen)).Command);

        Assert.Equal(["0+1920/960:43", "960+1920/960:48", "1920+1920/960:53", "2880+1920/960:58"], Sounds(screen));
    }

    [Theory]
    [InlineData(OnePitch)]
    [InlineData(OneString)]
    public void NotesFollowedOnTheirPitchOrString_AreRefused_AndNothingChanges(string bars)
    {
        var screen = Screen(bars);
        var allButTheLast = AllItems(screen).Take(3).ToList();

        var made = Gate(screen, allButTheLast);

        Assert.Null(made.Command);
        Assert.StartsWith("The selected notes cannot ring longer", made.Refusal);
    }

    [Theory]
    [InlineData(OnePitch)]
    [InlineData(OneString)]
    public void OnlyTheNoteWithRoomRingsLonger(string bars)
    {
        var screen = Screen(bars);

        ApplyAndCheckUndo(screen, Gate(screen, AllItems(screen)).Command);

        Assert.Equal([960, 960, 960, 1920], ModelOf(screen).NotesInBar(0).OrderBy(note => note.Start).Select(note => note.SoundTicks));
    }

    [Fact]
    public void ANoteAddedAfterwards_DoesNotCutTheLongSound()
    {
        var screen = Screen(":4 3.6 r r r |");
        Assert.True(screen.Apply(Gate(screen, AllItems(screen)).Command!).Success);

        ApplyAndCheckUndo(screen, RollStepEntry.EnterChord(ModelOf(screen), Keys with { GridStepTicks = 960 }, 960, [64], 80).Command);

        Assert.Equal(["0+1920/960:43", "960+960/960:64"], Sounds(screen));
    }
}
