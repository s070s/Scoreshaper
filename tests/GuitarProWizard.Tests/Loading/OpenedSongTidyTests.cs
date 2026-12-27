using System.IO.Compression;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Midi;
using GuitarProWizard.Tests.Tracks;
using Chord = AlphaTab.Model.Chord;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Repairs while a song is opened: track names, bar numbering rules, ring finger barres and errors of our own song text.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OpenedSongTidyTests : IDisposable
{
    private const string ScoreEntry = "Content/score.gpif";

    private readonly TempFolder temp = new("tidy");

    public void Dispose() => temp.Dispose();

    private Score Open(string name, byte[] bytes)
    {
        string path = Path.Combine(temp.Path, name);
        File.WriteAllBytes(path, bytes);
        return ScoreReader.LoadFile(path);
    }

    [Theory]
    [InlineData("\n        Brad Delson | Guitar\n", "Brad Delson | Guitar", "Song - Brad Delson _ Guitar.txt")]
    [InlineData("Lead\t\r\nGuitar", "Lead Guitar", "Song - Lead Guitar.txt")]
    [InlineData("Lead  Guitar", "Lead  Guitar", "Song - Lead  Guitar.txt")]
    public void ATrackName_LosesItsLineBreaks_AndKeepsItsSpaces(string written, string expected, string offered)
    {
        var score = TestSongs.FromBarFrets(3);
        score.Tracks[0].Name = written;

        var read = Open("names.gp", GuitarProWriter.ToBytes(score));

        Assert.Equal(expected, read.Tracks[0].Name);
        Assert.Equal(offered, EditorTextTab.SuggestedName("Song", read.Tracks[0]));
    }

    [Fact]
    public void MusicXml_BarNumberingRulesOfBars_DoNotStay()
    {
        const string note = "<note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><type>whole</type></note>";
        const string attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>";
        byte[] file = Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            "<part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list><part id=\"P1\">" +
            "<measure number=\"0\" implicit=\"yes\"><print><measure-numbering>system</measure-numbering></print>" + attributes +
            "<note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note></measure>" +
            $"<measure number=\"1\">{note}</measure></part></score-partwise>");

        var read = Open("numbers.musicxml", file);

        var rules = read.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).Select(bar => bar.BarNumberDisplay);
        Assert.All(rules, rule => Assert.Null(rule));
    }

    /// <summary>A Guitar Pro file with a chord box whose three lowest listed strings are held by one finger at fret 3.</summary>
    private static byte[] WithBarre(string finger)
    {
        var score = TestSongs.FromBarFrets(3);
        var chord = new Chord { Name = "G", FirstFret = 1 };
        foreach (int fret in new[] { 3, 3, 3, -1, -1, -1 })
        {
            chord.Strings.Add(fret);
        }

        chord.BarreFrets.Add(3);
        var staff = score.Tracks[0].Staves[0];
        staff.AddChord("box", chord);
        staff.Bars[0].Voices[0].Beats[0].ChordId = "box";
        return WithFinger(GuitarProWriter.ToBytes(score), finger);
    }

    private static byte[] WithFinger(byte[] file, string finger)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            string text;
            using (var reader = new StreamReader(zip.GetEntry(ScoreEntry)!.Open()))
            {
                text = reader.ReadToEnd();
            }

            Assert.Contains("finger=\"Index\"", text, StringComparison.Ordinal);
            zip.GetEntry(ScoreEntry)!.Delete();
            using var writer = new StreamWriter(zip.CreateEntry(ScoreEntry).Open());
            writer.Write(text.Replace("finger=\"Index\"", $"finger=\"{finger}\"", StringComparison.Ordinal));
        }

        return stream.ToArray();
    }

    private static int? BarreOf(Score score) => ChordBox.Of(score.Tracks[0].Staves[0].Chords!.Values().Single())!.Barre;

    [Theory]
    [InlineData("Ring")]
    [InlineData("Index")]
    public void ABarre_IsReadAndStaysAfterASave(string finger)
    {
        var read = Open("barre.gp", WithBarre(finger));

        Assert.Equal(3, BarreOf(read));
        Assert.Equal(3, BarreOf(Open("saved.gp", GuitarProWriter.ToBytes(read))));
    }

    [Fact]
    public void ASongTextThatIsRefused_IsOurProblem_NotTheFiles()
    {
        // A piano track has no strings, so the library refuses a fret on it.
        const string refused = "\\instrument piano . 3.6 |";
        Func<string, Score>[] readers = [MidiImporter.ReadSongText, TextTabReader.ReadSongText];

        foreach (var read in readers)
        {
            var error = Assert.Throws<InvalidOperationException>(() => read(refused));
            bool isLogged = false;
            string sentence = ReadFailures.DescribeAndLog(error, "song.mid", "song.mid", (_, _) =>
            {
                isLogged = true;
                return "log.txt";
            });

            Assert.True(isLogged);
            Assert.Contains("unexpected problem", sentence, StringComparison.Ordinal);
        }
    }
}
