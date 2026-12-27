using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-QB11-C13-C03: an entry that moves the cursor on says what it wrote before the new place.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class EntrySpeechTests : IDisposable
{
    private const int Quarter = 960;
    private const int MiddleC = 60;
    private const int E4 = 64;

    private readonly EditorScreen screen;
    private readonly EditorToolbar toolbar;
    private readonly EditorKeyActions keys;

    public EntrySpeechTests()
    {
        screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(":4 r r r r | r.1"), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        toolbar = new EditorToolbar(screen);
        keys = new EditorKeyActions(screen, toolbar);
        toolbar.Status();
    }

    public void Dispose() => screen.Dispose();

    [Fact]
    public void ATypedLetter_SaysTheNoteAndThenTheNextPlace()
    {
        var row = EditorKeys.FindInScore("C", false, false, false, lettersWriteNotes: true)!;

        Assert.True(keys.Do(row, "C").Success);

        Assert.Matches("^C [0-9]\\. Bar 1, beat 2, ", toolbar.Status().Spoken);
    }

    [Fact]
    public void ARest_IsSpokenAsARest()
    {
        Assert.True(keys.Do(EditorAction.Rest).Success);

        Assert.StartsWith("Rest. Bar 1, beat 2, ", toolbar.Status().Spoken);
    }

    [Fact]
    public void APlayedChord_SaysItsNotesLowestFirst()
    {
        var result = toolbar.SayingTheEntry(() => MidiKeyEntry.EnterChord(screen, [new PlayedKey(E4, 90), new PlayedKey(MiddleC, 90)]));

        Assert.True(result.Success, result.Message);
        Assert.StartsWith("C 4, E 4. Bar 1, beat 2, ", toolbar.Status().Spoken);
    }

    [Theory]
    [InlineData(false, "D 4. Bar 1, beat 2, ")]
    [InlineData(true, "C 4. Bar 1, beat 2, ")]
    public void OnATrackWithAWrittenPitch_TheEntryHasTheNameOfTheStaff(bool concertPitch, string expected)
    {
        screen.Score.Tracks[0].Staves[0].DisplayTranspositionPitch = -2;
        screen.SetConcertPitch(concertPitch);

        var result = toolbar.SayingTheEntry(() => MidiKeyEntry.EnterChord(screen, [new PlayedKey(MiddleC, 90)]));

        Assert.True(result.Success, result.Message);
        Assert.StartsWith(expected, toolbar.Status().Spoken);
    }

    [Fact]
    public void AFretThatStaysOnItsBeat_IsSpokenAsBefore()
    {
        Assert.True(keys.Do(EditorKeys.Find("D3", false, false)!, "D3").Success);

        Assert.StartsWith("Bar 1, beat 1, ", toolbar.Status().Spoken);
    }

    [Fact]
    public void NotesPlacedByTheRoll_AreNamedBeforeThePlace()
    {
        var command = new RollChangeCommand(0, 0, 0, [], [new RollNoteChange(0, Quarter, Quarter, MiddleC)], "Add note");
        Assert.True(screen.Apply(command).Success);

        Assert.StartsWith("C 4. Bar 1, ", SpokenCursor.AfterPlaced(screen.Score, screen.Cursor, command.Placed));
        Assert.StartsWith("Rest. Bar 1, ", SpokenCursor.AfterPlaced(screen.Score, screen.Cursor, []));
    }

    [Fact]
    public void TheWindow_AsksForTheSentenceForPlayedKeys()
    {
        Assert.Contains("SayingTheEntry(() => MidiKeyEntry.EnterChord", AppSource.File("ViewModels", "EditorViewModel.MidiKeyboard.cs"));
        Assert.Contains("host.SayEnteredNotes(command.Placed);", AppSource.File("ViewModels", "PianoRollViewModel.Input.cs"));
    }
}
