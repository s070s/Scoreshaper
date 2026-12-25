using System.Xml.Linq;

namespace GuitarProWizard.Tests.Editing;

/// <summary>SS-QB-C12: what the Tuner window and its wiring must hold, read from the App's files (no window is opened).</summary>
public class TunerWindowTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static XDocument Window => XDocument.Parse(AppSource.File("TunerWindow.xaml"));

    private static XElement Named(string name) => Window.Descendants().Single(element => (string?)element.Attribute(Xaml + "Name") == name);

    [Fact]
    public void TheStringButtons_WrapOntoASecondRow_WithSpaceBelow()
    {
        XElement list = Named("StringList");

        Assert.Single(list.Descendants(), element => element.Name.LocalName == "WrapPanel");
        XElement button = list.Descendants().Single(element => element.Name.LocalName == "Button");
        Assert.Equal("0,0,8,8", (string?)button.Attribute("Margin"));
    }

    [Theory]
    [InlineData("NoteText")]
    [InlineData("CentsText")]
    public void TheReadingLines_HaveNoFixedName_SoAScreenReaderReadsTheirText(string name)
    {
        Assert.Null(Named(name).Attribute("AutomationProperties.Name"));
    }

    [Fact]
    public void AHiddenLine_SpeaksTheReading()
    {
        Assert.Contains(Named("SpokenText").Attributes(), attribute => attribute.Name.LocalName == "LiveText.Announces" && attribute.Value == "True");
        string code = AppSource.File("TunerWindow.xaml.cs");
        Assert.Contains("state.SentenceToSay(", code);
        Assert.Contains("state.UnheardText", code);
    }

    [Fact]
    public void TheMicrophone_GivesEveryInputToCore_AndCheckAgainChecksEveryFile()
    {
        Assert.Contains("new TunerInput(", AppSource.File("Sound", "MicrophoneListener.cs"));
        Assert.Contains("screen.CheckAllAgain()", AppSource.File("ViewModels", "AudioViewModel.cs"));
    }
}
