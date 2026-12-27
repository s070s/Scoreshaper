using System.Xml.Linq;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Names a screen reader hears, where the keyboard goes, the faded table, F5, the Fine tuning group and the order of the footer buttons.</summary>
public class ScreenReaderAndWindowRulesTests
{
    [Fact]
    public void TheDialog_NamesItsBoxAndItself()
    {
        string dialogs = AppSource.File("Dialogs.cs");
        string window = AppSource.File("DialogWindow.xaml.cs");

        Assert.Contains("\"Number of bars\"", dialogs);
        Assert.Contains("\"Top speed in percent\"", dialogs);
        Assert.Contains("\"Audio start in seconds\"", dialogs);
        Assert.Contains("AutomationProperties.SetName(InputBox, input.Label);", window);
        Assert.Contains("AutomationProperties.SetName(this, heading);", window);
    }

    [Fact]
    public void TheResultsTable_IsNotFaded_AndF5SaysWhyItCannotRun()
    {
        string xaml = AppSource.File("MainWindow.xaml");
        int start = xaml.IndexOf("x:Name=\"ResultsGrid\"", StringComparison.Ordinal);
        int end = xaml.IndexOf("<DataGrid.Resources>", start, StringComparison.Ordinal);

        Assert.DoesNotContain("Property=\"Opacity\"", xaml[start..end]);
        Assert.Contains("SayWhyNotReady();", AppSource.File("MainWindow.xaml.cs"));
    }

    [Fact]
    public void TheStepNumbers_AreHeardWithTheirState()
    {
        Assert.Equal(3, AppSource.File("MainWindow.xaml").Split("<app:StepBadge ").Length - 1);
        Assert.Contains("OnCreateAutomationPeer", AppSource.File("StepBadge.cs"));
    }

    [Theory]
    [InlineData("Ctrl+Z", "Change the key of Undo, now Ctrl+Z")]
    [InlineData(KeyBindingRow.NoKeyText, "Change the key of Undo, no key")]
    public void TheChangeButtonOfAKeyRow_SaysTheKeyItHas(string key, string name)
    {
        var row = new KeyBindingRow(EditorAction.Undo, "Undo", "Edit", "Undo", key, false, true);

        Assert.Equal(name, row.ChangeName);
    }

    [Fact]
    public void TheFineTuningGroup_CanStayClosedOrOpen_AndSpaceDoesNotPickAPreset()
    {
        string model = AppSource.File("ViewModels", "MainViewModel.cs");

        Assert.Contains("IsExpanded=\"{Binding IsFineTuningOpen, Mode=TwoWay}\"", AppSource.File("SettingsPage.xaml"));
        Assert.Contains("IsFineTuningOpen = true;", model);
        Assert.Contains("(IsFineTuningOpen || !IsFineTuningField(field))", model);
        Assert.Contains("eventArgs.Key == System.Windows.Input.Key.Enter && PresetList.SelectedItem", AppSource.File("MainWindow.xaml.cs"));
    }

    [Fact]
    public void TheKeyboard_GoesBackAfterAPresetAndAfterGotIt()
    {
        string window = AppSource.File("MainWindow.xaml.cs");

        Assert.Contains("PresetButton.Focus();", window);
        Assert.Contains("OnGetStartedCloseClick", window);
        Assert.Contains("GiveBack(", AppSource.File("TeachingTip.cs"));
        Assert.Contains("FocusWhenKeysAreUp(", AppSource.File("AudioView.xaml.cs"));
    }

    [Fact]
    public void InEveryWindow_CancelStandsAfterTheMainButton()
    {
        var checkedWindows = new List<string>();
        foreach (var (name, document) in AppSource.XamlFiles())
        {
            var buttons = document.Descendants().Where(element => element.Name.LocalName == "Button").ToList();
            var cancel = buttons.FirstOrDefault(button => Is(button, "IsCancel"));
            var main = buttons.FirstOrDefault(button => Is(button, "IsDefault"));
            if (cancel is null || main is null || cancel == main)
            {
                continue;
            }

            checkedWindows.Add(name);
            Assert.True(buttons.IndexOf(main) < buttons.IndexOf(cancel), $"{name}: Cancel stands before the main button.");
        }

        Assert.Contains("ExportWindow.xaml", checkedWindows);
        Assert.Contains("PrintWindow.xaml", checkedWindows);
        Assert.Contains("AudioExportWindow.xaml", checkedWindows);
    }

    private static bool Is(XElement element, string attribute) => (string?)element.Attribute(attribute) == "True";
}
