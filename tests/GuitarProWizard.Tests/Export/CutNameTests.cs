using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Export;

/// <summary>A name cut to a length never ends in half of an emoji.</summary>
public sealed class CutNameTests
{
    private const string Guitar = "\U0001F3B8";

    [Theory]
    [InlineData(59, 59)]
    [InlineData(58, 60)]
    public void AFileName_IsCutBeforeAnEmojiThatDoesNotFit(int letters, int length)
    {
        string name = new string('a', letters) + Guitar + "bbbb";

        Assert.Equal(name[..length], FileNamer.Shorten(name, 60));
    }

    [Fact]
    public void AHalfThatStandsAlone_BecomesAnUnderline()
    {
        Assert.Equal("a_b_", FileNamer.SafeName("a\uD83Cb\uDFB8"));
        Assert.Equal("a" + Guitar, FileNamer.SafeName("a" + Guitar));
    }

    [Fact]
    public void ShortNamesAndBeatTexts_AreCutTheSameWay()
    {
        Assert.Equal("abcdef...", TrackLayout.ShortNameOf("abcdef" + Guitar + "ghij"));
        Assert.Equal(new string('a', BeatText.MostShown - 2) + "…", BeatText.Shortened(new string('a', BeatText.MostShown - 2) + Guitar + "bbbb"));
        Assert.Equal("abc", TextCut.At("abcdef", 3));
    }
}
