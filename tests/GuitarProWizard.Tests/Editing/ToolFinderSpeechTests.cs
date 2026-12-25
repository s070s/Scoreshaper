using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Find a tool says the row chosen with Up and Down, and why it cannot run (R1-U09-008).</summary>
public class ToolFinderSpeechTests
{
    private static FoundItem Row(string label, bool isEnabled = true, string offReason = "") =>
        new(EditorMenuBar.Menus[0].Lines.First(), label, "Edit", "", isEnabled, offReason);

    [Fact]
    public void TheChosenRow_IsSaidWithItsPlace()
    {
        var found = new List<FoundItem> { Row("Undo"), Row("Transpose…") };

        Assert.Equal("Undo, Edit, 1 of 2", ToolSearch.SpokenChoice(found, found[0]));
        Assert.Equal("Transpose…, Edit, 2 of 2", ToolSearch.SpokenChoice(found, found[1]));
    }

    [Fact]
    public void AGreyedRow_SaysWhy()
    {
        var found = new List<FoundItem> { Row("Transpose…", false, "Select some music first.") };

        Assert.Equal("Transpose…, Edit, off: Select some music first, 1 of 1", ToolSearch.SpokenChoice(found, found[0]));
    }

    [Fact]
    public void AnEmptyList_SaysThatNothingFits()
    {
        Assert.Equal("No tool or menu line fits these words.", ToolSearch.NothingFound);
        Assert.Equal(ToolSearch.NothingFound, ToolSearch.SpokenChoice([], null));
    }

    [Fact]
    public void TheBox_HasALiveLineForTheChoice_SetOnEveryChange()
    {
        string view = AppSource.File("EditorView.xaml");
        string model = AppSource.File("ViewModels", "EditorViewModel.ToolFinder.cs");

        Assert.Matches("<TextBlock Text=\"\\{Binding ToolFinderSpoken\\}\"[^>]*local:LiveText\\.Announces=\"True\"", view);
        Assert.DoesNotMatch("<TextBlock Text=\"\\{Binding ToolFinderMessage\\}\"[^>]*LiveText", view);
        Assert.Contains("ToolFinderMessage = ToolSearch.NothingFound;", model);
        // Its declaration and its two calls: after the list is filled and on every change of the choice.
        Assert.Equal(3, model.Split("SayFoundChoice()").Length - 1);
    }
}
