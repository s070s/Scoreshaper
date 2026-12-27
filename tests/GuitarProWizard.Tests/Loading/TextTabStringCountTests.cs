using System.Text;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using TextTabWriter = GuitarProWizard.Core.Export.TextTabWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A text tab has three to ten lines, as many as a track can have strings.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class TextTabStringCountTests
{
    private const string OtherSize = "ScoreShaper reads 3 to 10";

    private static TextTabResult Read(string text) => TextTabReader.Read(Encoding.UTF8.GetBytes(text), "Sample");

    private static string Row(params string[] letters) => string.Concat(letters.Select(letter => $"{letter}|-0-|\n"));

    private static void AssertRefused(string text, string what)
    {
        var result = Read(text);

        Assert.Null(result.Score);
        Assert.Equal($"Line 1 of the text cannot be read as a tab: {what}. Nothing was opened.", result.Message);
    }

    [Theory]
    [InlineData("E4 B3 G3", "0.3 3.2 2.1 0.1")]
    [InlineData("E4 B3 G3 D3 A2 E2 B1 F#1 C#1", "0.9 3.8 2.5 0.1")]
    [InlineData("E4 B3 G3 D3 A2 E2 B1 F#1 C#1 G#0", "0.10 3.9 2.5 0.1")]
    public void RoundTrip_ATrackOfThreeNineOrTenStrings_KeepsStringsFretsAndTuning(string tuning, string notes)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"R\" . \\tuning {tuning} :4 {notes} |");

        var read = Read(TextTabWriter.Write(score.Tracks[0]).Text);

        Assert.Equal("", read.Message);
        var expected = score.Tracks[0].Staves[0];
        var actual = read.Score!.Tracks[0].Staves[0];
        Assert.Equal(expected.Tuning.Select(pitch => (int)pitch), actual.Tuning.Select(pitch => (int)pitch));
        Assert.Equal(
            expected.Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => ((int)note.String, (int)note.Fret)),
            actual.Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => ((int)note.String, (int)note.Fret)));
    }

    [Fact]
    public void ThreeLinesWithLetters_AreATrackOfThreeStrings()
    {
        var result = Read(Row("e", "B", "G"));

        Assert.Equal("", result.Message);
        Assert.Equal([64, 59, 55], result.Score!.Tracks[0].Staves[0].Tuning.Select(pitch => (int)pitch));
    }

    [Theory]
    [InlineData("Verse\n|-----------|\n|-----------|\n|-----------|\n")]
    [InlineData("A: - we met\nB: - we talked\nC: - we left\n")]
    public void ProseWithThreeLinesThatLookALittleLikeATab_IsNoSong(string text)
    {
        var result = Read(text);

        Assert.Null(result.Score);
        Assert.Equal(TextTabReader.NoTab, result.Message);
    }

    [Fact]
    public void ThreeLinesThatStandInARowAboveThem_AreMoreOfThatRow()
    {
        string text = Row("e", "B", "G", "D", "A", "E") + "\n" + Row("D", "A", "E");

        var result = Read(text);

        Assert.Single(result.Score!.Tracks);
        Assert.Equal(2, result.Score.MasterBars.Count);
        Assert.Equal(0, result.IgnoredLines);
    }

    [Fact]
    public void ThreeFaultyLinesWithLetters_AreNamed() =>
        AssertRefused("e|-s-|\nB|-s-|\nG|-s-|\n", "the sign \"s\" is not known");

    [Fact]
    public void TwoLinesWithLettersAndNoOtherTab_SayHowManyLinesAreRead()
    {
        var result = Read("Riff\n" + Row("e", "B"));

        Assert.Equal($"The tab in line 2 has 2 lines; {OtherSize}.", result.Message);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(12)]
    public void MoreThanTenLines_SaySoAndAskForAnEmptyLine(int lines)
    {
        var result = Read(Row([.. Enumerable.Repeat("E", lines)]));

        Assert.Null(result.Score);
        Assert.Equal($"The tab in line 1 has {lines} lines without an empty line; {OtherSize} lines in a row and needs an empty line between two rows.", result.Message);
    }

    [Theory]
    [InlineData("GDAEB")]
    [InlineData("GDAE")]
    public void TwoRowsWithoutAnEmptyLine_AreNotOneTrack(string letters)
    {
        string[] row = [.. letters.Select(letter => letter.ToString())];

        AssertRefused(Row(row) + Row(row), "these are two rows, so put an empty line between two rows");

        Assert.Equal("", Read(Row(row) + "\n" + Row(row)).Message);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(10)]
    public void NineOrTenLinesWithoutLetters_AskForAnEmptyLine(int lines)
    {
        string text = string.Concat(Enumerable.Repeat("|-0-|\n", lines));

        AssertRefused(text, $"{lines} tab lines without string letters stand together, so put an empty line between two rows");
    }

    [Theory]
    [InlineData("e B G D A E B F#")]
    [InlineData("e B G D A E B F# C# G#")]
    public void ARealEightOrTenStringTab_StillOpens(string letters)
    {
        var result = Read(Row(letters.Split(' ')));

        Assert.Equal("", result.Message);
        Assert.Equal(letters.Split(' ').Length, result.Score!.Tracks[0].Staves[0].Tuning.Count);
    }
}
