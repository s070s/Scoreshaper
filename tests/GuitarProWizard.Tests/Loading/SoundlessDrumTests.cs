using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Drum notes of a Guitar Pro 7 file that name no drum.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SoundlessDrumTests
{
    private const string Sentence = "1 drum note that names no drum was left out; such a note makes no sound.";

    /// <summary>A bar of kick, a note without a drum, kick and a rest.</summary>
    private static byte[] Song()
    {
        byte[] bytes = TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex("\\track \"Drums\" \\instrument percussion :4 36 38 36 r"));
        var stream = new MemoryStream();
        stream.Write(bytes);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var document = ReadScoreText(archive);
            var notes = document.Root!.Element("Notes")!.Elements("Note").ToList();
            notes[1].Element("InstrumentArticulation")!.Value = "-1";
            archive.GetEntry("Content/score.gpif")!.Delete();
            using var writer = archive.CreateEntry("Content/score.gpif").Open();
            writer.Write(Encoding.UTF8.GetBytes(document.ToString(SaveOptions.DisableFormatting)));
        }

        return stream.ToArray();
    }

    private static XDocument ReadScoreText(ZipArchive archive)
    {
        using var entry = archive.GetEntry("Content/score.gpif")!.Open();
        return XDocument.Load(entry);
    }

    private static List<int> NotesPerBeat(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => beat.Notes.Count)];

    [Fact]
    public void ADrumNoteWithoutADrum_IsLeftOut_TheBeatIsARest_AndTheOpeningSaysSo()
    {
        var warnings = new List<string>();

        var score = SongProcessor.ReadScore(Song(), warnings, out _);

        Assert.Equal([1, 0, 1, 0], NotesPerBeat(score));
        Assert.Equal(Duration.Quarter, score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Duration);
        Assert.Single(warnings, warning => warning == Sentence);
        Assert.Equal([1, 0, 1, 0], NotesPerBeat(TestSongs.RoundTrip(score)));
    }
}
