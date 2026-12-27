using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using TextTabResult = GuitarProWizard.Core.Loading.TextTabResult;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Text tabs that are laid out or typed in other ways: the letter H, spaced-out lines, parts of rows, look-alike signs and a pickup.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class TextTabLayoutTests : IDisposable
{
    private const string Empty = "------------";
    private const string PickupSentence = "The first bar is shorter than the others and was read as a pickup.";

    private readonly TempFolder temp = new("texttablayout");

    public void Dispose() => temp.Dispose();

    /// <summary>One row of one bar: the string letters and a note on each line.</summary>
    private static string Row(string letters, params int[] frets) => string.Concat(letters.Select((letter, line) => $"{letter}|-{frets[line]}----------|\n"));

    private static string SixStringRow(int fret) => Row("eBGDAE", fret, fret, fret, fret, fret, fret);

    private static TextTabResult Read(string text) => TextTabReader.Read(Encoding.UTF8.GetBytes(text), "Sample");

    private static Score Open(string text)
    {
        var result = Read(text);
        Assert.Equal("", result.Message);
        return result.Score!;
    }

    /// <summary>Each note as bar, start in the bar, string (1 is the lowest) and fret.</summary>
    private static List<string> Notes(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats.SelectMany(beat => beat.Notes.OrderBy(note => note.String)
            .Select(note => $"{bar.Index}:{beat.PlaybackStart}:{(int)note.String}.{(int)note.Fret}")))];

    private static List<int> Tuning(Score score) => [.. score.Tracks[0].Staves[0].Tuning.Select(pitch => (int)pitch)];

    private string Notice(string text)
    {
        string path = Path.Combine(temp.Path, "layout.txt");
        File.WriteAllText(path, text);
        return EditorSongs.Open(path, "", "").Song!.Notice;
    }

    [Fact]
    public void TheGermanLetters_AreAGuitarWithAllItsNotes()
    {
        var score = Open(Row("EHGDAE", 1, 2, 3, 4, 5, 6));

        Assert.Equal([64, 59, 55, 50, 45, 40], Tuning(score));
        Assert.Equal(["0:0:1.6", "0:0:2.5", "0:0:3.4", "0:0:4.3", "0:0:5.2", "0:0:6.1"], Notes(score));
    }

    [Theory]
    [InlineData("T ")]
    [InlineData("Riff 1 e")]
    [InlineData("<pre>e")]
    public void ALineWithOtherTextInFront_OpensNothingAndIsNamed(string front)
    {
        var result = Read($"{front}|-0-|\nB|-0-|\nG|---|\nD|---|\nA|---|\nE|---|\n");

        Assert.Null(result.Score);
        Assert.StartsWith("Line 1 of the text cannot be read as a tab: the text ", result.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ABracketOverOneBarAboveATab_IsIgnored()
    {
        var result = Read("1.|-----|\n" + SixStringRow(1));

        Assert.Equal("", result.Message);
        Assert.Equal(1, result.IgnoredLines);
        Assert.Equal("", result.ReaderNotice);
    }

    [Theory]
    [InlineData("\n\n")]
    [InlineData("\r\r\n")]
    public void AnEmptyLineAfterEveryLine_OpensLikeThePlainTab(string lineEnd)
    {
        string plain = Row("eBGDAE", 1, 2, 3, 4, 5, 6);

        var score = Open(plain.Replace("\n", lineEnd));

        Assert.Equal(Notes(Open(plain)), Notes(score));
        Assert.Equal(Tuning(Open(plain)), Tuning(score));
    }

    [Fact]
    public void SpacedOutRows_AreTwoBars_WithOneOrTwoEmptyLinesBetweenThem()
    {
        string first = SixStringRow(1).TrimEnd('\n').Replace("\n", "\n\n");
        string second = SixStringRow(2).TrimEnd('\n').Replace("\n", "\n\n");

        foreach (string between in (string[])["\n\n", "\n\n\n"])
        {
            var score = Open(first + between + second + "\n");

            Assert.Single(score.Tracks);
            Assert.Equal(2, score.MasterBars.Count);
        }
    }

    [Theory]
    [InlineData("AE", "0:2.1", "0:1.3")]
    [InlineData("eB", "0:6.3", "0:5.1")]
    public void TwoLinesBetweenTwoRows_AreThoseStringsOfARow(string letters, string higher, string lower)
    {
        string part = Row(letters, int.Parse(higher.Split('.')[1], System.Globalization.CultureInfo.InvariantCulture), int.Parse(lower.Split('.')[1], System.Globalization.CultureInfo.InvariantCulture));

        var score = Open(SixStringRow(7) + "\n" + part + "\n" + SixStringRow(9));

        var middle = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats.SelectMany(beat => beat.Notes).Select(note => $"0:{(int)note.String}.{(int)note.Fret}").Order().ToList();
        Assert.Equal(3, score.MasterBars.Count);
        Assert.Equal(new[] { higher, lower }.Order().ToList(), middle);
    }

    [Fact]
    public void LoneLinesThatFitNoRow_AreNamedInTheNotice()
    {
        string lone = "e|-1----------|\nG|-1----------|\n";

        var result = Read(SixStringRow(1) + "\n" + lone);

        Assert.Equal("Line 8: a tab of 2 lines was left out.", result.ReaderNotice);
        Assert.Equal("Line 8: a tab of 2 lines was left out, and 1 more.", Read(SixStringRow(1) + "\n" + lone + "\n" + lone).ReaderNotice);
        Assert.EndsWith(" Line 8: a tab of 2 lines was left out.", Notice(SixStringRow(1) + "\n" + lone), StringComparison.Ordinal);
    }

    [Fact]
    public void ALegendLineAndRuledLines_DoNotStopTheTab()
    {
        Assert.Single(Open(SixStringRow(1) + "\ne|--5h7--|\n").MasterBars);
        Assert.Equal("", Read(SixStringRow(1) + "\n|-----|\n|-----|\n|-----|\n").ReaderNotice);
    }

    [Fact]
    public void ABassTabAndACommentLine_OpenAsBefore()
    {
        var result = Read("Play it slowly\n" + Row("GDAE", 1, 2, 3, 4));

        Assert.Equal([43, 38, 33, 28], Tuning(result.Score!));
        Assert.Equal(1, result.IgnoredLines);
        Assert.Equal("", result.ReaderNotice);
    }

    [Theory]
    [InlineData('\u2013', false)]
    [InlineData('\u00A0', false)]
    [InlineData('\u0096', true)]
    [InlineData('\u00A0', true)]
    public void LongDashesAndNoBreakSpaces_GiveTheSameNotes(char sign, bool isOldWindowsFile)
    {
        string plain = Row("eBGDAE", 1, 2, 3, 4, 5, 6);
        string typed = plain.Replace("--", "-" + sign, StringComparison.Ordinal);
        var bytes = isOldWindowsFile ? Encoding.Latin1.GetBytes(typed) : Encoding.UTF8.GetBytes(typed);

        var result = TextTabReader.Read(bytes, "Sample");

        Assert.Equal("", result.Message);
        Assert.Equal(Notes(Open(plain)), Notes(result.Score!));
    }

    [Fact]
    public void ALineThatLostAPlace_IsNamed_AlsoWithLongDashes()
    {
        var result = Read("e|-0\u2013|\nB|-0\u2013|\nG|-0|\nD|-0\u2013|\n");

        Assert.StartsWith("Line 3 of the text cannot be read as a tab: it is not as long", result.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(":8 3.6 |", 480)]
    [InlineData(":8 3.6 5.6 7.6 |", 1440)]
    public void APickup_ComesBackWithItsStartsAndLengths(string pickup, int secondBarStart)
    {
        var score = TestSongs.FromAlphaTex($"\\title \"R\" . \\tuning E4 B3 G3 D3 A2 E2 \\ac {pickup} :4 1.6 2.6 3.6 4.6 | 5.6 6.6 7.6 8.6 |");

        var result = Read(TextTabWriter.Write(score.Tracks[0]).Text);

        Assert.Equal("", result.Message);
        Assert.True(result.Score!.MasterBars[0].IsAnacrusis);
        Assert.Equal(secondBarStart, (int)result.Score.MasterBars[1].Start);
        Assert.Equal(Lengths(score), Lengths(result.Score));
        Assert.Equal(PickupSentence, result.ReaderNotice);
    }

    private static List<string> Lengths(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => $"{beat.PlaybackStart}:{beat.PlaybackDuration}:{beat.Notes.Count}")];

    /// <summary>A six-line tab of the given bar widths in eighths, each with a note on its first eighth.</summary>
    private static string BarsOf(params int[] eighths) => string.Concat("eBGDAE".Select((letter, line) =>
        $"{letter}|{string.Join("|", eighths.Select(width => (line == 0 ? "-1" : "").PadRight((width * 3) + 1, '-')))}|\n"));

    [Theory]
    [InlineData(new[] { 8, 8, 8 })]
    [InlineData(new[] { 8, 3, 8 })]
    [InlineData(new[] { 7, 8, 9 })]
    [InlineData(new[] { 3 })]
    public void ATabWithoutAShortFirstBar_GetsNoPickup(int[] eighths)
    {
        var result = Read(BarsOf(eighths));

        Assert.Equal("", result.Message);
        Assert.False(result.Score!.MasterBars[0].IsAnacrusis);
        Assert.Equal("", result.ReaderNotice);
    }
}
