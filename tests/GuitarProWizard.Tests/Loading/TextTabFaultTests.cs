using System.Text;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A faulty tab line is named and nothing is opened, so that no wrong bass appears from the lines that are left.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class TextTabFaultTests
{
    private const string Uneven = "it is not as long as the lines beside it, or its bar lines | stand in other places";

    private static TextTabResult Read(string text) => TextTabReader.Read(Encoding.UTF8.GetBytes(text), "Sample");

    /// <summary>The six lines of a row of one bar of 25 characters, all empty.</summary>
    private static List<string> Row() => [.. "eBGDAE".Select(letter => $"{letter}|{new string('-', 25)}|")];

    private static string With(int line, string newLine)
    {
        var row = Row();
        row[line] = newLine;
        return string.Join("\n", row) + "\n";
    }

    private static void AssertRefused(string text, int line, string what)
    {
        var result = Read(text);

        Assert.Null(result.Score);
        Assert.Equal($"Line {line} of the text cannot be read as a tab: {what}. Nothing was opened.", result.Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void AnUnknownSignOnAnyString_NamesThatLine(int line)
    {
        AssertRefused(With(line, $"{"eBGDAE"[line]}|-12s14-------------------|"), line + 1, "the sign \"s\" is not known");
    }

    [Theory]
    [InlineData("G|-X-----------------------|", "the sign \"X\" is not known")]
    [InlineData("G|-<12>--------------------|", "the sign \"<\" is not known")]
    [InlineData("G:-------------------------|", "the sign \":\" is not known")]
    [InlineData("G--------------------------", "it has no bar line | behind its string letter")]
    [InlineData("G|-------------------------|x2", "the sign \"x2\" is not known")]
    [InlineData("Gtr G|-------------------------|", "the text \"Gtr G\" in front of its first bar line is not a string letter")]
    public void AnotherFaultOnOneLine_NamesThatLine(string faulty, string what) => AssertRefused(With(2, faulty), 3, what);

    [Fact]
    public void ARepeatSignBehindEveryLine_IsNotADeadChord()
    {
        string text = string.Join("\n", Row().Select(line => line + "x4")) + "\n";

        AssertRefused(text, 1, "the sign \"x4\" is not known");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    public void ALineADashTooLong_InTheOnlyRow_IsNamed(int line)
    {
        AssertRefused(With(line, $"{"eBGDAE"[line]}|{new string('-', 26)}|"), line + 1, Uneven);
    }

    [Fact]
    public void ALineADashTooLong_InTheSecondRow_IsNamed()
    {
        string first = string.Join("\n", Row()) + "\n";

        AssertRefused(first + "\n" + With(3, $"D|{new string('-', 26)}|"), 11, Uneven);
    }

    [Fact]
    public void AFourLineTabWithOneDashTooMany_IsNamed_NotCalledNoTab() =>
        AssertRefused("e|-0-|\nB|-0--|\nG|-0-|\nD|-0-|\n", 2, Uneven);

    [Fact]
    public void TwoRowsWithoutAnEmptyLine_AskForOne()
    {
        string text = string.Join("\n", Row().Concat(Row())) + "\n";

        var result = Read(text);

        Assert.Null(result.Score);
        Assert.Equal("The tab in line 1 has 12 lines without an empty line; ScoreShaper reads 3 to 10 lines in a row and needs an empty line between two rows.", result.Message);
    }

    [Fact]
    public void WordsAboveATab_AndALineOfDashesUnderIt_StayIgnored()
    {
        string text = "Am: G C\nE: standard\n" + string.Join("\n", Row()) + "\n----------------\n";

        var result = Read(text);

        Assert.Equal("", result.Message);
        Assert.Equal(3, result.IgnoredLines);
    }

    [Fact]
    public void TheLetterH_IsTheStringB()
    {
        var result = Read("e|-0-|\nH|-0-|\nG|---|\nD|---|\nA|---|\nE|---|\n");

        Assert.Equal("", result.Message);
        Assert.Equal([64, 59, 55, 50, 45, 40], result.Score!.Tracks[0].Staves[0].Tuning.Select(pitch => (int)pitch));
    }
}
