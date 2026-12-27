using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A greyed line and a greyed button say why they are off.</summary>
public class GreyedLineReasonTests
{
    private const string NoSelection = "Select some music first.";

    private static readonly EditorMenuState OnDrumsWithMusicSelected = new(true, true, true, true, true, true, true, true, true, HasSelection: true, IsDrumTrack: true);

    [Fact]
    public void OnADrumTrackWithSelectedMusic_NoTechniqueLineOrGroupAsksForASelection()
    {
        var technique = EditorMenuBar.Menus.Single(menu => menu.Title == "Note").Items.Single(item => item.Label == TechniqueMenu.Title);
        var lines = technique.Children!.SelectMany(group => new[] { group }.Concat(group.Children!));

        Assert.All(lines.Where(line => !EditorMenuBar.IsEnabled(line, OnDrumsWithMusicSelected)), line =>
        {
            Assert.NotEqual(NoSelection, EditorMenuBar.OffReason(line, OnDrumsWithMusicSelected));
        });
    }

    [Theory]
    [InlineData("IconMenuItem")]
    [InlineData("IconButton")]
    [InlineData("ToolbarToggle")]
    public void TheStyle_ShowsItsTooltipWhenGreyed(string style)
    {
        string app = AppSource.File("App.xaml");
        int start = app.IndexOf($"x:Key=\"{style}\"", StringComparison.Ordinal);

        Assert.Contains("ToolTipService.ShowOnDisabled", app[start..app.IndexOf("</Style>", start, StringComparison.Ordinal)]);
    }

    [Fact]
    public void TheMenuBar_GivesAGreyedLineItsReason()
    {
        Assert.Contains("EditorMenuBar.OffReason(item, state)", AppSource.File("EditorView.xaml.cs"));
    }
}
