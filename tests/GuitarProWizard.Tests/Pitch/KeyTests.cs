using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Pitch;

[Collection(AlphaTabCollection.Name)]
public sealed class KeyTests
{
    [Theory]
    [InlineData("C/Am", 0, 0)]
    [InlineData("G", 7, 1)]
    [InlineData("Em", 7, 1)]
    [InlineData("Gb/Ebm", 6, -6)]
    [InlineData("F#m", 9, 3)]
    [InlineData("bb", 10, -2)]
    public void TryParse_ReadsKeyNames(string text, int keyClass, int signature)
    {
        Assert.True(KeyNames.TryParse(text, out MusicalKey key));
        Assert.Equal(keyClass, key.Class);
        Assert.Equal(signature, key.Signature);
    }

    [Theory]
    [InlineData("C/Em")]
    [InlineData("H")]
    [InlineData("")]
    [InlineData("Bridge")]
    public void TryParse_RejectsWrongKeys(string text) => Assert.False(KeyNames.TryParse(text, out _));

    [Fact]
    public void Text_PutsTheMajorKeyFirst()
    {
        Assert.Equal("C/Am", KeyNames.UsualKey(0).Text);
        Assert.Equal("Eb/Cm", KeyNames.UsualKey(3).Text);
        Assert.Equal("F#/D#m", KeyNames.UsualKey(6).Text);
        Assert.Equal("Bb/Gm", KeyNames.UsualKey(10).Text);
    }

    [Fact]
    public void Shift_KeepsFlatSpellingForSixAccidentals()
    {
        Assert.Equal("Gb/Ebm", KeyNames.Shift(new MusicalKey(5, -1), 1).Text);
        Assert.Equal("F#/D#m", KeyNames.Shift(new MusicalKey(7, 1), -1).Text);
        Assert.Equal("D/Bm", KeyNames.Shift(new MusicalKey(0, 0), 2).Text);
    }

    [Fact]
    public void Find_CMajorScale_IsCertain()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |");

        var key = KeyFinder.Find(score);

        Assert.Equal("C/Am", key.Text);
        Assert.False(key.IsUnclear);
        Assert.Equal(1.0, key.Coverage);
    }

    [Fact]
    public void Find_PentatonicRiff_ListsEveryTiedKey()
    {
        // B minor pentatonic: B D E F# A fits D/Bm, G/Em and A/F#m equally; the file has no matching key signature.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |");

        var key = KeyFinder.Find(score);

        Assert.True(key.IsUnclear);
        Assert.Equal("D/Bm | G/Em | A/F#m", key.Text);
    }

    [Fact]
    public void Find_TieIsSettledByAMatchingKeySignatureOnly()
    {
        var withSignature = TestSongs.FromAlphaTex("\\title \"T\" . \\ks G :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |");
        var otherSignature = TestSongs.FromAlphaTex("\\title \"T\" . \\ks F :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |");

        Assert.Equal("G/Em", KeyFinder.Find(withSignature).Text);
        Assert.True(KeyFinder.Find(otherSignature).IsUnclear);
    }

    [Fact]
    public void Find_PitchesWinOverTheKeySignature()
    {
        // C major notes written under a two-sharp signature: the notes decide.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ks D :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |");

        Assert.Equal("C/Am", KeyFinder.Find(score).Text);
    }

    [Fact]
    public void Find_UsesTheFileSpellingWhenItNamesTheSameKey()
    {
        // Gb major notes: Gb Ab Bb Cb Db Eb F; the file says 6 flats, so Gb/Ebm and not F#/D#m.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\ks Gb :4 2.6 4.6 6.6 2.5 | 4.5 6.5 3.4 r |");

        Assert.Equal("Gb/Ebm", KeyFinder.Find(score).Text);
    }

    [Fact]
    public void Find_LeavesOutDrumsAndDeadNotes()
    {
        var score = TrackSongs.Build(
            "\\track \"Guitar\" :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |",
            "\\track \"Drums\" \\instrument percussion :4 37 39 42 44 | 46 49 51 54 |");

        Assert.Equal("C/Am", KeyFinder.Find(score).Text);
        Assert.False(KeyFinder.Find(TrackSongs.Build("\\track \"Drums\" \\instrument percussion :4 36 38 r r |")).HasNotes);
    }

    [Fact]
    public void Find_WeighsNotesByHowLongTheySound()
    {
        // Mostly C major with one short F#: C/Am wins and the fit is below 100%.
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :2 3.5 0.4 | :2 2.4 3.4 | :2 0.3 2.3 | :16 2.6 r r r :4 r r r |");

        var key = KeyFinder.Find(score);

        Assert.Equal("C/Am", key.Text);
        Assert.True(key.Coverage < 1);
    }

    [Theory]
    [InlineData(0, 2, TransposeDirection.Nearest, 2)]
    [InlineData(0, 7, TransposeDirection.Nearest, -5)]
    [InlineData(0, 6, TransposeDirection.Nearest, 6)]
    [InlineData(0, 7, TransposeDirection.Up, 7)]
    [InlineData(0, 2, TransposeDirection.Down, -10)]
    [InlineData(4, 4, TransposeDirection.Down, 0)]
    public void Distance_FollowsTheDirection(int from, int to, TransposeDirection direction, int expected) =>
        Assert.Equal(expected, PitchPlanner.Distance(from, to, direction));
}
