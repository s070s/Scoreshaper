using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Editing;

public class ChordTokenTests
{
    [Theory]
    [InlineData("Am7", "A", "Minor 7", "None", "", 0)]
    [InlineData("C/E", "C", "Major", "None", "E", 0)]
    [InlineData("Bb", "Bb", "Major", "None", "", 0)]
    [InlineData("Cmaj7(add9)", "C", "Major 7", "9", "", 0)]
    [InlineData("G^1", "G", "Major", "None", "", 1)]
    [InlineData("vii°", "VII", "Diminished", "None", "", 0)]
    [InlineData("bVII", "bVII", "Major", "None", "", 0)]
    [InlineData("ii7", "II", "Minor 7", "None", "", 0)]
    public void AChordWord_SplitsIntoItsParts_AndIsWrittenBackTheSame(string word, string root, string quality, string added, string bass, int inversion)
    {
        var token = ChordToken.Parse(word);

        Assert.Equal(new ChordToken(root, quality, added, bass, inversion), token);
        Assert.Equal(word, token!.Text);
    }

    [Fact]
    public void NoChord_UnknownWords_AndImpossibleInversions_AreToldApart()
    {
        Assert.True(ChordToken.Parse("-")!.IsNoChord);
        Assert.Null(ChordToken.Parse("Hm"));
        Assert.Null(ChordToken.Parse("C(add10)"));
        Assert.Null(ChordToken.Parse("C^3"));
        Assert.Equal(2, BarChords.Parse("C^2")!.Inversion);
    }

    [Fact]
    public void AChordList_IsReadWordByWord_AndJoinedWithSpaces()
    {
        var tokens = ChordToken.ParseAll("I-vi-IV-V", out var unknown);

        Assert.Empty(unknown);
        Assert.Equal("I vi IV V", ChordToken.Join(tokens));
        Assert.Equal(2, ChordToken.ParseAll("Am Xq -", out var bad).Count);
        Assert.Equal(["Xq"], bad);
    }

    [Fact]
    public void ChordsThatFit_CMajor_AreTheChordsOfItsSteps()
    {
        var fits = ChordFit.For(new ScaleChoice(ScaleTable.Find("Major")!, 0)).Select(token => token.Text).ToList();

        Assert.Equal(["C", "Cmaj7", "Dm", "Dm7", "Em", "Em7", "F", "Fmaj7", "G", "G7", "Am", "Am7", "Bdim", "Bm7b5"], fits);
    }

    [Fact]
    public void ChordsThatFit_DMinor_AreSpelledWithFlats()
    {
        var fits = ChordFit.For(new ScaleChoice(ScaleTable.Find("Natural Minor")!, 2)).Select(token => token.Text).ToList();

        Assert.Contains("Bb", fits);
        Assert.Contains("Dm", fits);
        Assert.DoesNotContain("A#", fits);
    }
}
