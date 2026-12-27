namespace GuitarProWizard.Tests.Editing;

/// <summary>The shape and wiring of some windows, read from their files: what a list, a box or a row of settings does.</summary>
public class ToolWindowShapeTests
{
    [Theory]
    [InlineData("KitMapWindow.xaml", "Height=\"600\"")]
    [InlineData("SongCheckWindow.xaml", "Height=\"490\"")]
    [InlineData("TempoChangesWindow.xaml", "Height=\"540\"")]
    public void TheList_TakesTheRoomThatIsLeft(string file, string startHeight)
    {
        string window = AppSource.File(file);

        Assert.DoesNotContain("SizeToContent", window);
        Assert.Contains(startHeight, window);
        Assert.Contains("MinHeight=\"120\"", window);
        Assert.Contains("<RowDefinition Height=\"*\" />", window);
        Assert.Contains("<app:WindowFrame ScrollViewer.VerticalScrollBarVisibility=\"Disabled\">", window);
    }

    [Fact]
    public void TheFrame_ScrollsAsBefore_UnlessAWindowTurnsItOff()
    {
        string app = AppSource.File("App.xaml");

        Assert.Contains("<Setter Property=\"ScrollViewer.VerticalScrollBarVisibility\" Value=\"Auto\" />", app);
        Assert.Contains("VerticalScrollBarVisibility=\"{TemplateBinding ScrollViewer.VerticalScrollBarVisibility}\"", app);
    }

    [Fact]
    public void TheMidiNumberColumn_IsWideEnoughForItsTitle() =>
        Assert.Contains("SortMemberPath=\"Sound\"", AppSource.File("KitMapWindow.xaml").Split('\n').Single(line => line.Contains("Width=\"120\"", StringComparison.Ordinal)));

    [Theory]
    [InlineData("ExportWindow.xaml")]
    [InlineData("PrintWindow.xaml")]
    public void WalkingPastABarBox_ChangesNoChoice_TypingAndClickingDo(string file)
    {
        string window = AppSource.File(file);
        string code = AppSource.File(file + ".cs");

        Assert.DoesNotContain("OnBarBoxFocus", window);
        Assert.Equal(2, window.Split("TextChanged=\"OnBarBoxTyped\"").Length - 1);
        Assert.Equal(2, window.Split("PreviewMouseLeftButtonDown=\"OnBarBoxClicked\"").Length - 1);
        // The window's own first texts choose nothing.
        Assert.Contains("if (IsLoaded)", AppSource.Method(code, "private void OnBarBoxTyped("));
    }

    [Fact]
    public void ARowsTooltip_IsTheHelpTextOfItsBox()
    {
        string name = AppSource.Method(AppSource.File("FieldLabels.cs"), "private static void NameFields(");

        Assert.Contains("row.ToolTip is string explanation", name);
        Assert.Contains("AutomationProperties.SetHelpText(child, explanation);", name);
    }

    [Fact]
    public void AToolWindowsExplanation_IsTheHelpTextOfItsControl_AlsoOfATickBox()
    {
        string dialog = AppSource.File("ToolDialog.xaml.cs");

        Assert.Contains("SetHelpText(focus, field.Explanation)", AppSource.Method(dialog, "private void AddExplanation("));
        Assert.Contains("AddExplanation(toggleRow, toggle, field);", dialog);
    }

    [Theory]
    [InlineData("..", "GuitarProWizard.Core", "Midi", "BarLayout.cs")]
    [InlineData("..", "GuitarProWizard.Core", "Midi", "MidiFileReader.cs")]
    [InlineData("ViewModels", "SongLookups.cs")]
    public void ALongCount_IsWrittenTheSameOnEveryPc(params string[] file) =>
        Assert.Matches(@"string\.Create\(CultureInfo\.InvariantCulture,\s+\$""", AppSource.File(file));
}
