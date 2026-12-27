using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using static GuitarProWizard.Tests.Editing.NoteCommandTests;

namespace GuitarProWizard.Tests.Editing;

/// <summary>A beam mark does not go along when a note is cut or made longer (R17-W03-001).</summary>
[Collection(AlphaTabCollection.Name)]
public class BeamAfterLengthTests
{
    private const BeatBeamingMode Plain = BeatBeamingMode.Auto;
    private const BeatBeamingMode Break = BeatBeamingMode.ForceSplitToNext;
    private const BeatBeamingMode Join = BeatBeamingMode.ForceMergeWithNext;

    private const string Eighths = ":8 1.6 2.6 3.6 4.6 5.6 6.6 7.6 8.6 | r.1 |";

    private static List<Beat> BeatsOf(Score score) => [.. score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats];

    private static List<BeatBeamingMode> Marks(Score score, int count) => [.. BeatsOf(score).Take(count).Select(beat => beat.BeamingMode)];

    private static Score Marked(string bars, params BeatBeamingMode[] marks)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . " + bars);
        for (int beat = 0; beat < marks.Length; beat++)
        {
            BeatsOf(score)[beat].BeamingMode = marks[beat];
        }

        return score;
    }

    /// <summary>Applies the command, and proves that its undo brings every mark back.</summary>
    private static Score Applied(string bars, BeatBeamingMode[] marks, IEditCommand command)
    {
        var score = Marked(bars, marks);
        var before = EditTestHelper.SavedContent(score);
        var marksBefore = Marks(score, BeatsOf(score).Count);

        var result = command.Apply(score);
        Assert.True(result.Success, result.Message);
        command.Undo(score);
        Assert.Equal(before, EditTestHelper.SavedContent(score));
        Assert.Equal(marksBefore, Marks(score, BeatsOf(score).Count));

        var again = Marked(bars, marks);
        Assert.True(command.Apply(again).Success);
        return again;
    }

    [Fact]
    public void ASplitQuarterWithABreak_HasTheBreakOnItsSecondPieceOnly()
    {
        var score = Applied(":4 1.6 2.6 3.6 4.6 |", [Break], new SplitCommand([Beat(0, 0)]));

        Assert.Equal([Plain, Break], Marks(score, 2));
    }

    [Fact]
    public void AnArpeggioOverAChordWithABreak_HasTheBreakOnItsLastNoteOnly()
    {
        var command = new ArpeggioCommand([new SelectedItem(Beat(0, 0), null)], ArpeggioPattern.Up, ArpeggioSubdivision.Eighth, [], 1);

        var score = Applied("(1.6 2.5).2 3.6.2 |", [Break], command);

        Assert.Equal([Plain, Plain, Plain, Break], Marks(score, 4));
    }

    [Fact]
    public void AnEighthMadeAQuarter_LosesTheJoinOfTheEighthBeforeIt()
    {
        var score = Applied(":8 1.6 2.6 r.4 r.2 |", [Join, Break], new SetLengthCommand([Beat(0, 1)], Duration.Quarter));

        Assert.Equal([Plain, Plain], Marks(score, 2));
    }

    [Fact]
    public void AQuarterThatPushesTheMusic_LosesTheJoinOfTheEighthBeforeIt()
    {
        var score = Applied(Eighths, [Join], new SetLengthCommand([Beat(0, 1)], Duration.Quarter));

        Assert.Equal([Plain, Plain], Marks(score, 2));
    }

    [Fact]
    public void JoinedNotes_TakeTheBreakOfTheLastOne()
    {
        var score = Applied(":8 1.6 1.6 3.6 4.6 r.2 |", [Join, Break], new JoinCommand([Beat(0, 0), Beat(0, 1)]));

        Assert.Equal(Plain, BeatsOf(score)[0].BeamingMode);
    }

    [Fact]
    public void JoinedShortNotes_KeepTheBreakOfTheLastOne()
    {
        var score = Applied(":16 1.6 1.6 3.6 4.6 r.4 r.2 |", [Join, Break], new JoinCommand([Beat(0, 0), Beat(0, 1)]));

        Assert.Equal(Break, BeatsOf(score)[0].BeamingMode);
    }

    [Fact]
    public void BeamsSetByHandOnATriplet_Stay_WhenAnotherNoteGetsALength()
    {
        var score = Applied(":8 1.6{tu 3} 2.6{tu 3} 3.6{tu 3} 4.6 5.6 r.4 r.4 |", [Join, Break], new SetLengthCommand([Beat(0, 4)], Duration.Quarter));

        Assert.Equal([Join, Break], Marks(score, 2));
    }

    /// <summary>Two eighths, a quarter, a quarter rest and a quarter, opened from MusicXML.</summary>
    private static Score OpenedMusicXml(string firstBeam, string secondBeam)
    {
        const string eighth = "<note><pitch><step>D</step><octave>4</octave></pitch><duration>1</duration><voice>1</voice><type>eighth</type>";
        const string quarter = "<note><pitch><step>D</step><octave>4</octave></pitch><duration>2</duration><voice>1</voice><type>quarter</type></note>";
        const string rest = "<note><rest/><duration>2</duration><voice>1</voice><type>quarter</type></note>";
        string measure = $"{eighth}{firstBeam}</note>{eighth}{secondBeam}</note>{quarter}{rest}{quarter}";
        var bytes = System.Text.Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            "<part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list><part id=\"P1\">" +
            "<measure number=\"1\"><attributes><divisions>2</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>" +
            $"{measure}</measure></part></score-partwise>");

        return ScoreReader.Load(bytes);
    }

    [Fact]
    public void AnOpenedMusicXmlSong_HasNoMarkOnQuartersAndRests_AndKeepsTheBeamsOfItsEighths()
    {
        var score = OpenedMusicXml("<beam number=\"1\">begin</beam>", "<beam number=\"1\">end</beam>");

        Assert.Equal([Join, Break, Plain, Plain, Plain], Marks(score, 5));
    }

    [Fact]
    public void AnOpenedMusicXmlSongWithoutBeams_HasNoMarksAtAll()
    {
        var score = OpenedMusicXml("", "");

        Assert.Equal([Plain, Plain, Plain, Plain, Plain], Marks(score, 5));
    }
}
