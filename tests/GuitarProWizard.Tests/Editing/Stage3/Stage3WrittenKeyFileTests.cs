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
