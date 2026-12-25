using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Keys that change something say so on the spoken line (SS-QB-C13-B06).</summary>
public sealed class SpokenAnswersTests : IDisposable
{
    // Track A: bar 1 has a two-note chord, a note, a rest and a note; 12 notes in all. Track B: 12 notes.
    private const string TwoTracks =
        "\\track \"A\" :4 (0.6 2.5) 3.4 r 5.3 | 1.6 1.6 1.6 1.6 | 1.6 1.6 1.6 1.6 | \\track \"B\" :4 0.6 0.6 0.6 0.6 | 2.6 2.6 2.6 2.6 | 2.6 2.6 2.6 2.6 |";

    private readonly EditorScreen screen;
    private readonly EditorToolbar toolbar;
    private readonly EditorKeyActions keys;

    public SpokenAnswersTests()
    {
        screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex(TwoTracks), "", SongPlace.New, [], []));
        screen.SetViewport(1100, 700, 1);
        screen.Draw().Dispose();
        toolbar = new EditorToolbar(screen);
        keys = new EditorKeyActions(screen, toolbar);
        toolbar.Status();
    }

    public void Dispose() => screen.Dispose();

    private string Say(EditorAction action)
    {
        var result = keys.Do(action);
        Assert.True(result.Success, result.Message);
        return toolbar.Status().Spoken;
    }

    [Fact]
    public void InsertModeAndTabOrStaff_SayTheNewState()
    {
        Assert.Equal("Insert mode", Say(EditorAction.InsertMode));
        Assert.Equal("Overwrite mode", Say(EditorAction.InsertMode));
        Assert.Equal("Staff", Say(EditorAction.SwitchStaff));
        Assert.Equal("Tab", Say(EditorAction.SwitchStaff));
    }

    [Fact]
    public void TheVoiceKey_SaysTheVoice()
    {
        var row = EditorKeys.Find("D2", ctrl: true, shift: false, alt: true)!;

        Assert.True(keys.Do(row, "D2").Success);

        Assert.Equal("Voice 2", toolbar.Status().Spoken);
    }

    [Fact]
    public void TheSelectionKeys_SayHowMuchIsSelected()
    {
        Assert.Equal("3 notes selected, bar 1", Say(EditorAction.ExtendRight));
        Assert.Equal("Copied 3 notes", Say(EditorAction.Copy));
        Assert.Equal("24 notes selected, bars 1 to 3", Say(EditorAction.SelectAll));
        Assert.Equal("Add to selection", Say(EditorAction.SelectionMode));
        Assert.Equal("Subtract from selection", Say(EditorAction.SelectionMode));
        Assert.Equal("New selection", Say(EditorAction.SelectionMode));
        Assert.Equal("Nothing selected", Say(EditorAction.ClearSelection));
        Assert.Equal("Copied 1 note", Say(EditorAction.Copy));
    }

    [Fact]
    public void UndoAndRedo_SayWhatTheyTookBack()
    {
        Say(EditorAction.Rest);
        string description = screen.History.LastCommand!.Description;

        Assert.Equal($"Undone: {description}", Say(EditorAction.Undo));
        Assert.Equal($"Redone: {description}", Say(EditorAction.Redo));
    }

    [Fact]
    public void AnAnswer_IsNewOnceForEachKey_AlsoWhenTheWordsAreTheSame()
    {
        Say(EditorAction.Copy);
        Assert.True(toolbar.TakeNewAnswer());
        Assert.False(toolbar.TakeNewAnswer());

        Say(EditorAction.Copy);

        Assert.True(toolbar.TakeNewAnswer());
    }

    [Fact]
    public void AnAnswer_IsSpokenWhileTheSongPlays_AndGivesWayToTheNextMoveOrChange()
    {
        Say(EditorAction.InsertMode);
        Assert.Equal("Insert mode", toolbar.Status(isPlaying: true).Spoken);
        Assert.Equal("Insert mode", toolbar.Status().Spoken);

        Assert.StartsWith("Bar 1, beat 2", Say(EditorAction.NextBeat));

        // A change at the same place gives the place back.
        Say(EditorAction.InsertMode);
        screen.Entry.IsInsertMode = false;
        Assert.True(screen.Finish(screen.Entry.TypeFret(7, choosesString: false)).Success);
        screen.Cursor.PreviousBeat();
        screen.Cursor.NextBeat();
        Assert.Contains("Bar 1", toolbar.Status().Spoken, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ARefusedKey_GivesNoAnswer()
    {
        string before = toolbar.Status().Spoken;

        Assert.False(keys.Do(EditorAction.Paste).Success);

        Assert.Equal(before, toolbar.Status().Spoken);
    }
}
