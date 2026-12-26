using System.Xml.Linq;
using GuitarProWizard.Tests.Playback;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Nothing in the track strip moves when the mouse or the keyboard comes near the mixer sliders (R5-U09-002).</summary>
public sealed class TrackStripPopupTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XElement TrackTemplate()
    {
        var view = XDocument.Load(RepositoryFile.Path("src", "GuitarProWizard.App", "EditorView.xaml"));
        return view.Descendants().Where(element => element.Name.LocalName == "DataTemplate")
            .Single(template => template.Descendants().Any(element => (string?)element.Attribute(Xaml + "Name") == "TrackCard"));
    }

    private static XElement Named(XElement template, string name) => template.Descendants().Single(element => (string?)element.Attribute(Xaml + "Name") == name);

    [Fact]
    public void NoTrigger_ChangesTheWidthOrTheVisibilityOfSomethingInTheRow()
    {
        var template = TrackTemplate();

        var movers = template.Descendants()
            .Where(element => element.Name.LocalName == "Setter" && (string?)element.Attribute("Property") is "Width" or "Visibility")
            .Select(setter => Named(template, (string)setter.Attribute("TargetName")!))
            .Where(target => !target.Ancestors().Any(ancestor => ancestor.Name.LocalName == "Popup"));

        Assert.Empty(movers);
    }

    [Fact]
    public void TheFullControls_AreInAPopupOfThePanel_WhichHasNoHoles()
    {
        var panel = Named(TrackTemplate(), "MixerPanel");

        var popup = panel.Elements().Single(element => element.Name.LocalName == "Popup");

        Assert.Equal("Transparent", (string?)panel.Attribute("Background"));
        Assert.Equal(["110", "80"], popup.Descendants().Where(element => element.Name.LocalName == "Slider").Select(slider => (string)slider.Attribute("Width")!));
        Assert.Contains(popup.Descendants(), element => (string?)element.Attribute("Text") == "{Binding PanText}");
        Assert.Equal(["48", "36"], panel.Elements().Where(element => element.Name.LocalName == "Slider").Select(slider => (string)slider.Attribute("Width")!));
    }
}
