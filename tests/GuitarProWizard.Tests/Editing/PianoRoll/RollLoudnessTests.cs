using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>SS-QB12-C15-C01: a new note of the roll takes the loudness of the last note that was touched.</summary>
[Collection(AlphaTabCollection.Name)]
public class RollLoudnessTests
{
    private const int Quarter = 960;
    private const int BarTicks = 3840;
    private const int OpenLowE = 40;
    private const int OpenLowA = 45;
    private const int LowestString = 1;

    private static EditorScreen Screen() =>
        new(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 0.6 r r | 0.6 r r r | r r r r"), "", SongPlace.New, [], []));

    private static SelectedItem Item(int bar, int beat) => new(new BeatPosition(0, 0, bar, 0, beat), LowestString);

    private static Note NoteAt(Score score, int bar, int beat, int pitch) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes.Single(note => (int)note.RealValue == pitch);

    private static void SetVelocity(EditorScreen screen, int bar, int beat, int velocity) =>
        NotePerformances.Set(NoteAt(screen.Score, bar, beat, OpenLowE), new NotePerformance(Velocity: velocity));

    private static void Draw(EditorScreen screen, long start, int? velocity = null)
    {
        var added = new RollNoteChange(start, Quarter, Quarter, OpenLowA, Velocity: velocity);
        var result = screen.Apply(new RollChangeCommand(0, 0, 0, [], [added], "Add note"));
        Assert.True(result.Success, result.Message);
    }

    [Fact]
    public void ANewNote_TakesTheLoudnessOfTheTouchedNote_NotOfTheNoteBefore()
    {
        var screen = Screen();
        SetVelocity(screen, 0, 0, 40);
        SetVelocity(screen, 1, 0, 110);
        var before = EditTestHelper.SavedContent(screen.Score);
        screen.RollLoudness.Touch(screen.Score, 0, 0, Item(0, 0));

        Draw(screen, 2 * BarTicks);

        Assert.Equal(40, NotePerformances.Get(NoteAt(screen.Score, 2, 0, OpenLowA))?.Velocity);
        screen.Undo();
        Assert.Equal(before, EditTestHelper.SavedContent(screen.Score));
    }

    [Fact]
    public void ATouchedNoteWithOnlyADynamic_GivesTheNewBeatItsDynamic()
    {
        var screen = Screen();
        var beat = screen.Score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        beat.Dynamics = DynamicValue.P;
        beat.Notes[0].Dynamics = DynamicValue.P;
        screen.RollLoudness.Touch(screen.Score, 0, 0, Item(0, 0));

        Draw(screen, 2 * BarTicks);

        var note = NoteAt(screen.Score, 2, 0, OpenLowA);
        Assert.Null(NotePerformances.Get(note)?.Velocity);
        Assert.Equal(DynamicValue.P, note.Beat.Dynamics);
    }

    [Fact]
    public void WithNothingTouched_ANoteAboveAnotherTakesItsLoudness()
    {
        var screen = Screen();
        SetVelocity(screen, 0, 0, 110);
        SetVelocity(screen, 0, 1, 45);

        Draw(screen, Quarter);

        Assert.Equal(45, NotePerformances.Get(NoteAt(screen.Score, 0, 1, OpenLowA))?.Velocity);
    }

    [Fact]
    public void ATypedVelocity_StaysAsItIs()
    {
        var screen = Screen();
        screen.RollLoudness.Touch(0, 0, 40);

        Draw(screen, 2 * BarTicks, velocity: 90);

        Assert.Equal(90, NotePerformances.Get(NoteAt(screen.Score, 2, 0, OpenLowA))?.Velocity);
    }

    [Fact]
    public void AnotherTrackOrVoice_ForgetsTheTouchedNote()
    {
        var memory = new RollLoudnessMemory();
        memory.Touch(0, 0, 40);
        Assert.Equal(40, memory.For(0, 0)?.Velocity);

        memory.Show(1, 0);
        memory.Show(0, 0);

        Assert.Null(memory.For(0, 0));
    }

    [Fact]
    public void TheRoll_RemembersClicksEditsAndLaneDrags()
    {
        Assert.Contains("RememberLoudness(pressedNote", AppSource.File("ViewModels", "PianoRollViewModel.Mouse.cs"));
        Assert.Contains("RememberLoudness(isDone", AppSource.File("ViewModels", "PianoRollViewModel.Guitar.cs"));
        Assert.Contains("RollLoudness.Touch(", AppSource.File("ViewModels", "PianoRollViewModel.Lane.cs"));
        Assert.Contains("RollLoudness.Show(", AppSource.File("ViewModels", "PianoRollViewModel.cs"));
    }
}
