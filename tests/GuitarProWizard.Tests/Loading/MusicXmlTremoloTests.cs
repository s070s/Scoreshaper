using System.Globalization;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A tremolo between two notes of a MusicXML song is written out as short notes in turn.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlTremoloTests
{
    private const string Half = "<time-modification><actual-notes>2</actual-notes><normal-notes>1</normal-notes></time-modification>";

    private static string Note(string step, int duration, string type, string notations = "", string extra = "", string before = "", int voice = 1, int staff = 1) =>
        string.Create(CultureInfo.InvariantCulture,
            $"<note>{before}<pitch><step>{step}</step><octave>4</octave></pitch><duration>{duration}</duration><voice>{voice}</voice><type>{type}</type>")
        + string.Create(CultureInfo.InvariantCulture, $"{extra}<staff>{staff}</staff><notations>{notations}</notations></note>");

    private static string Tremolo(string type, int strokes) =>
        string.Create(CultureInfo.InvariantCulture, $"<ornaments><tremolo type=\"{type}\">{strokes}</tremolo></ornaments>");

    private static string Rest(int duration, int voice = 1) =>
        string.Create(CultureInfo.InvariantCulture, $"<note><rest/><duration>{duration}</duration><voice>{voice}</voice></note>");

    private static byte[] Song(int divisions, string music, int beats = 4, int staves = 1) => Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">"
        + "<part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list><part id=\"P1\"><measure number=\"1\">"
        + string.Create(CultureInfo.InvariantCulture,
            $"<attributes><divisions>{divisions}</divisions><time><beats>{beats}</beats><beat-type>4</beat-type></time><staves>{staves}</staves></attributes>")
        + $"{music}</measure></part></score-partwise>");

    private static List<Beat> Struck(Score score, int staff = 0, int voice = 0) =>
        score.Tracks[0].Staves[staff].Bars[0].Voices[voice].Beats.Where(beat => beat.Notes.Count > 0).ToList();

    private static List<string> Turns(IEnumerable<Beat> beats) =>
        beats.Select(beat => string.Join("+", beat.Notes.Select(note => (int)note.RealValue).Order())).ToList();

    private static List<string> InTurn(string first, string second, int count) =>
        Enumerable.Range(0, count).Select(turn => turn % 2 == 0 ? first : second).ToList();

    private static string Pair(int duration, string type, int strokes, string dot = "") =>
        Note("C", duration, type, Tremolo("start", strokes), dot + Half) + Note("E", duration, type, Tremolo("stop", strokes), dot + Half);

    [Fact]
    public void TwoHalfNotesWithThreeStrokes_GiveSixteenThirtySecondsInTurn_AlsoAfterASave()
    {
        byte[] song = Song(1, Pair(1, "half", 3) + Rest(2));

        var score = ScoreReader.Load(song);

        var saved = TestSongs.RoundTrip(score);
        foreach (var opened in new[] { score, saved, TestSongs.RoundTrip(saved) })
        {
            var beats = Struck(opened);
            Assert.Equal(InTurn("60", "64", 16), Turns(beats));
            Assert.All(beats, beat => Assert.Equal(Duration.ThirtySecond, beat.Duration));
            Assert.All(beats, beat => Assert.False(beat.HasTuplet));
            Assert.All(beats, beat => Assert.Null(beat.TremoloPicking));
            Assert.Empty(BarRules.FindLengthProblems(opened));
        }

        var warnings = new List<string>();
        SongProcessor.ReadScore(song, warnings, out _, warnsOfNoteRange: false);
        Assert.Contains("1 tremolo between two notes was written out as short notes.", warnings);
    }

    [Fact]
    public void TwoChords_GoInTurn()
    {
        string first = Note("C", 1, "half", Tremolo("start", 2), Half) + Note("G", 1, "half", "", Half, "<chord/>");
        string second = Note("E", 1, "half", Tremolo("stop", 2), Half) + Note("B", 1, "half", "", Half, "<chord/>");

        var score = ScoreReader.Load(Song(1, first + second + Rest(2)));

        Assert.Equal(InTurn("60+67", "64+71", 8), Turns(Struck(score)));
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void TwoDottedHalvesInThreeFour_FillTheBar()
    {
        var score = ScoreReader.Load(Song(2, Pair(3, "half", 3, "<dot/>"), beats: 3));

        Assert.Equal(InTurn("60", "64", 24), Turns(Struck(score)));
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void APairInATriplet_KeepsTheTriplet()
    {
        const string inTriplet = "<time-modification><actual-notes>6</actual-notes><normal-notes>2</normal-notes></time-modification>";
        const string triplet = "<time-modification><actual-notes>3</actual-notes><normal-notes>2</normal-notes></time-modification>";
        string music = Note("C", 1, "quarter", Tremolo("start", 2), inTriplet) + Note("E", 1, "quarter", Tremolo("stop", 2), inTriplet)
            + Note("G", 1, "eighth", "", triplet) + Rest(9);

        var score = ScoreReader.Load(Song(3, music));

        var beats = Struck(score);
        Assert.Equal([.. InTurn("60", "64", 4), "67"], Turns(beats));
        Assert.Equal([Duration.Sixteenth, Duration.Sixteenth, Duration.Sixteenth, Duration.Sixteenth, Duration.Eighth], beats.Select(beat => beat.Duration));
        Assert.All(beats, beat => Assert.Equal(3, beat.TupletNumerator));
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void ATieIntoThePairAndOneBehindIt_GoToTheFirstAndTheLastShortNote()
    {
        const string start = "<tie type=\"start\"/>";
        const string stop = "<tie type=\"stop\"/>";
        string music = Note("C", 2, "quarter", "<tied type=\"start\"/>", "", "").Replace("<voice>", start + "<voice>", StringComparison.Ordinal)
            + Note("C", 2, "half", "<tied type=\"stop\"/>" + Tremolo("start", 2), Half).Replace("<voice>", stop + "<voice>", StringComparison.Ordinal)
            + Note("E", 2, "half", "<tied type=\"start\"/>" + Tremolo("stop", 2), Half).Replace("<voice>", start + "<voice>", StringComparison.Ordinal)
            + Note("E", 2, "quarter", "<tied type=\"stop\"/>").Replace("<voice>", stop + "<voice>", StringComparison.Ordinal);

        var score = ScoreReader.Load(Song(2, music));

        var beats = Struck(score);
        Assert.Equal(10, beats.Count);
        Assert.Equal(
            [false, true, false, false, false, false, false, false, false, true],
            beats.Select(beat => beat.Notes[0].IsTieDestination));
    }

    [Fact]
    public void APairInTheSecondVoice_AndOnTheSecondStaff()
    {
        string upper = Note("G", 4, "whole", voice: 1) + "<backup><duration>4</duration></backup>";
        string second = Note("C", 1, "half", Tremolo("start", 1), Half, voice: 2) + Note("E", 1, "half", Tremolo("stop", 1), Half, voice: 2) + Rest(2, voice: 2);
        string left = "<backup><duration>4</duration></backup>"
            + Note("D", 1, "half", Tremolo("start", 1), Half, voice: 5, staff: 2) + Note("F", 1, "half", Tremolo("stop", 1), Half, voice: 5, staff: 2) + Rest(2, voice: 5)
                .Replace("</note>", "<staff>2</staff></note>", StringComparison.Ordinal);

        var score = ScoreReader.Load(Song(1, upper + second + left, staves: 2));

        Assert.Equal(InTurn("60", "64", 4), Turns(Struck(score, voice: 1)));
        Assert.Equal(InTurn("62", "65", 4), Turns(Struck(score, staff: 1)));
    }

    [Fact]
    public void ATremoloOnOneNote_AndAPairThatCannotBeCutEvenly_StayAsTheyAre()
    {
        var single = ScoreReader.Load(Song(1, Note("C", 4, "whole", Tremolo("single", 3))));
        var uneven = ScoreReader.Load(Song(3, Pair(1, "quarter", 3) + Rest(10)));

        Assert.NotNull(Assert.Single(Struck(single)).TremoloPicking);
        Assert.Equal(2, Struck(uneven).Count);
    }

    [Fact]
    public void TheMarksOfTheFirstNote_StayOnTheFirstShortNote()
    {
        string first = Note("C", 1, "half", "<articulations><accent/></articulations>" + Tremolo("start", 1), Half);
        string second = Note("E", 1, "half", Tremolo("stop", 1), Half);

        var score = ScoreReader.Load(Song(1, first + second + Rest(2)));

        Assert.Equal(
            [AccentuationType.Normal, AccentuationType.None, AccentuationType.None, AccentuationType.None],
            Struck(score).Select(beat => beat.Notes[0].Accentuated));
    }
}
