namespace GuitarProWizard.Tests.Editing;

/// <summary>A click on the icon of the playing row pauses, so the icon and its name say Pause (R1-C17-012).</summary>
public class ResultRowWordsTests
{
    [Fact]
    public void TheIconOfThePlayingRow_IsThePauseSign_AndIsCalledPause()
    {
        string row = AppSource.File("ViewModels", "ResultRow.cs");

        Assert.Contains("private const string PauseIcon = \"\uE769\";", row);
        Assert.Contains("IsPlaying ? PauseIcon : PlayIcon", row);
        Assert.Contains("(IsPlaying ? \"Pause\" : \"Play\")", row);
    }
}
