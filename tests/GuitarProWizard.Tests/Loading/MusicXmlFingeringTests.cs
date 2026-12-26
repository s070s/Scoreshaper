using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Finger numbers of MusicXML parts: 1 is the index finger on every sound but a piano or an organ, where it is the thumb.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlFingeringTests
{
    private const string Attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";

    private static string Note(string technical, string chord = "") =>
        $"<note>{chord}<pitch><step>C</step><octave>5</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type>" +
        $"<notations><technical>{technical}</technical></notations></note>";

    private static string Fingers(params string[] fingers) => string.Concat(fingers.Select(finger => Note($"<fingering>{finger}</fingering>")));

    /// <summary>A part of one bar with the sound of a MusicXML program number (1 to 128).</summary>
    private static Score Opened(int program, string notes) =>
        ScoreReader.Load(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            "<part-list><score-part id=\"P1\"><part-name>Lead</part-name><score-instrument id=\"I1\"><instrument-name>I1</instrument-name></score-instrument>" +
            $"<midi-instrument id=\"I1\"><midi-channel>1</midi-channel><midi-program>{program}</midi-program></midi-instrument></score-part></part-list>" +
            $"<part id=\"P1\"><measure number=\"1\">{Attributes}{notes}</measure></part></score-partwise>"));

    private static string LeftHand(Score score) => string.Join(" ", ScoreFacts.AllNotes(score).Select(note => note.LeftHandFinger.ToString()));

    [Theory]
    // A nylon guitar and a violin without strings; then the thumb, and a fifth finger, which such a sound does not have.
    [InlineData(25, "1 2 3 4", "IndexFinger MiddleFinger AnnularFinger LittleFinger")]
    [InlineData(41, "1 2 3 4", "IndexFinger MiddleFinger AnnularFinger LittleFinger")]
    [InlineData(25, "t 1 2 5", "Thumb IndexFinger MiddleFinger Unknown")]
    public void AFingerOfAGuitarOrViolinPart_IsTheOneThatIsWritten_AlsoAfterASave(int program, string written, string fingers)
    {
        var score = Opened(program, Fingers(written.Split(' ')));

        Assert.Equal(fingers, LeftHand(score));
        Assert.Equal(fingers, LeftHand(ScoreReader.Load(GuitarProWriter.ToBytes(score))));
    }

    [Fact]
    public void APianoPart_KeepsItsFingersFromTheThumb()
    {
        var score = Opened(1, Fingers("1", "2", "4", "5"));

        Assert.Equal("Thumb IndexFinger AnnularFinger LittleFinger", LeftHand(score));
    }

    [Fact]
    public void TheNotesOfAChord_GetTheirOwnFingers()
    {
        string chord = Note("<fingering>1</fingering>") + string.Concat("2 3 4".Split(' ').Select(finger => Note($"<fingering>{finger}</fingering>", "<chord/>")));

        var score = Opened(25, chord);

        Assert.Equal("IndexFinger MiddleFinger AnnularFinger LittleFinger", LeftHand(score));
    }

    [Fact]
    public void TheLettersOfTheRightHand_Stay()
    {
        var score = Opened(25, string.Concat("p i m a".Split(' ').Select(letter => Note($"<pluck>{letter}</pluck>"))));

        Assert.Equal("Thumb IndexFinger MiddleFinger AnnularFinger", string.Join(" ", ScoreFacts.AllNotes(score).Select(note => note.RightHandFinger.ToString())));
    }

    [Fact]
    public void AGuitarProFile_KeepsItsFingers()
    {
        var song = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 r r r |");
        ScoreFacts.AllNotes(song).First().LeftHandFinger = AlphaTab.Model.Fingers.Thumb;

        var score = ScoreReader.Load(GuitarProWriter.ToBytes(song));

        Assert.Equal("Thumb", LeftHand(score));
    }
}
