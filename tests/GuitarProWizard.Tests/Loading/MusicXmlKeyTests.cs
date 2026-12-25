using System.Text;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>
/// A MusicXML part of a clarinet, saxophone or trumpet carries its own written key; the song keeps the concert key and the staff only shows it moved. Files of ScoreShaper up
/// to 2.10 hold the concert key in every part and name the program without a version.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlKeyTests
{
    private const int BFlat = -2;
    private const int AltoSax = -9;
    private const int ClarinetInA = -3;
    private const int OctaveDown = -12;

    private static string Note(string step, int octave, int alter = 0) =>
        $"<note><pitch><step>{step}</step>{(alter == 0 ? "" : $"<alter>{alter}</alter>")}<octave>{octave}</octave></pitch><duration>4</duration><voice>1</voice><type>whole</type></note>";

    private static string Transpose(int semitones) =>
        semitones == 0 ? "" : $"<transpose><chromatic>{semitones % 12}</chromatic><octave-change>{semitones / 12}</octave-change></transpose>";

    private static string First(int fifths, int semitones, string note) =>
        $"<measure number=\"1\"><attributes><divisions>1</divisions><key><fifths>{fifths}</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time>" +
        $"<clef><sign>G</sign><line>2</line></clef>{Transpose(semitones)}</attributes>{note}</measure>";

    private static string Later(int fifths, int semitones, string note) =>
        $"<measure number=\"2\"><attributes><key><fifths>{fifths}</fifths></key>{Transpose(semitones)}</attributes>{note}</measure>";

    private static byte[] Song(string? software, params string[] parts)
    {
        string list = string.Concat(parts.Select((_, index) => $"<score-part id=\"P{index + 1}\"><part-name>Part {index + 1}</part-name></score-part>"));
        string bodies = string.Concat(parts.Select((measures, index) => $"<part id=\"P{index + 1}\">{measures}</part>"));
        string identification = software is null ? "" : $"<identification><encoding><software>{software}</software></encoding></identification>";
        return Encoding.UTF8.GetBytes($"<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">{identification}<part-list>{list}</part-list>{bodies}</score-partwise>");
    }

    private static List<int> Keys(Score score, int track) => score.Tracks[track].Staves[0].Bars.Select(bar => (int)bar.KeySignature).ToList();

    private static List<int> ShownKeys(Score score, int track) => score.Tracks[track].Staves[0].Bars.Select(bar => (int)WrittenKeySignature.Shown(bar)).ToList();

    private static List<int> Pitches(Score score, int track) => TrackSongs.Notes(score.Tracks[track]).Select(note => (int)note.RealValue).ToList();

    [Fact]
    public void ClarinetFirst_TheSongIsInTheConcertKey_AndTheStaffShowsTheWrittenOne()
    {
        var score = ScoreReader.Load(Song("MuseScore 4", First(2, BFlat, Note("F", 4, alter: 1))));

        Assert.Equal([0], Keys(score, 0));
        Assert.Equal([2], ShownKeys(score, 0));
        Assert.Equal([64], Pitches(score, 0));
    }

    [Fact]
    public void ClarinetFirst_ThenAltoSax_BothShowTheirWrittenKeys()
    {
        var score = ScoreReader.Load(Song("MuseScore 4", First(2, BFlat, Note("D", 4)), First(3, AltoSax, Note("A", 4))));

        Assert.Equal([0], Keys(score, 0));
        Assert.Equal([0], Keys(score, 1));
        Assert.Equal([2], ShownKeys(score, 0));
        Assert.Equal([3], ShownKeys(score, 1));
    }

    [Fact]
    public void ClarinetAfterAPiano_ShowsItsWrittenKey()
    {
        var score = ScoreReader.Load(Song("MuseScore 4", First(-1, 0, Note("F", 4)), First(1, BFlat, Note("G", 4))));

        Assert.Equal([-1], Keys(score, 1));
        Assert.Equal([1], ShownKeys(score, 1));
    }

    [Fact]
    public void AnOtherInstrumentInALaterBar_TheKeyOfEachBarIsMovedByItsOwnTransposition()
    {
        var score = ScoreReader.Load(Song("MuseScore 4", First(2, BFlat, Note("D", 4)) + Later(-3, ClarinetInA, Note("E", 4))));

        Assert.Equal([0, 0], Keys(score, 0));
    }

    [Fact]
    public void SixSharps_AreSpelledAsThePartThatSoundsAsWritten()
    {
        // F sharp major: the clarinet writes A flat major, which alone would be read back as G flat.
        var score = ScoreReader.Load(Song("MuseScore 4", First(-4, BFlat, Note("A", 4, alter: -1)), First(6, 0, Note("F", 4, alter: 1))));

        Assert.Equal([6], Keys(score, 0));
    }

    [Fact]
    public void AGuitarWrittenAnOctaveHigher_KeepsTheKeyOfTheSong()
    {
        var score = ScoreReader.Load(Song("MuseScore 4", First(2, OctaveDown, Note("D", 4))));

        Assert.Equal([2], Keys(score, 0));
    }

    [Theory]
    [InlineData("ScoreShaper", 0)]
    [InlineData("ScoreShaper 2.11.0", -2)]
    public void AFileOfTheApp_HoldsWrittenKeys_OnlyWhenItNamesAVersion(string software, int concertKey)
    {
        var score = ScoreReader.Load(Song(software, First(0, BFlat, Note("C", 4)), First(concertKey, 0, Note("C", 4))));

        Assert.Equal([concertKey], Keys(score, 0));
        Assert.Equal([concertKey], Keys(score, 1));
    }

    private static Score Written(string alphaTex, int writtenAbove, int track = 0)
    {
        var score = TestSongs.FromAlphaTex("\\title \"K\" . " + alphaTex);
        score.Tracks[track].Staves[0].DisplayTranspositionPitch = -writtenAbove;
        return score;
    }

    private static XDocument Xml(Score score) => XDocument.Load(new MemoryStream(MusicXmlWriter.Write(score).Bytes));

    private static string Fifths(Score score) => Xml(score).Descendants("fifths").First().Value;

    [Fact]
    public void Writer_ABFlatClarinetInC_HasTwoSharps_AndTheProgramLineNamesTheVersion()
    {
        var score = Written("\\tuning piano :4 c4 d4 e4 f4 |", writtenAbove: 2);

        Assert.Equal("2", Fifths(score));
        Assert.Matches(@"^ScoreShaper \d+\.\d+\.\d+$", Xml(score).Descendants("software").Single().Value);
    }

    [Fact]
    public void Writer_ABFlatClarinetInF_HasOneSharp_AndSpellsFSharpAsFSharp()
    {
        var score = Written("\\tuning piano \\ks F :4 e4 e4 e4 e4 |", writtenAbove: 2);

        var pitch = Xml(score).Descendants("pitch").First();

        Assert.Equal("1", Fifths(score));
        Assert.Equal(("F", "1"), (pitch.Element("step")!.Value, pitch.Element("alter")!.Value));
    }

    [Fact]
    public void TheAppsOwnFile_ReadsBackWithTheSameKeysAndPitches()
    {
        var score = Written(
            "\\track \"Clarinet\" \\tuning piano \\ks F :4 c4 d4 e4 f4 | \\ks G c4 d4 e4 f4 | c4 d4 e4 f4 |" +
            " \\track \"Piano\" \\staff{score} \\tuning piano \\ks F :4 c4 d4 e4 f4 | \\ks G c4 d4 e4 f4 | c4 d4 e4 f4 |" +
            " \\staff{score} \\tuning piano \\ks F :4 c3 d3 e3 f3 | \\ks G c3 d3 e3 f3 | c3 d3 e3 f3 |",
            writtenAbove: 2);

        var read = ScoreReader.Load(MusicXmlWriter.Write(score).Bytes);

        foreach (var (staff, readStaff) in score.Tracks.SelectMany(track => track.Staves).Zip(read.Tracks.SelectMany(track => track.Staves)))
        {
            Assert.Equal(staff.Bars.Select(bar => bar.KeySignature), readStaff.Bars.Select(bar => bar.KeySignature));
            Assert.Equal(staff.DisplayTranspositionPitch, readStaff.DisplayTranspositionPitch);
        }

        Assert.Equal(Pitches(score, 0), Pitches(read, 0));
        Assert.Equal(Pitches(score, 1), Pitches(read, 1));
    }
}
