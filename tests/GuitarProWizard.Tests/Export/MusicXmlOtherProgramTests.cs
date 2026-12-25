using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Export;

/// <summary>What another score program needs of a MusicXML file: the order of the format, note heads, slide numbers, tempo places and endings.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlOtherProgramTests
{
    private const string Header = "\\title \"M\" . ";
    private const string Drums = "\\track \"Drums\" \\instrument percussion ";

    // About 15 of the 3840 ticks of a 4/4 bar: alphaTab rounds the lengths inside a group of seven or nine.
    private const double PlaceTolerance = 0.004;

    private static Score Song(string bars) => TestSongs.FromAlphaTex(Header + bars);

    private static XDocument Xml(Score score)
    {
        using var stream = new MemoryStream(MusicXmlWriter.Write(score).Bytes);
        return XDocument.Load(stream);
    }

    private static Score ThroughMusicXml(Score score) => ScoreReader.Load(MusicXmlWriter.Write(score).Bytes);

    private static List<Note> NotesOf(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes)];

    // ----- The part list -----

    [Fact]
    public void PartList_ADrumTrack_NamesAllInstrumentsBeforeTheFirstMidiSound()
    {
        var part = Xml(Song(Drums + ":8 36 38 42 46 49 36 38 42 |")).Root!.Element("part-list")!.Element("score-part")!;

        var names = part.Elements().Select(element => element.Name.LocalName).ToList();

        Assert.Equal(5, names.Count(name => name == "score-instrument"));
        Assert.True(names.LastIndexOf("score-instrument") < names.IndexOf("midi-instrument"));
    }

    // ----- Note heads of drums -----

    private static Score DrumGroove()
    {
        var score = Song(Drums + ":8 36 42 92 46 53 91 56 38 |");
        var drums = score.Tracks[0].PercussionArticulations;
        foreach (var note in NotesOf(score))
        {
            var drum = drums[(int)note.PercussionArticulation];
            if ((int)drum.OutputMidiNumber == 56)
            {
                KitMap.SetHead(drum, KitHead.Triangle);
            }
            else if ((int)drum.OutputMidiNumber == 46 && (int)drum.Id == 46)
            {
                KitMap.SetHead(drum, KitHead.CircledX);
            }
        }

        return score;
    }

    [Fact]
    public void Drums_HaveTheNoteHeadOfTheirDrum_AndTheHalfOpenHiHatIsCircled()
    {
        var notes = Xml(DrumGroove()).Descendants("note").ToList();

        var heads = notes.Select(note => note.Element("notehead")?.Value ?? "").ToList();

        Assert.Equal(["", "x", "circled", "circle-x", "diamond"], heads.Take(5));
        Assert.Equal("triangle", heads[6]);
        Assert.Equal("", heads[7]);
    }

    [Fact]
    public void Drums_TheNoticeNamesHalfOpenHitsAndRimShotsWithTheirCount()
    {
        var notice = Assert.Single(MusicXmlWriter.Write(DrumGroove()).Notices);

        Assert.Contains("half-open hi-hat (1)", notice);
        Assert.Contains("rim shot (1)", notice);
    }

    [Fact]
    public void Drums_OnTwoStaves_TheNoteHeadStandsBetweenTheTupletAndTheStaff()
    {
        var score = Song(Drums + "\\staff{score} :8 42 {tu 3} 42 {tu 3} 42 {tu 3} :4 42 42 42 | \\staff{score} :4 36 36 36 36 |");

        var withHead = Xml(score).Descendants("note").Where(note => note.Element("notehead") is not null).ToList();

        Assert.Equal(6, withHead.Count);
        foreach (var names in withHead.Select(note => note.Elements().Select(element => element.Name.LocalName).ToList()))
        {
            Assert.True(names.IndexOf("time-modification") < names.IndexOf("notehead"));
            Assert.True(names.IndexOf("notehead") < names.IndexOf("staff"));
        }
    }

    // ----- Slides and hammer-ons -----

    private static List<string> SlideTargets(Score score) =>
        [.. NotesOf(score).Where(note => note.SlideTarget is not null).Select(note => $"{(int)note.String}:{(int)note.Fret}>{(int)note.SlideTarget!.String}:{(int)note.SlideTarget.Fret}").Order()];

    [Fact]
    public void Slides_OfAPowerChord_AreBothReadBackOnTheirStrings()
    {
        var score = Song(":4 (3.6{ss} 5.5{ss}) (5.6 7.5) r r |");

        Assert.Equal(2, SlideTargets(score).Count);
        Assert.Equal(SlideTargets(score), SlideTargets(ThroughMusicXml(score)));
    }

    [Fact]
    public void Slides_InARunOnOneString_AreBothReadBack()
    {
        var score = Song(":4 5.6{ss} 7.6{ss} 9.6 r |");

        Assert.Equal(2, SlideTargets(score).Count);
        Assert.Equal(SlideTargets(score), SlideTargets(ThroughMusicXml(score)));
    }

    [Fact]
    public void Slides_FromAGraceNote_DoNotTakeTheEndOfTheSlideBeforeThem()
    {
        // The grace note is not written, so the end of its slide must not be written either.
        var score = Song(":4 5.6{ss} 7.6 8.6{gr ss} 9.6 r |");

        var file = Xml(score);

        Assert.Equal(["1:5>1:7"], SlideTargets(ThroughMusicXml(score)));
        Assert.Equal(file.Descendants("slide").Count(slide => slide.Attribute("type")!.Value == "start"), file.Descendants("slide").Count(slide => slide.Attribute("type")!.Value == "stop"));
    }

    [Fact]
    public void Slides_OnAStaffWithoutStrings_AreNumberedByThePlaceInTheChord()
    {
        var score = Song("\\tuning piano :4 (c4 e4) (d4 f4) r r |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        foreach (var (from, to) in beats[0].Notes.Zip(beats[1].Notes))
        {
            // alphaTex links a slide only on strings, so the two ends are joined here.
            from.SlideOutType = SlideOutType.Shift;
            from.SlideTarget = to;
            to.SlideOrigin = from;
        }

        var starts = Xml(score).Descendants("slide").Where(slide => slide.Attribute("type")!.Value == "start").Select(slide => slide.Attribute("number")!.Value);
        var stops = Xml(score).Descendants("slide").Where(slide => slide.Attribute("type")!.Value == "stop").Select(slide => slide.Attribute("number")!.Value);

        Assert.Equal(["1", "2"], starts);
        Assert.Equal(["1", "2"], stops);
    }

    [Fact]
    public void HammerOns_FromAGraceNote_WriteNoEndWithoutAStart()
    {
        // The grace note is not written, so the note it hammers on to has no mark; the hammer-on between two notes stays.
        var file = Xml(Song(":4 7.6{gr h} 9.6 5.6{h} 7.6 r |"));

        Assert.Equal(["start", "stop"], file.Descendants("hammer-on").Select(mark => mark.Attribute("type")!.Value));
    }

    [Fact]
    public void HammerOns_TwoAtOnce_HaveDifferentNumbers_AndTheStopComesBeforeTheStart()
    {
        var score = Song(":4 (5.6{h} 5.5{h}) (7.6{h} 7.5{h}) (9.6 9.5) r |");

        var marks = Xml(score).Descendants("note").Select(note => string.Join(" ", note.Descendants("hammer-on")
            .Select(mark => mark.Attribute("type")!.Value + mark.Attribute("number")!.Value))).Where(text => text.Length > 0).ToList();

        Assert.Equal(["start1", "start2", "stop1 start1", "stop2 start2", "stop1", "stop2"], marks);
    }

    // ----- Tempo places -----

    private static void AddTempo(Score score, int barIndex, double place, double bpm) =>
        score.MasterBars[barIndex].TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = bpm, RatioPosition = place, IsVisible = true });

    private static void AssertTemposReadBack(Score score, int barIndex, params (double Place, double Bpm)[] expected)
    {
        var read = ThroughMusicXml(score).MasterBars[barIndex].TempoAutomations.OrderBy(mark => mark.RatioPosition).ToList();

        Assert.Equal(expected.Select(tempo => tempo.Bpm), read.Select(mark => mark.Value));
        Assert.All(expected.Zip(read), pair => Assert.InRange(pair.Second.RatioPosition, pair.First.Place - PlaceTolerance, pair.First.Place + PlaceTolerance));
    }

    [Theory]
    [InlineData(":4 5.6 5.6 5.6 5.6 | r.1 | :4 5.6 5.6 5.6 5.6 |")]
    [InlineData(":4 5.6 5.6 5.6 5.6 | :1 5.6 | :4 5.6 5.6 5.6 5.6 |")]
    public void Tempo_InsideALongNoteOrAWholeBarRest_IsReadBackAtItsPlace(string bars)
    {
        var score = Song(bars);
        AddTempo(score, 1, 0.5, 90);

        AssertTemposReadBack(score, 1, (0.5, 90));
    }

    [Fact]
    public void Tempo_SeveralOverOneWholeNote_AreEachReadBackAtTheirPlace()
    {
        var score = Song(":4 5.6 5.6 5.6 5.6 | :1 5.6 |");
        AddTempo(score, 1, 0.25, 90);
        AddTempo(score, 1, 0.5, 100);
        AddTempo(score, 1, 0.875, 110);

        AssertTemposReadBack(score, 1, (0.25, 90), (0.5, 100), (0.875, 110));
    }

    [Fact]
    public void Tempo_BetweenTwoBeats_DoesNotWaitForTheSecondOne()
    {
        var score = Song(":4 5.6 5.6 5.6 5.6 | :2 5.6 5.6 |");
        AddTempo(score, 1, 0.25, 90);

        AssertTemposReadBack(score, 1, (0.25, 90));
    }

    [Fact]
    public void Tempo_InABarWithNothingWritten_UsesForwardsOnly()
    {
        var score = Song(":4 5.6 5.6 5.6 5.6 | r.1 |");
        score.MasterBars[1].TempoAutomations.Clear();
        score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].IsEmpty = true;
        AddTempo(score, 1, 0.5, 90);

        Assert.Empty(Xml(score).Descendants("backup"));
        AssertTemposReadBack(score, 1, (0.5, 90));
    }

    [Theory]
    [InlineData(":16 5.6 {tu 7} 5.6 {tu 7} 5.6 {tu 7} 5.6 {tu 7} 5.6 {tu 7} 5.6 {tu 7} 5.6 {tu 7} :4 5.6 5.6 5.6")]
    [InlineData(":32 5.6 {tu 9} 5.6 {tu 9} 5.6 {tu 9} 5.6 {tu 9} 5.6 {tu 9} 5.6 {tu 9} 5.6 {tu 9} 5.6 {tu 9} 5.6 {tu 9} :4 5.6 5.6 5.6")]
    public void Tempo_OnTheBeatBehindAGroup_IsReadBackOnThatBeat(string bar)
    {
        var score = Song(":4 5.6 5.6 5.6 5.6 | " + bar + " |");
        AddTempo(score, 1, 0.25, 90);

        AssertTemposReadBack(score, 1, (0.25, 90));
        Assert.Empty(Xml(score).Descendants("backup"));
    }

    // ----- Endings -----

    private static List<string> Endings(Score score) =>
        [.. Xml(score).Root!.Element("part")!.Elements("measure").SelectMany(measure => measure.Elements("barline").Elements("ending")
            .Select(ending => $"{measure.Attribute("number")!.Value}:{ending.Attribute("number")!.Value} {ending.Attribute("type")!.Value}"))];

    [Fact]
    public void Endings_ATwoBarFirstEndingWithOneMark_LastsUntilItsRepeatSign()
    {
        var score = Song("\\ro :1 0.6 | \\ae 1 2.6 | \\rc 2 3.6 | \\ae 2 5.6 |");

        Assert.Equal(["2:1 start", "3:1 stop", "4:2 start", "4:2 discontinue"], Endings(score));
        Assert.Equal([0, 1, 1, 2], ThroughMusicXml(score).MasterBars.Select(bar => (int)bar.AlternateEndings));
    }

    [Fact]
    public void Endings_ALastEndingBeforeARepeatWithoutAStartSign_StaysOneBarLong()
    {
        var score = Song("\\ro :1 0.6 | \\ae 1 \\rc 2 2.6 | \\ae 2 3.6 | 5.6 | \\rc 2 6.6 |");

        Assert.Equal(["2:1 start", "2:1 stop", "3:2 start", "3:2 discontinue"], Endings(score));
    }

    [Fact]
    public void Endings_AMiddleEndingWithOneMark_LastsUntilItsRepeatSign_WhenAnEndingFollows()
    {
        var score = Song("\\ro :1 0.6 | \\ae 1 \\rc 2 2.6 | \\ae 2 3.6 | \\rc 2 5.6 | \\ae 3 6.6 |");

        Assert.Equal(["2:1 start", "2:1 stop", "3:2 start", "4:2 stop", "5:3 start", "5:3 discontinue"], Endings(score));
    }
}
