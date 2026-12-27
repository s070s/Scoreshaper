using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>The guide says which marks are drawn on one staff only.</summary>
[Collection(AlphaTabCollection.Name)]
public class FingerNumberViewTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PalmMute_IsDrawnOnTheTabOnly(bool isTabShown)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6{pm} 0.6 0.6 0.6 |");
        var staff = score.Tracks[0].Staves[0];
        staff.ShowTablature = isTabShown;
        staff.ShowStandardNotation = !isTabShown;

        Assert.Equal(isTabShown, Stage3Drawing.Texts(score).Any(text => text.Contains("P.M", StringComparison.Ordinal)));
    }
}
