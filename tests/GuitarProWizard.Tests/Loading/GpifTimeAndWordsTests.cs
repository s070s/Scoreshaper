using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The time marks of a Guitar Pro 6 to 8 file count seconds, and its words stand under the notes only when the file says so.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class GpifTimeAndWordsTests
{
    private const string ScoreEntry = "Content/score.gpif";

    private static string ScoreTextOf(byte[] saved)
    {
        using var zip = new ZipArchive(new MemoryStream(saved));
        using var reader = new StreamReader(zip.GetEntry(ScoreEntry)!.Open());
        return reader.ReadToEnd();
    }

    private static byte[] WithScoreText(byte[] saved, Func<string, string> change)
    {
        var output = new MemoryStream();
        using (var zipOut = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            using var target = zipOut.CreateEntry(ScoreEntry).Open();
            target.Write(Encoding.UTF8.GetBytes(change(ScoreTextOf(saved))));
            target.Close();
            using var zipIn = new ZipArchive(new MemoryStream(saved));
            foreach (var entry in zipIn.Entries.Where(entry => entry.FullName != ScoreEntry))
            {
                using var other = zipOut.CreateEntry(entry.FullName).Open();
                using var from = entry.Open();
                from.CopyTo(other);
            }
        }

        return output.ToArray();
    }

    /// <summary>Whole notes, one bar each two seconds, with a time mark on the first beat of one bar.</summary>
    private static Score Marked(int bars, int markedBar, double thousandths)
    {
        var score = TestSongs.FromAlphaTex(". :1 " + string.Concat(Enumerable.Repeat("0.6 | ", bars)));
        var beat = score.Tracks[0].Staves[0].Bars[markedBar].Voices[0].Beats[0];
        beat.ShowTimer = true;
        beat.Timer = thousandths;
        return score;
    }

    private static double? TimerOf(Score score, int bar) => score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Timer;

    [Fact]
    public void ATimeMark_IsWrittenInSeconds_ReadInThousandths_AndTheSongKeepsItsOwnNumber()
    {
        var score = Marked(30, 24, 49000);

        byte[] saved = GuitarProWriter.ToBytes(score);

        Assert.Contains("<Timer>49</Timer>", ScoreTextOf(saved), StringComparison.Ordinal);
        Assert.Equal(49000, TimerOf(score, 24));
        var opened = ScoreReader.Load(saved);
        Assert.Equal(49000, TimerOf(opened, 24));

        MidiWriter.Generate(opened);

        Assert.InRange(TimerOf(opened, 24)!.Value, 47999, 48001);
        Assert.Contains("<Timer>48</Timer>", ScoreTextOf(GuitarProWriter.ToBytes(opened)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(150, "48931", 48931)]
    [InlineData(5, "49", 49000)]
    public void AnOlderFileWithThousandths_AndAShortPartWithSeconds_AreReadRight(int bars, string inTheFile, double expected)
    {
        byte[] saved = WithScoreText(GuitarProWriter.ToBytes(Marked(bars, 0, 1000)),
            text => text.Replace("<Timer>1</Timer>", $"<Timer>{inTheFile}</Timer>", StringComparison.Ordinal));

        var score = ScoreReader.Load(saved);

        Assert.Equal(expected, TimerOf(score, 0));
    }

    /// <summary>Two tracks whose words the file marks with <paramref name="dispatched"/>; the beats hold what alphaTab's writer put there.</summary>
    private static byte[] Worded(string dispatched, string beatWord)
    {
        var score = TestSongs.FromAlphaTex("\\track \"A\" :4 0.6 2.6 3.6 5.6 | \\track \"B\" :4 0.6 2.6 3.6 5.6 |");
        foreach (var track in score.Tracks)
        {
            var beat = track.Staves[0].Bars[0].Voices[0].Beats[0];
            beat.Lyrics = [.. new[] { beatWord }];
        }

        string words = $"<Lyrics dispatched=\"{dispatched}\"><Line><Text><![CDATA[la li lu]]></Text><Offset>0</Offset></Line></Lyrics>";
        return WithScoreText(GuitarProWriter.ToBytes(score), text =>
        {
            string without = Regex.Replace(text, "<Lyrics dispatched=\"true\"\\s*(/>|>.*?</Lyrics>)", "", RegexOptions.Singleline);
            return Regex.Replace(without, "<Track id=\"[0-9]+\">", track => track.Value + words);
        });
    }

    private static int BeatsWithWords(Score score) =>
        ScoreFacts.AllBeats(score).Count(beat => beat.Lyrics?.Any(line => line.Length > 0) == true);

    [Theory]
    [InlineData("la")]
    [InlineData("")]
    public void WordsThatAreNotForTheNotes_StandOnceInTheNotice_WithOneWarning(string beatWord)
    {
        byte[] bytes = Worded("false", beatWord);

        var score = ScoreReader.Load(bytes);
        var warnings = new List<string>();
        Core.Batch.SongProcessor.ReadScore(bytes, warnings, out _);

        Assert.Equal(0, BeatsWithWords(score));
        Assert.EndsWith($"{OldSongWords.Heading}\nla li lu", score.Notices, StringComparison.Ordinal);
        Assert.Single(warnings, warning => warning == OldSongWords.Warning);
    }

    [Fact]
    public void WordsThatAreForTheNotes_StayUnderThem()
    {
        byte[] bytes = Worded("true", "la");

        var score = ScoreReader.Load(bytes);
        var warnings = new List<string>();
        Core.Batch.SongProcessor.ReadScore(bytes, warnings, out _);

        Assert.True(BeatsWithWords(score) >= 2);
        Assert.DoesNotContain(OldSongWords.Heading, score.Notices ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain(OldSongWords.Warning, warnings);
    }
}
