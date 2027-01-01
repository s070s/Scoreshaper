using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

public class SearchGroupsTests
{
    private const string Closed = "Your songs";
    private const string Open = "Recent";

    private static SearchGroups Searching()
    {
        var groups = new SearchGroups();
        groups.Note(Closed, isOpen: false);
        groups.Note(Open, isOpen: true);
        return groups;
    }

    [Fact]
    public void ASearch_OpensEveryGroup_AndAnEmptyBoxGivesEachItsStateBack()
    {
        var groups = Searching();

        Assert.True(groups.IsOpen("abc", Closed, isOpenNow: false));
        Assert.True(groups.IsOpen("abc", "From audio", isOpenNow: true));
        groups.Built("abc");
        // What the search opened is not taken for the user's own choice.
        groups.Note(Closed, isOpen: true);

        Assert.False(groups.IsOpen("", Closed, isOpenNow: true));
        Assert.True(groups.IsOpen("", Open, isOpenNow: true));
    }

    [Fact]
    public void AGroupClosedDuringASearch_StaysClosedUntilTheTextChanges()
    {
        var groups = Searching();
        groups.Built("abc");

        Assert.False(groups.IsOpen("abc", Open, isOpenNow: false));
        Assert.True(groups.IsOpen("abcd", Open, isOpenNow: false));
    }

    [Fact]
    public void TheFilesPanel_AsksTheRuleForEveryGroup()
    {
        string code = AppSource.File("ViewModels", "EditorFilesViewModel.cs");

        Assert.Contains("openGroups.Note(group.Name, group.IsExpanded)", code);
        Assert.Contains("openGroups.IsOpen(SearchText, group.Name, group.IsExpanded)", code);
        Assert.Contains("openGroups.Built(SearchText);", code);
    }
}
