using AlphaTab.Model;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Tests.Pitch;

public class KeyPickTests
{
    [Theory]
    [InlineData("C Major", "C", KeyQuality.Major)]
    [InlineData("a minor", "A", KeyQuality.Minor)]
    [InlineData("F# Minor", "F#", KeyQuality.Minor)]
    [InlineData("C/Am", "C", KeyQuality.Major)]
    [InlineData("Gb/Ebm", "Gb", KeyQuality.Major)]
    [InlineData("C-Am", "C", KeyQuality.Major)]
    [InlineData("Am", "A", KeyQuality.Minor)]
    [InlineData("Bb", "Bb", KeyQuality.Major)]
    public void Parse_ReadsPickedKeysAndTheOlderSettings(string text, string root, KeyQuality quality)
    {
        Assert.Equal(new KeyPick(root, quality), KeyPick.Parse(text));
    }

    [Theory]
    [InlineData("")]
    [InlineData("H Major")]
    [InlineData("C Dorian")]
    [InlineData("C 1")]
    [InlineData("X/Am")]
    public void Parse_RefusesWhatNamesNoKey(string text)
    {
        Assert.Null(KeyPick.Parse(text));
    }

    [Fact]
    public void SentenceText_NamesBothKeysInSmallLetters_AndTheShortTextStaysForColumns()
    {
        var key = KeyNames.UsualKey(0);

        Assert.Equal("C major / A minor", key.SentenceText);
        Assert.Equal("C/Am", key.Text);
    }

    [Fact]
    public void TextIsRootAndQuality_AndAMinorIsTheSameKeyAsCMajor()
    {
        Assert.Equal("A Minor", new KeyPick("A", KeyQuality.Minor).Text);
        Assert.Equal(new KeyPick("C", KeyQuality.Major).Key, new KeyPick("A", KeyQuality.Minor).Key);
        Assert.Equal(-3, new KeyPick("C", KeyQuality.Minor).Signature);
        Assert.Equal(6, new KeyPick("F#", KeyQuality.Major).Signature);
        Assert.True(KeyNames.TryParse("A Minor", out var key) && key == KeyNames.UsualKey(0));
        Assert.False(KeyNames.TryParse("H Major", out _));
    }

    [Fact]
    public void ARootWithoutASignatureOfItsOwn_TakesTheUsualSpellingOfTheSameKey()
    {
        // D# Major would need 9 sharps: it is the key of Eb Major.
        Assert.Equal(-3, new KeyPick("D#", KeyQuality.Major).Signature);
        // Db Minor would need 8 flats: it is the key of C# Minor (E Major's notes).
        Assert.Equal(KeyNames.ClassOfSignature(4), new KeyPick("Db", KeyQuality.Minor).Key.Class);
    }

    [Fact]
    public void SongKey_IsTheFirstBarsKeySignatureAndType()
    {
        var minor = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 0.6 0.6 0.6 |");
        minor.MasterBars[0].KeySignature = (KeySignature)1;
        minor.MasterBars[0].KeySignatureType = KeySignatureType.Minor;
        var plain = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 0.6 0.6 0.6 |");

        Assert.Equal(new KeyPick("E", KeyQuality.Minor), SongKey.Of(minor));
        Assert.Equal(KeyPick.CMajor, SongKey.Of(plain));
    }

    [Fact]
    public void CFlat_ReadsBack_AndItsMinorIsTheKeyOfBMinor()
    {
        Assert.Equal(-7, KeyPick.Parse("Cb Major")!.Value.Signature);
        Assert.Equal(KeyPick.Parse("B Minor")!.Value.Key, KeyPick.Parse("Cb Minor")!.Value.Key);
        Assert.DoesNotContain("Cb", KeyPick.Roots);
        Assert.Null(KeyPick.Parse("E# Minor"));
        Assert.Null(KeyPick.Parse("H Major"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EverySignature_ReadsBackFromItsText(bool isMinor)
    {
        var signatures = Enumerable.Range(-7, 15).ToList();

        Assert.Equal(signatures, signatures.Select(signature => KeyPick.Parse(KeyPick.Of(signature, isMinor).Text)?.Signature ?? 99));
    }
}
