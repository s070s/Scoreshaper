using System.Text.RegularExpressions;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The one-click buttons and the track list at the right of the piano roll scroll when the roll is low, and a long track name ends in dots (R1-C14-003).</summary>
public class RollSideListsTests
{
    [Theory]
    [InlineData("SideButtons")]
    [InlineData("TrackItems")]
    public void TheList_ScrollsUpAndDown_AndNeverTakesTheKeyboard(string items)
    {
        string view = AppSource.File("PianoRollView.xaml");

        Assert.Matches($@"<ScrollViewer [^>]*VerticalScrollBarVisibility=""Auto""[^>]*Focusable=""False""[^>]*>\s*<ItemsControl ItemsSource=""\{{Binding {items}\}}""", view);
        Assert.Equal(2, Regex.Count(view, @"<ScrollViewer Grid\.Row=""1"" Grid\.RowSpan=""2"""));
    }

    [Fact]
    public void ATrackName_EndsInDots_AndItsTooltipStartsWithIt()
    {
        string view = AppSource.File("PianoRollView.xaml");

        Assert.Contains("<TextBlock Text=\"{Binding Name}\" TextTrimming=\"CharacterEllipsis\" />", view);
        Assert.Contains("ToolTip=\"{Binding NameTip}\"", view);
        Assert.Contains("public string NameTip => $\"{Name}\\n", AppSource.File("ViewModels", "RollTrackItem.cs"));
    }
}
