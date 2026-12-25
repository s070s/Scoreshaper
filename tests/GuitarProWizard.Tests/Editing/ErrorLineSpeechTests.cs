namespace GuitarProWizard.Tests.Editing;

/// <summary>R1-C14-008: the red refusal lines are announced, and the announcing lets go of a closed window.</summary>
public class ErrorLineSpeechTests
{
    [Fact]
    public void TheErrorStyle_AnnouncesItsLine()
    {
        string xaml = AppSource.File("App.xaml");
        int start = xaml.IndexOf("<Style x:Key=\"ErrorText\"", StringComparison.Ordinal);
        string style = xaml[start..xaml.IndexOf("</Style>", start, StringComparison.Ordinal)];

        Assert.Contains("<Setter Property=\"app:LiveText.Announces\" Value=\"True\" />", style);
    }

    [Fact]
    public void LiveText_WatchesTheTextOnlyWhileTheLineIsLoaded()
    {
        string code = AppSource.File("LiveText.cs");

        Assert.Contains("block.Loaded += OnLoaded;", code);
        Assert.Contains("block.Unloaded += OnUnloaded;", code);
        Assert.Contains("RemoveValueChanged", AppSource.Method(code, "private static void OnUnloaded("));
        Assert.Contains("AddValueChanged", AppSource.Method(code, "private static void Watch("));
    }
}
