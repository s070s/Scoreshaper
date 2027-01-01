using AlphaTab;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The Editor's page writes section names in a row of its own above the line, so they never stand on a chord name or a sign.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class PageSectionNameTests
{
    private const double PageWidth = 1100;

    private static List<string> LabelsOf(string alphaTex)
    {
        using var page = new EditorPage(TestSongs.FromAlphaTex(alphaTex), [0], EditorLayout.Page, PageWidth);
        return [.. page.DrawWindow(0).SelectMany(line => line.Labels).Select(label => label.Text)];
    }

    [Fact]
    public void ASectionNameOnABeatWithAChordName_StandsInTheBandAboveTheLine()
    {
        var labels = LabelsOf("\\title \"T\" . \\section \"A\" \"Verse\" :4 3.6{ch \"G5\"} 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 |");

        Assert.Equal(["A Verse"], labels);
        Assert.False(EditorPage.ElementSettings().Notation.Elements.Get(NotationElement.EffectMarker));
    }

    [Fact]
    public void APageWithoutSectionNames_GetsNoBand()
    {
        Assert.Empty(LabelsOf("\\title \"T\" . :4 3.6{ch \"G5\"} 3.6 3.6 3.6 | 3.6 3.6 3.6 3.6 |"));
    }
}
