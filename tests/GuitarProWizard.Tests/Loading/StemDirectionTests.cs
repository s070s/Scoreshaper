using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using AlphaTab.Model;
using AlphaTab.Rendering.Utils;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A stem direction that no person chose is taken off while a song is opened.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class StemDirectionTests
{
    private const string ScoreEntry = "Content/score.gpif";
    private const string GuitarPart = "<score-part id=\"P1\"><part-name>Guitar</part-name></score-part>";
    private const string DrumPart = "<score-part id=\"P1\"><part-name>Kit</part-name><score-instrument id=\"I1\"><instrument-name>Kit</instrument-name></score-instrument>" +
        "<midi-instrument id=\"I1\"><midi-channel>10</midi-channel><midi-program>1</midi-program></midi-instrument></score-part>";

    private static byte[] LowNotesWithStemsUp(string part)
    {
        const string note = "<note><pitch><step>E</step><octave>3</octave></pitch><duration>1</duration><type>quarter</type><stem>up</stem></note>";
        const string attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>";
        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            $"<part-list>{part}</part-list><part id=\"P1\"><measure number=\"1\">{attributes}{note}{note}{note}{note}</measure></part></score-partwise>");
    }

    private static List<BeamDirection?> Stems(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => beat.PreferredBeamDirection)];

    /// <summary>A Guitar Pro file with the first two stems set, that keeps the form of a person's choice for the first <paramref name="chosen"/> of them only.</summary>
    private static byte[] GuitarProSong(int chosen)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 5.6 7.6 8.6 |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        beats[0].PreferredBeamDirection = BeamDirection.Down;
        beats[1].PreferredBeamDirection = BeamDirection.Up;

        using var stream = new MemoryStream();
        stream.Write(TestSongs.ToGuitarProBytes(score));
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry(ScoreEntry)!;
            XDocument document;
            using (var content = entry.Open())
            {
                document = XDocument.Load(content);
            }

            entry.Delete();
            document.Descendants("UserTransposedPitchStemOrientation").Skip(chosen).Remove();
            using var written = zip.CreateEntry(ScoreEntry).Open();
            document.Save(written);
        }

        return stream.ToArray();
    }

    [Fact]
    public void AMusicXmlSongsStems_AreNotKeptAsAChoice()
    {
        var score = ScoreReader.Load(LowNotesWithStemsUp(GuitarPart));

        Assert.All(Stems(score), stem => Assert.Null(stem));
    }

    [Fact]
    public void AMusicXmlDrumPart_KeepsItsStems()
    {
        var score = ScoreReader.Load(LowNotesWithStemsUp(DrumPart));

        Assert.True(score.Tracks[0].IsPercussion);
        Assert.All(Stems(score), stem => Assert.Equal(BeamDirection.Up, stem));
    }

    [Fact]
    public void AStemSetInAMusicXmlSong_IsStillThereAfterASave()
    {
        var score = ScoreReader.Load(LowNotesWithStemsUp(GuitarPart));
        var first = new SelectedItem(new BeatPosition(0, 0, 0, 0, 0), null);
        Assert.True(new Stage3MarkCommand([first], StemTool.Stem, "up").Apply(score).Success);

        var reopened = TestSongs.RoundTrip(score);

        Assert.Equal([BeamDirection.Up, null, null, null], Stems(reopened));
    }

    [Fact]
    public void AGuitarProFileWithTheAutomaticFormOnly_HasNoStemDirections()
    {
        var score = ScoreReader.Load(GuitarProSong(chosen: 0));

        Assert.All(Stems(score), stem => Assert.Null(stem));
    }

    [Fact]
    public void AGuitarProFile_KeepsTheStemThatAPersonChose()
    {
        var score = ScoreReader.Load(GuitarProSong(chosen: 1));

        Assert.Equal([BeamDirection.Down, null, null, null], Stems(score));
    }

    [Fact]
    public void AGuitarProFiveFile_KeepsASetStem()
    {
        var beat = new TestBeat { SecondFlags = 8, Notes = [new TestNote(1, 3)] };

        var score = ScoreReader.Load(new OldSongBuilder { Version = 510 }.Build([[beat]]));

        Assert.Equal(BeamDirection.Up, Stems(score)[0]);
    }
}
