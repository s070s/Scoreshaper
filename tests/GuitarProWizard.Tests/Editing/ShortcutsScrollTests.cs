namespace GuitarProWizard.Tests.Editing;

/// <summary>R3-U09-001: the list of the Keyboard shortcuts window scrolls with the keyboard.</summary>
public class ShortcutsScrollTests
{
    // These scroll areas hold controls that Tab reaches, or are scrolled by their page; a list of plain text must take the keyboard itself.
    private static readonly string[] FilesWhoseScrollAreasHoldControls = ["App.xaml", "EditorView.xaml", "MainWindow.xaml", "PianoRollView.xaml", "ToolDialog.xaml"];

    [Fact]
    public void AScrollAreaWithoutTheKeyboard_IsOnlyUsedAroundControls()
    {
        var files = AppSource.XamlFiles()
            .Where(file => file.Document.Descendants().Any(element => element.Name.LocalName == "ScrollViewer" && (string?)element.Attribute("Focusable") == "False"))
            .Select(file => file.Name);

        Assert.Empty(files.Except(FilesWhoseScrollAreasHoldControls));
    }

    [Fact]
    public void TheList_HasANameAndAFocusFrame_AndTheSearchBoxScrollsIt()
    {
        string xaml = AppSource.File("ShortcutsWindow.xaml");
        string code = AppSource.File("ShortcutsWindow.xaml.cs");

        Assert.Contains("AutomationProperties.Name=\"Keyboard shortcuts list\"", xaml);
        Assert.Contains("FocusVisualStyle=\"{StaticResource ListFocus}\"", xaml);
        Assert.Contains("PreviewKeyDown=\"OnSearchKeyDown\"", xaml);
        foreach (string key in new[] { "Key.Up", "Key.Down", "Key.PageUp", "Key.PageDown" })
        {
            Assert.Contains(key, code);
        }
    }
}
