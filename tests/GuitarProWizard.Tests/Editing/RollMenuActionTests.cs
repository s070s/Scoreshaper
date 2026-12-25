using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Editing;

/// <summary>With the full piano roll on screen, Select all and Zoom of the menus and buttons work on the roll (SS-QB-C14-B16).</summary>
public class RollMenuActionTests
{
    [Theory]
    [InlineData(MusicViewKind.Roll, EditorAction.SelectAll, true)]
    [InlineData(MusicViewKind.Roll, EditorAction.ZoomIn, true)]
    [InlineData(MusicViewKind.Roll, EditorAction.ZoomOut, true)]
    [InlineData(MusicViewKind.Roll, EditorAction.Undo, false)]
    [InlineData(MusicViewKind.Split, EditorAction.SelectAll, false)]
    [InlineData(MusicViewKind.Split, EditorAction.ZoomIn, false)]
    [InlineData(MusicViewKind.Score, EditorAction.ZoomOut, false)]
    public void OnlyTheRollAlone_TakesTheMenuLinesOfSelectAllAndZoom(MusicViewKind view, EditorAction action, bool expected) =>
        Assert.Equal(expected, RollEditorKeys.MenuActsOnRoll(view, action));

    [Fact]
    public void MenuLinesAndButtons_AskTheRule_AndTheScoresPercentHidesInTheRoll()
    {
        string actions = AppSource.File("ViewModels", "EditorViewModel.Actions.cs");

        Assert.Contains("RollEditorKeys.MenuActsOnRoll(", actions);
        Assert.Contains("ActOnRollAlone(action)", AppSource.Method(actions, "public void RunWindowAction("));
        Assert.Contains("ActOnRollAlone(action)", AppSource.Method(actions, "private void RunAction("));
        Assert.Contains("ZoomIn() => RunWindowAction(EditorAction.ZoomIn)", AppSource.File("ViewModels", "EditorViewModel.cs"));
        Assert.Contains("Binding ShowsScoreZoom", AppSource.File("EditorView.xaml"));
    }
}
