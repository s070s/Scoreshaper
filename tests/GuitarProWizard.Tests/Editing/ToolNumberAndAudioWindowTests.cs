using System.Xml.Linq;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Rules of windows that the tests cannot load, checked over their code and XAML text.</summary>
public class ToolNumberAndAudioWindowTests
{
    [Fact]
    public void ThePlusAndMinusButtons_NeverTakeTheKeyboard_AndAClickOnNewRandomGivesItToTheBox()
    {
        string code = AppSource.File("ToolDialog.xaml.cs");

        Assert.Contains("Focusable = false", AppSource.Method(code, "private (FrameworkElement, Control, Func<string>, Action<string>) MakeNumber("));
        Assert.Contains("seedBox.Focus();", AppSource.Method(code, "private static DockPanel WithRollButton("));
    }

    [Theory]
    [InlineData("TimeLeftText")]
    [InlineData("TookText")]
    public void TheTimeOfTheAudioPage_StandsInAColumnOfItsOwn(string time)
    {
        var view = XDocument.Load(RepositoryFile.Path("src", "GuitarProWizard.App", "AudioView.xaml"));
        var text = view.Descendants().Single(element => (string?)element.Attribute("Text") == $"{{Binding Audio.{time}}}");

        Assert.Equal("1", (string?)text.Attribute("Grid.Column"));
        Assert.Contains(text.Parent!.Elements(), element => element.Name.LocalName == "Grid.ColumnDefinitions");
        Assert.Contains(text.Parent.Elements(), element => element.Attribute("ToolTip") is not null);
    }

    [Fact]
    public void TheAudioPage_MeasuresWithAClockThatStandsStillDuringSleep()
    {
        string code = AppSource.File("ViewModels", "AudioViewModel.Job.cs");

        Assert.Contains("jobClock = new AwakeClock();", code);
        Assert.DoesNotContain("Stopwatch", code);
    }

    [Fact]
    public void AClickOnATempoMarkInsideABar_OpensTempoChanges() =>
        Assert.Contains("mark is { Kind: FieldKind.Tempo, RatioPosition: > 0 }", AppSource.File("ViewModels", "EditorViewModel.cs"));
}
