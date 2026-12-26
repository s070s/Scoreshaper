using System.Xml.Linq;
using GuitarProWizard.Core.Editing;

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

    [Theory]
    [InlineData(0, false)]
    [InlineData(500, false)]
    [InlineData(501, true)]
    public void AHeardValueOlderThanHalfASecond_CountsAsNothingHeard(long age, bool isStale)
    {
        Assert.Equal(isStale, TunerState.IsStale(heardAtMilliseconds: 10_000, nowMilliseconds: 10_000 + age));
    }

    [Fact]
    public void TheWindow_ForgetsAnOldValue_AndTheMicrophoneSaysWhenItEnds()
    {
        Assert.Contains("TunerState.IsStale(", AppSource.File("TunerWindow.xaml.cs"), StringComparison.Ordinal);
        string listener = AppSource.File("Sound", "MicrophoneListener.cs");
        Assert.Contains("RecordingStopped += OnStopped", listener, StringComparison.Ordinal);
        Assert.Contains("Problem?.Invoke(NoMicrophone)", listener, StringComparison.Ordinal);
    }

    private static List<bool> Looks(MicrophoneSilence silence, int count, bool isAllZeros) =>
        Enumerable.Range(0, count).Select(_ => silence.ShowsHint(isAllZeros)).ToList();

    [Fact]
    public void SilenceFromTheStart_ShowsTheHintAfterTwoSeconds_AndASoundTakesItAwayForGood()
    {
        var silence = new MicrophoneSilence();

        Assert.DoesNotContain(true, Looks(silence, 39, isAllZeros: true));
        Assert.True(silence.ShowsHint(isAllZeros: true));
        Assert.True(silence.ShowsHint(isAllZeros: true));
        Assert.False(silence.ShowsHint(isAllZeros: false));
        Assert.DoesNotContain(true, Looks(silence, 100, isAllZeros: true));
    }

    [Fact]
    public void SilenceAfterASound_NeverShowsTheHint()
    {
        var silence = new MicrophoneSilence();

        Assert.False(silence.ShowsHint(isAllZeros: false));
        Assert.DoesNotContain(true, Looks(silence, 100, isAllZeros: true));
    }

    [Fact]
    public void TwoSecondsOfZeros_NoLongerStopTheTuner()
    {
        string listener = AppSource.File("Sound", "MicrophoneListener.cs");

        Assert.DoesNotContain("Problem?.Invoke(Blocked)", listener, StringComparison.Ordinal);
        Assert.Contains("silence.ShowsHint(", listener, StringComparison.Ordinal);
        Assert.Contains("listener.SilenceHint +=", AppSource.File("TunerWindow.xaml.cs"), StringComparison.Ordinal);
        Assert.StartsWith("No sound comes from the microphone. Check that it is not muted;", MicrophoneSilence.Hint, StringComparison.Ordinal);
    }
}
