using System.Globalization;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A row of percent signs of a MusicXML song gives every bar of it its sign.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlRepeatSignTests
{
    private const string Rest = "<note><rest measure=\"yes\"/><duration>4</duration><voice>1</voice></note>";

    private static string Notes(string steps, int staff = 1) => string.Concat(steps.Select(step =>
        $"<note><pitch><step>{step}</step><octave>4</octave></pitch><duration>1</duration><voice>{staff}</voice><type>quarter</type><staff>{staff}</staff></note>"));

    private static string Sign(string type, int bars = 1, string extra = "") =>
        $"<attributes><measure-style{extra}><measure-repeat type=\"{type}\">{(type == "start" ? bars.ToString(CultureInfo.InvariantCulture) : "")}</measure-repeat></measure-style></attributes>";

    private static byte[] Song(int staves, params string[] bars)
    {
        var measures = new StringBuilder();
        for (int index = 0; index < bars.Length; index++)
        {
            string head = index == 0
                ? "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time>" + (staves == 2 ? "<staves>2</staves>" : "") + "</attributes>"
                : "";
            measures.Append(CultureInfo.InvariantCulture, $"<measure number=\"{index + 1}\">{head}{bars[index]}</measure>");
        }

        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">"
            + "<part-list><score-part id=\"P1\"><part-name>Guitar</part-name></score-part></part-list>"
            + $"<part id=\"P1\">{measures}</part></score-partwise>");
    }

    private static List<SimileMark> Marks(Score score, int staff = 0) => score.Tracks[0].Staves[staff].Bars.Select(bar => bar.SimileMark).ToList();

    private static List<int> HeardPitches(Score score)
    {
        using var stream = new MemoryStream(MidiWriter.ToBytes(score));
        var file = MidiFile.Read(stream);
        return file.GetTrackChunks().SelectMany(chunk => chunk.GetNotes())
            .OrderBy(note => note.Time).ThenBy(note => (int)note.NoteNumber).Select(note => (int)note.NoteNumber).ToList();
    }

    private static List<int> Pitches(string steps) => steps.Select(step => step switch { 'C' => 60, 'D' => 62, 'E' => 64, 'F' => 65, 'G' => 67, 'A' => 69, _ => 71 }).ToList();

    private static void AssertPlays(Score score, string steps)
    {
        Assert.Equal(Pitches(steps), HeardPitches(score));
        Assert.Empty(BarRules.FindLengthProblems(score));
        var saved = TestSongs.RoundTrip(score);
        Assert.Equal(Marks(score), Marks(saved));
        Assert.Equal(Pitches(steps), HeardPitches(saved));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OneBarSign_MarksEveryBarUpToTheStop_WithRestsOrNotesInTheFile(bool holdsNotes)
    {
        string held = holdsNotes ? Notes("CDEF") : Rest;

        var score = ScoreReader.Load(Song(1, Notes("CDEF"), Sign("start") + held, held, held, Sign("stop") + Notes("GGGG")));

        Assert.Equal([SimileMark.None, SimileMark.Simple, SimileMark.Simple, SimileMark.Simple, SimileMark.None], Marks(score));
        AssertPlays(score, "CDEFCDEFCDEFCDEFGGGG");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" slashes=\"2\"")]
    public void TwoBarSign_GoesOverFourBars(string slashes)
    {
        string start = Sign("start", 2).Replace("type=\"start\"", "type=\"start\"" + slashes, StringComparison.Ordinal);

        var score = ScoreReader.Load(Song(1, Notes("CDEF"), Notes("GABC"), start + Rest, Rest, Rest, Rest, Sign("stop") + Notes("EEEE")));

        Assert.Equal(
            [SimileMark.None, SimileMark.None, SimileMark.FirstOfDouble, SimileMark.SecondOfDouble, SimileMark.FirstOfDouble, SimileMark.SecondOfDouble, SimileMark.None],
            Marks(score));
        AssertPlays(score, "CDEFGABCCDEFGABCCDEFGABCEEEE");
    }

    [Fact]
    public void ASignWithoutAStop_GoesToTheLastBar_AndAHalfPairKeepsItsBar()
    {
        var score = ScoreReader.Load(Song(1, Notes("CDEF"), Notes("GABC"), Sign("start", 2) + Rest, Rest, Notes("EEEE")));

        Assert.Equal([SimileMark.None, SimileMark.None, SimileMark.FirstOfDouble, SimileMark.SecondOfDouble, SimileMark.None], Marks(score));
        AssertPlays(score, "CDEFGABCCDEFGABCEEEE");
    }

    [Fact]
    public void FourBarSign_IsWrittenOut()
    {
        var score = ScoreReader.Load(Song(1, Notes("CCCC"), Notes("DDDD"), Notes("EEEE"), Notes("FFFF"), Sign("start", 4) + Rest, Rest, Rest, Rest));

        Assert.All(Marks(score), mark => Assert.Equal(SimileMark.None, mark));
        AssertPlays(score, "CCCCDDDDEEEEFFFFCCCCDDDDEEEEFFFF");
    }

    [Fact]
    public void FourBarSign_OverOneBarSigns_WritesOutTheMusicTheyPlay()
    {
        var score = ScoreReader.Load(Song(1, Notes("CDEF"), Sign("start") + Rest, Rest, Rest, Sign("start", 4) + Rest, Rest, Rest, Rest));

        AssertPlays(score, string.Concat(Enumerable.Repeat("CDEF", 8)));
    }

    [Fact]
    public void FourBarSign_OverATwoBarPair_WritesOutTheMusicItPlays()
    {
        var score = ScoreReader.Load(Song(1, Notes("CDEF"), Notes("GABC"), Sign("start", 2) + Rest, Rest, Sign("start", 4) + Rest, Rest, Rest, Rest));

        AssertPlays(score, string.Concat(Enumerable.Repeat("CDEFGABC", 4)));
    }

    [Fact]
    public void ASignOnTheSecondStaff_LeavesTheFirstAlone()
    {
        const string back = "<backup><duration>4</duration></backup>";
        string marked = Sign("start", 1, " number=\"2\"") + Notes("CCCC") + back + Rest.Replace("<voice>1</voice>", "<voice>2</voice><staff>2</staff>", StringComparison.Ordinal);

        var score = ScoreReader.Load(Song(2, Notes("CCCC") + back + Notes("DDDD", 2), marked));

        Assert.Equal([SimileMark.None, SimileMark.None], Marks(score));
        Assert.Equal([SimileMark.None, SimileMark.Simple], Marks(score, staff: 1));
        Assert.Equal(16, HeardPitches(score).Count);
    }

    [Fact]
    public void AChangedTimeSignatureBetweenTwoSigns_KeepsBothRows()
    {
        const string threeFour = "<attributes><time><beats>3</beats><beat-type>4</beat-type></time></attributes>";
        const string rest = "<note><rest measure=\"yes\"/><duration>3</duration><voice>1</voice></note>";

        var score = ScoreReader.Load(Song(1, Notes("CDEF"), Sign("start") + Rest, Sign("stop") + threeFour + Notes("GAB"), Sign("start") + rest));

        Assert.Equal([SimileMark.None, SimileMark.Simple, SimileMark.None, SimileMark.Simple], Marks(score));
        AssertPlays(score, "CDEFCDEFGABGAB");
    }

    [Fact]
    public void ATieIntoAMarkedBar_GoesWithTheEmptiedNote()
    {
        const string start = "<note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><tie type=\"start\"/><voice>1</voice><type>whole</type>"
            + "<notations><tied type=\"start\"/></notations></note>";
        const string stop = "<note><pitch><step>C</step><octave>4</octave></pitch><duration>4</duration><tie type=\"stop\"/><voice>1</voice><type>whole</type>"
            + "<notations><tied type=\"stop\"/></notations></note>";

        var score = ScoreReader.Load(Song(1, start, Sign("start") + stop));

        Assert.Null(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].TieDestination);
        AssertPlays(score, "CC");
    }
}
