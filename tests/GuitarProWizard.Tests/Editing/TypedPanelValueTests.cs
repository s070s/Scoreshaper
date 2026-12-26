namespace GuitarProWizard.Tests.Editing;

/// <summary>A value still being typed in the Details panel is handed over before a menu or status line moves the cursor or the bars (SS-QB-C14-B27).</summary>
public class TypedPanelValueTests
{
    [Theory]
    [InlineData("EditorViewModel.Actions.cs", "public void RunMenuBarItem(")]
    [InlineData("EditorViewModel.Actions.cs", "public void PickStatus(")]
    [InlineData("EditorViewModel.cs", "public void RunMenu(")]
    [InlineData("EditorViewModel.cs", "public IReadOnlyList<MenuEntry> TrackMenuOf(")]
    [InlineData("EditorViewModel.Parts.cs", "public void ShowPartNamed(")]
    public void EveryWayThatMovesTheCursor_TakesTheTypedValueFirst(string file, string declaration)
    {
        string source = AppSource.File("ViewModels", file);

        Assert.Contains("TakeTypedValue();", AppSource.Method(source, declaration));
    }

    [Fact]
    public void TheTypedBox_IsFoundEvenWhileAMenuHasTheKeyboard()
    {
        string editor = AppSource.File("EditorView.xaml.cs");

        Assert.Contains("FocusManager.GetFocusedElement(", AppSource.Method(editor, "private void CommitPanelInput("));
    }
}
