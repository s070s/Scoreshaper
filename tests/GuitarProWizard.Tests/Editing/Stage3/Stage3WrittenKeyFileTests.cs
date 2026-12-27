using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage3;

/// <summary>
/// A written-pitch track (B flat clarinet, concert C) must show two sharps after a Guitar Pro save and reopen, not four: alphaTab's reader keeps the song's key in a file the app
/// wrote, but moves it itself in a file that names the part's nominal key (Guitar Pro 8 does), so the reader of this app gives both the same, concert, key.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage3WrittenKeyFileTests
{
    private const string Notes = "\\title \"T\" . \\track \"G\" :1 0.1 | 0.1 | 0.1 | 0.1 |";
    private const string ScoreEntry = "Content/score.gpif";
    private const string ClarinetPart = "<PartSounding><NominalKey>Bb</NominalKey><TranspositionPitch>-2</TranspositionPitch></PartSounding>";

    private static byte[] SavedClarinet()
    {
        var score = TestSongs.FromAlphaTex(Notes);
        Assert.True(new SetWrittenPitchCommand(0, 2).Apply(score).Success);
        return GuitarProWriter.ToBytes(score);
    }

    /// <summary>The file the way Guitar Pro 8 writes a B flat clarinet: the song's key in the bars, the part's nominal key and sounding pitch in the track, no Transpose element.</summary>
    private static byte[] AsGuitarProEightWritesIt(byte[] saved)
    {
        string gpif = ReadEntry(saved, ScoreEntry);
        gpif = Regex.Replace(gpif, "<Transpose>.*?</Transpose>", ClarinetPart);
        gpif = Regex.Replace(gpif, "<AccidentalCount>-?\\d+</AccidentalCount>", "<AccidentalCount>0</AccidentalCount>");
        var output = new MemoryStream();
        using (var zipOut = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            using var zipIn = new ZipArchive(new MemoryStream(saved));
            foreach (var entry in zipIn.Entries)
            {
                using var target = zipOut.CreateEntry(entry.FullName).Open();
                if (entry.FullName == ScoreEntry)
                {
                    target.Write(Encoding.UTF8.GetBytes(gpif));
                    continue;
                }

                using var source = entry.Open();
                source.CopyTo(target);
            }
        }

        return output.ToArray();
    }

    private static string ReadEntry(byte[] zipBytes, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(zipBytes));
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    private static int SharpsDrawn(Score score)
    {
        var bars = score.Tracks[0].Staves[0].Bars;
        var shown = WrittenKeySignature.Show(bars);
        try
        {
            return Stage3Drawing.Symbols(score).Count(symbol => symbol == MusicFontSymbol.AccidentalSharp);
        }
        finally
        {
            WrittenKeySignature.Restore(shown);
        }
    }

    private const string Mark = "<!-- Saved by ScoreShaper, format 1 -->";

    /// <summary>A clarinet or saxophone first, then a piano, all bars in one key.</summary>
    private static Score WindAndPiano(KeySignature key, int writtenAbove)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"C\" :1 0.1 | 0.1 | \\track \"P\" :1 0.1 | 0.1 |");
        foreach (var bar in score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars))
        {
            bar.KeySignature = key;
        }

        Assert.True(new SetWrittenPitchCommand(0, writtenAbove).Apply(score).Success);
        return score;
    }

    private static void AssertKeys(Score score, KeySignature key) =>
        Assert.All(score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars), bar => Assert.Equal(key, bar.KeySignature));

    private static void AssertFileKeys(byte[] saved, KeySignature key) =>
        Assert.All(Regex.Matches(ReadEntry(saved, ScoreEntry), "<AccidentalCount>(-?\\d+)</AccidentalCount>"), match => Assert.Equal((int)key, int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)));

    private static byte[] WithScoreText(byte[] saved, Func<string, string> change)
    {
        var output = new MemoryStream();
        using (var zipOut = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            using var zipIn = new ZipArchive(new MemoryStream(saved));
            foreach (var entry in zipIn.Entries)
            {
                using var target = zipOut.CreateEntry(entry.FullName).Open();
                if (entry.FullName == ScoreEntry)
                {
                    target.Write(Encoding.UTF8.GetBytes(change(ReadEntry(saved, ScoreEntry))));
                    continue;
                }

                using var source = entry.Open();
                source.CopyTo(target);
            }
        }

        return output.ToArray();
    }

    [Theory]
    [InlineData(1, 9)]
    [InlineData(1, 12)]
    [InlineData(0, 2)]
    [InlineData(1, 0)]
    public void ATrackWithTwoStaves_KeepsTheWrittenPitchOfBoth_AfterASave(int piano, int writtenAbove)
    {
        const string Piano = "\\track \"Piano\" \\instrument 0 :1 (c5 c3) | (c5 c3) |";
        const string Guitar = "\\track \"G\" :1 0.1 | 0.1 |";
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + (piano == 0 ? $"{Piano} {Guitar}" : $"{Guitar} {Piano}"));
        Assert.True(new SetStavesCommand(piano, true).Apply(score).Success);
        if (writtenAbove != 0)
        {
            Assert.True(new SetWrittenPitchCommand(piano, writtenAbove).Apply(score).Success);
        }

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(score));

        Assert.Equal([-writtenAbove, -writtenAbove], reopened.Tracks[piano].Staves.Select(staff => (int)staff.DisplayTranspositionPitch));
        AssertKeys(reopened, KeySignature.C);
    }

    [Theory]
    [InlineData(KeySignature.C, 2)]
    [InlineData(KeySignature.F, 2)]
    [InlineData(KeySignature.Eb, 2)]
    [InlineData(KeySignature.FSharp, 2)]
    [InlineData(KeySignature.Gb, 2)]
    [InlineData(KeySignature.C, 9)]
    public void AWindInstrumentAsFirstTrack_KeepsTheSoundingKey_SavedAndOpenedTwice(KeySignature key, int writtenAbove)
    {
        byte[] first = GuitarProWriter.ToBytes(WindAndPiano(key, writtenAbove));
        byte[] second = GuitarProWriter.ToBytes(ScoreReader.Load(first));

        AssertFileKeys(first, key);
        AssertFileKeys(second, key);
        AssertKeys(ScoreReader.Load(second), key);
        Assert.Single(Regex.Matches(ReadEntry(second, ScoreEntry), Mark));
    }

    [Fact]
    public void ClarinetPianoAndSaxophone_KeepTheSoundingKey()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"C\" :1 0.1 | \\track \"P\" :1 0.1 | \\track \"S\" :1 0.1 |");
        Assert.True(new SetWrittenPitchCommand(0, 2).Apply(score).Success);
        Assert.True(new SetWrittenPitchCommand(2, 9).Apply(score).Success);

        byte[] saved = GuitarProWriter.ToBytes(score);

        AssertFileKeys(saved, KeySignature.C);
        AssertKeys(ScoreReader.Load(saved), KeySignature.C);
    }

    [Fact]
    public void AFileOfGuitarPro_WithATransposedFirstTrack_IsInTheFilesKey()
    {
        byte[] file = WithScoreText(GuitarProWriter.ToBytes(WindAndPiano(KeySignature.C, 2)),
            text => Regex.Replace(Regex.Replace(text, "<!--.*?-->", ""), "<AccidentalCount>-?\\d+</AccidentalCount>", "<AccidentalCount>0</AccidentalCount>"));

        var score = ScoreReader.Load(file);

        AssertKeys(score, KeySignature.C);
        Assert.Equal(2, SharpsDrawn(score));
    }

    [Fact]
    public void AnOldFileOfTheApp_ComesBackWithTheFirstTracksKeyOnBothTracks()
    {
        // alphaTab's writer stored the first track's key moved back by its shift: -2 for concert C.
        byte[] old = WithScoreText(GuitarProWriter.ToBytes(WindAndPiano(KeySignature.C, 2)),
            text => Regex.Replace(text.Replace(Mark, "", StringComparison.Ordinal), "<AccidentalCount>-?\\d+</AccidentalCount>", "<AccidentalCount>-2</AccidentalCount>"));

        AssertKeys(ScoreReader.Load(old), KeySignature.C);
    }

    [Fact]
    public void TheMark_IsNotFoundInATitleWithItsWords()
    {
        var score = TestSongs.FromAlphaTex(Notes);
        score.Title = Mark;
        byte[] saved = GuitarProWriter.ToBytes(score);

        Assert.True(GuitarProWriter.HasAppMark(saved));
        Assert.False(GuitarProWriter.HasAppMark(WithScoreText(saved, text => text.Replace($"{Mark}</Encoding>", "</Encoding>", StringComparison.Ordinal))));
    }

    [Fact]
    public void APrintedPartOfThePiano_HasNoFlats()
    {
        var score = WindAndPiano(KeySignature.C, 2);

        var printed = ScoreReader.Load(SongParts.PrintableBytes(score, null));

        AssertKeys(printed, KeySignature.C);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AClarinetFile_KeepsConcertCInTheBars_AndDrawsTwoSharps(bool writtenByGuitarProEight)
    {
        byte[] saved = SavedClarinet();
        var score = ScoreReader.Load(writtenByGuitarProEight ? AsGuitarProEightWritesIt(saved) : saved);
        var staff = score.Tracks[0].Staves[0];

        Assert.Equal(-2, staff.DisplayTranspositionPitch);
        Assert.All(staff.Bars, bar => Assert.Equal(KeySignature.C, bar.KeySignature));
        Assert.Equal(2, SharpsDrawn(score));
    }

    /// <summary>alphaTab's reader moves the key of a Transpose element on a track after the first; the clarinet as the second track must come back in concert C too.</summary>
    [Fact]
    public void AClarinetAsSecondTrack_KeepsConcertCInTheBars_AfterASaveAndReopen()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" :1 0.1 | 0.1 | \\track \"C\" :1 0.1 | 0.1 |");
        Assert.True(new SetWrittenPitchCommand(1, 2).Apply(score).Success);

        var reopened = ScoreReader.Load(GuitarProWriter.ToBytes(score));
        var staff = reopened.Tracks[1].Staves[0];

        Assert.Equal(-2, staff.DisplayTranspositionPitch);
        Assert.All(staff.Bars, bar => Assert.Equal(KeySignature.C, bar.KeySignature));
        Assert.All(reopened.Tracks[0].Staves[0].Bars, bar => Assert.Equal(KeySignature.C, bar.KeySignature));
    }
}
