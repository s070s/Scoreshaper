using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Tests.Editing.PianoRoll;

/// <summary>
/// The wiring of the roll's view model, which the tests cannot reference, read from its source: messages of a paste (SS-QB-C13-B09), actions instead of
/// key names (SS-QB-C13-B10) and a press during a drag (SS-QB-C13-B16).
/// </summary>
public class RollWindowMessageTests
{
    private static string ViewModel(string part) => AppSource.File("ViewModels", $"PianoRollViewModel.{part}.cs");

    [Fact]
    public void APaste_StopsAfterARefusal_AndDoesNotWipeTheEditorsMessageWithNothing()
    {
        string clipboard = ViewModel("Clipboard");

        Assert.Contains("if (!ApplyToEditor(command))", clipboard);
        Assert.Contains("ShowSkipped(command, made.Skipped);", clipboard);
        Assert.DoesNotContain("host.ShowMessage(made.Skipped)", clipboard);
        Assert.Contains("if (skipped.Length > 0)", ViewModel("Guitar"));
        Assert.DoesNotContain("host.ShowMessage(made.Skipped)", ViewModel("KeysAndScales"));
    }

    [Fact]
    public void JoinedMessage_KeepsTheNoticeOfTheEditBesideWhatWasLeftOut()
    {
        Assert.Equal("Dropped 1 slide. 2 notes stayed.", RollEditorKeys.JoinedMessage("Dropped 1 slide.", "2 notes stayed."));
        Assert.Equal("Dropped 1 slide.", RollEditorKeys.JoinedMessage("Dropped 1 slide.", ""));
        Assert.Equal("", RollEditorKeys.JoinedMessage("", ""));
    }

    [Fact]
    public void ARefusedPaste_LeavesItsReasonInTheResult()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :4 0.6 r r r | \\track \"U\" \\tuning A4 E4 C4 G4 :4 r r r r |"), "", SongPlace.New, [], []));
        var guitar = RollModel.Build(screen.Score, 0, 0);
        var copied = RollOperations.Copy(screen.Score, guitar, [guitar.NotesInBar(0)[0].Item]);

        var made = RollOperations.PasteAt(RollModel.Build(screen.Score, 1, 0), copied, 0);
        string reason = made.Command is { } command ? screen.Apply(command).Message : made.Refusal;

        Assert.NotEqual("", reason);
    }

    [Fact]
    public void TheGuessedKey_IsSpokenByAHiddenLine_NotByTheStatusLine()
    {
        string view = AppSource.File("PianoRollView.xaml");

        Assert.Matches("Text=\"\\{Binding SpokenKeyGuess\\}\"[^>]*local:LiveText.Announces=\"True\"", view);
        Assert.Contains("editNotice.Say(SpokenKeyGuess);", ViewModel("KeysAndScales"));
    }

    [Theory]
    [InlineData(EditorAction.RollUp, EditorAction.Up)]
    [InlineData(EditorAction.RollDown, EditorAction.Down)]
    [InlineData(EditorAction.RollLeft, EditorAction.PreviousBeat)]
    [InlineData(EditorAction.RollRight, EditorAction.NextBeat)]
    public void AnArrowWithNoNoteSelected_HasItsEditorAction(EditorAction arrow, EditorAction action) =>
        Assert.Equal(action, RollEditorKeys.CursorActionFor(arrow));

    [Fact]
    public void CtrlUpAndDownWithNoNoteSelected_AreTheOctaveActions()
    {
        Assert.Equal(EditorAction.OctaveUp, RollEditorKeys.OctaveActionFor(1));
        Assert.Equal(EditorAction.OctaveDown, RollEditorKeys.OctaveActionFor(-1));
    }

    [Fact]
    public void TheRollAndThePanes_RunActions_NotKeyNames_SoOwnKeysChangeNothing()
    {
        string keys = ViewModel("Keys");
        Assert.Contains("host.RunEditorAction(RollEditorKeys.OctaveActionFor(direction));", keys);
        Assert.Contains("host.RunEditorAction(RollEditorKeys.CursorActionFor(row.Action));", keys);
        Assert.DoesNotContain("host.PressKey", keys);
        Assert.Contains("host.RunEditorAction(EditorAction.Paste);", ViewModel("Clipboard"));
        Assert.DoesNotContain("host.PressKey", ViewModel("Clipboard"));
        Assert.Contains("RunAction(direction < 0 ? EditorAction.PreviousBeat : EditorAction.NextBeat);", AppSource.File("ViewModels", "EditorViewModel.Panes.cs"));
        Assert.DoesNotContain("bool PressKey(string keyName, bool ctrl, bool shift);", AppSource.File("ViewModels", "PianoRollHost.cs"));
    }

    [Fact]
    public void APressDuringABoxRulerOrLaneDrag_NeverStartsASecondGesture()
    {
        string mouse = ViewModel("Mouse");
        int guard = mouse.IndexOf("if (rulerDrag.IsActive || IsLaneActive || IsExtrasActive)", StringComparison.Ordinal);
        int firstStart = mouse.IndexOf("RulerMouseDown(x, y, button, clickCount)", StringComparison.Ordinal);

        Assert.True(guard > 0 && guard < firstStart);
        Assert.Matches(@"if \(button != RollButton.Right\)\s+\{\s+return true;\s+\}\s+CancelGesture\(\);\s+return false;", mouse);
    }
}
