using System.Collections.ObjectModel;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The lists of tunings and keys of the Library page grow while the songs are read, and keep the entries they have (R15-S29-002).</summary>
public class FoundChoicesTests
{
    private sealed class Choice(string text)
    {
        public string Text { get; } = text;

        public bool IsTicked { get; set; }
    }

    [Fact]
    public void OneMoreTextInTheMiddle_KeepsTheOtherEntriesAndTheirTicks_AndMakesOnlyTheNewOne()
    {
        var first = new Choice("Drop D") { IsTicked = true };
        var last = new Choice("Standard");
        ObservableCollection<Choice> shown = [first, last];
        List<string> made = [];

        FoundChoices.Sync(shown, ["Drop D", "Open G", "Standard"], choice => choice.Text, text =>
        {
            made.Add(text);
            return new Choice(text);
        });

        Assert.Equal(["Drop D", "Open G", "Standard"], shown.Select(choice => choice.Text));
        Assert.Same(first, shown[0]);
        Assert.Same(last, shown[2]);
        Assert.True(shown[0].IsTicked);
        Assert.Equal(["Open G"], made);
    }

    [Fact]
    public void ATextThatIsNoLongerFound_LosesItsEntry()
    {
        var stays = new Choice("Standard");
        ObservableCollection<Choice> shown = [new Choice("Drop D"), stays];

        FoundChoices.Sync(shown, ["Standard"], choice => choice.Text, text => new Choice(text));

        Assert.Same(stays, Assert.Single(shown));
    }

    [Fact]
    public void TheLibraryPage_ListensToANewEntryOnly_AndItsListTakesTheKeyboardWhileItIsEmpty()
    {
        string lookups = AppSource.File("ViewModels", "SongLookups.cs");
        Assert.Contains("FoundChoices.Sync(choices, texts, choice => choice.Text, NewChoice);", AppSource.Method(lookups, "private void Refill("));
        Assert.Contains("choice.PropertyChanged += OnFilterChoiceChanged;", AppSource.Method(lookups, "private FilterChoice NewChoice("));

        string list = AppSource.File("FilterListBox.xaml.cs");
        Assert.Contains("<Border x:Name=\"ChoicesBorder\" Focusable=\"True\"", AppSource.File("FilterListBox.xaml"));
        Assert.Contains("ChoicesBorder.Focus();", AppSource.Method(list, "private void OnChoicesOpened("));
        Assert.Contains("!ChoicesBorder.IsKeyboardFocused", AppSource.Method(list, "private void MoveIntoFirstChoice("));
        Assert.Contains("((INotifyCollectionChanged)ChoiceItems.Items).CollectionChanged", list);
    }
}
