using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using TextTabResult = GuitarProWizard.Core.Loading.TextTabResult;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Which rows of a text tab are one track: by bar numbers, string letters and instrument names.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class TextTabRowsTests : IDisposable
{
    private const string SixStrings = "eBGDAE";
    private const string FourStrings = "GDAE";

    private readonly TempFolder temp = new("texttabrows");

    public void Dispose() => temp.Dispose();

    /// <summary>A row of one bar for each fret, played on the top line, under the given lines (a name, bar numbers).</summary>
    private static string Row(string letters, int[] frets, params string[] above)
    {
        var lines = letters.Select((letter, line) =>
            $"{(letter == ' ' ? "" : letter.ToString())}|{string.Join("|", frets.Select(fret => (line == 0 ? $"-{fret}" : "").PadRight(13, '-')))}|");
        return string.Join("\n", above.Concat(lines)) + "\n\n";
    }

    private static string Guitar(int fret, params string[] above) => Row(SixStrings, [fret], above);

    private static TextTabResult Read(string text) => TextTabReader.Read(Encoding.UTF8.GetBytes(text), "Sample");

    private static Score Open(string text)
    {
        var result = Read(text);
        Assert.Equal("", result.Message);
        return result.Score!;
    }

    /// <summary>The frets of each track's notes in the order of its bars.</summary>
    private static List<string> Frets(Score score) =>
        [.. score.Tracks.Select(track => string.Join(" ", track.Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats)
            .SelectMany(beat => beat.Notes).Select(note => (int)note.Fret)))];

    private static List<string> Names(Score score) => [.. score.Tracks.Select(track => track.Name)];

    private string Notice(string text)
    {
        string path = Path.Combine(temp.Path, "rows.txt");
        File.WriteAllText(path, text);
        return EditorSongs.Open(path, "", "").Song!.Notice;
    }

    [Fact]
    public void TwoRowsWithoutNumbers_AreOneTrackOfFourBars()
    {
        var score = Open(Row(SixStrings, [1, 2]) + Row(SixStrings, [3, 4]));

        Assert.Equal(["1 2 3 4"], Frets(score));
        Assert.Equal(4, score.MasterBars.Count);
    }

    [Fact]
    public void ASixLineAndAFourLineTab_StayTwoTracks() =>
        Assert.Equal(["1", "2"], Frets(Open(Guitar(1) + Row(FourStrings, [2]))));

    [Fact]
    public void OtherLetters_StayATrackOfTheirOwn() =>
        Assert.Equal(["1", "2"], Frets(Open(Guitar(1) + Row("eBGDAD", [2]))));

    [Fact]
    public void TwoTabsThatBothStartAtBar1_StayTwoTracks() =>
        Assert.Equal(["1", "2"], Frets(Open(Guitar(1, "  1") + Guitar(2, "  1"))));

    [Fact]
    public void ARowWithoutNumbers_GoesOnAfterANumberedRow_AndTheNextNumberCounts() =>
        Assert.Equal(["1 2 3"], Frets(Open(Guitar(1, "  1") + Guitar(2) + Guitar(3, "  3"))));

    [Fact]
    public void BeatCountsAboveARow_AreNoBarNumbers()
    {
        string text = Guitar(1, "  1 2 3 4") + Guitar(2, "  1 2 3 4");

        Assert.Equal(["1 2"], Frets(Open(text)));
        Assert.Equal(2, Read(text).IgnoredLines);
    }

    [Fact]
    public void TenRowsOfOneGuitar_AreNamedInTheNotice()
    {
        string text = string.Concat(Enumerable.Range(1, 10).Select(fret => Guitar(fret)));

        Assert.Contains("10 rows were read as one track.", Notice(text));
    }

    [Fact]
    public void GuitarAndBassByTurns_AreTwoTracksWithAllBarsInOrder_AndTheNoticeCountsThem()
    {
        string text = string.Concat(Enumerable.Range(1, 10).Select(fret => Guitar(fret) + Row(FourStrings, [fret])));

        Assert.Equal(["1 2 3 4 5 6 7 8 9 10", "1 2 3 4 5 6 7 8 9 10"], Frets(Open(text)));
        Assert.Contains("20 rows were read as 2 tracks.", Notice(text));
    }

    [Fact]
    public void NumberedRows_HaveNoRowSentence() =>
        Assert.DoesNotContain("read as one", Notice(Guitar(1, "  1") + Guitar(2, "  2")));

    [Fact]
    public void TwoGuitarsNamedAboveTheirRows_AreTwoTracksWithTheseNames()
    {
        var score = Open(Guitar(1, "Gtr 1") + Guitar(2, "Gtr 2") + Guitar(3, "Gtr 1") + Guitar(4, "Gtr 2"));

        Assert.Equal(["1 3", "2 4"], Frets(score));
        Assert.Equal(["Gtr 1", "Gtr 2"], Names(score));
    }

    [Fact]
    public void RowsNumbered1122_AreTwoTracksOfTwoBars() =>
        Assert.Equal(["1 3", "2 4"], Frets(Open(Guitar(1, "  1") + Guitar(2, "  1") + Guitar(3, "  2") + Guitar(4, "  2"))));

    [Fact]
    public void SectionNamesAndASingleInstrumentName_KeepNoRowsApart()
    {
        string[] above = ["[Verse]", "[Solo]", "[Guitar Solo]", "Intro (acoustic)", "Rhythm Fill 1", "[Lead]", "[Chorus]", "Am   C"];

        var score = Open(string.Concat(above.Select((name, index) => Guitar(index + 1, name))));

        Assert.Equal(["1 2 3 4 5 6 7 8"], Frets(score));
    }

    [Fact]
    public void RhythmGuitarAndSoloGuitar_AreTwoTracks()
    {
        var score = Open(Guitar(1, "Rhythm Guitar") + Guitar(2, "Solo Guitar") + Guitar(3, "Rhythm Guitar") + Guitar(4, "Solo Guitar"));

        Assert.Equal(["1 3", "2 4"], Frets(score));
    }

    [Fact]
    public void ASectionWordBesideANumberedGuitar_IsThatGuitar()
    {
        var score = Open(Guitar(1, "Gtr. 1") + Guitar(2, "Gtr. 2 (clean)") + Guitar(3, "Gtr. 1") + Guitar(4, "Solo (Gtr. 2)"));

        Assert.Equal(["1 3", "2 4"], Frets(score));
        Assert.Equal(["Gtr. 1", "Gtr. 2"], Names(score));
    }

    [Fact]
    public void ABassSolo_GoesOnInTheBass()
    {
        var score = Open(Guitar(1, "Bass") + Guitar(2, "Guitar") + Guitar(3, "Bass Solo"));

        Assert.Equal(["1 3", "2"], Frets(score));
    }

    [Fact]
    public void ARowWithoutLetters_HasTheTuningOfTheRowWithLetters()
    {
        var score = Open(Row("eBGDAD", [1]) + Row("      ", [2]));

        Assert.Equal(["1 2"], Frets(score));
        Assert.Equal([64, 59, 55, 50, 45, 38], score.Tracks[0].Staves[0].Tuning.Select(pitch => (int)pitch));
    }

    [Fact]
    public void ASingleDOnTheLowestLine_GivesDropD()
    {
        var score = Open(Row("     D", [1]));

        Assert.Equal([64, 59, 55, 50, 45, 38], score.Tracks[0].Staves[0].Tuning.Select(pitch => (int)pitch));
    }

    [Fact]
    public void APartlyLetteredRowAndARowWithoutLetters_AreOneTrackInDropD()
    {
        var score = Open(Row("     D", [1]) + Row("      ", [2]));

        Assert.Equal(["1 2"], Frets(score));
        Assert.Equal([64, 59, 55, 50, 45, 38], score.Tracks[0].Staves[0].Tuning.Select(pitch => (int)pitch));
    }

    [Fact]
    public void AFourLineRowWithoutLetters_AfterASixLineRow_IsABassInStandardTuning()
    {
        var score = Open(Row("eBGDAD", [1]) + Row("    ", [2]));

        Assert.Equal([43, 38, 33, 28], score.Tracks[1].Staves[0].Tuning.Select(pitch => (int)pitch));
    }

    [Fact]
    public void AFileWithThreeTracksThatScoreShaperWrote_OpensAsBefore()
    {
        const string Bars = "\\tuning E4 B3 G3 D3 A2 E2 :4 1.1 2.1 3.1 4.1 | 5.1 6.1 7.1 8.1 | 9.1 8.1 7.1 6.1 | 5.1 4.1 3.1 2.1 ";
        var score = TestSongs.FromAlphaTex($"\\title \"T\" . \\track \"Lead Guitar\" {Bars} \\track \"Rhythm Guitar\" {Bars} \\track \"Second\" {Bars}");

        var read = Open(TextTabWriter.WriteAll(score).Text);

        Assert.Equal(Frets(score), Frets(read));
    }
}
