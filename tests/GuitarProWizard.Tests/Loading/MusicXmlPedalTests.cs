using System.Globalization;
using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Pedal marks of a MusicXML song, over bar lines and on two staves.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlPedalTests
{
    private const int Bars = 4;

    /// <summary>Four bars of quarter notes on one or two staves. A mark is "bar:beat:type" or "bar:beat:type:staff", bar and beat from 1.</summary>
    private static byte[] Song(string marks, int staves = 1, string offset = "")
    {
        var bars = new StringBuilder();
        for (int bar = 1; bar <= Bars; bar++)
        {
            string attributes = bar == 1
                ? "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time>"
                    + (staves == 2 ? "<staves>2</staves>" : "") + "</attributes>"
                : "";
            bars.Append(CultureInfo.InvariantCulture, $"<measure number=\"{bar}\">{attributes}");
            for (int staff = 1; staff <= staves; staff++)
            {
                bars.Append(staff > 1 ? "<backup><duration>4</duration></backup>" : "");
                for (int beat = 1; beat <= 4; beat++)
                {
                    bars.Append(MarksAt(marks, bar, beat, staff, offset));
                    bars.Append(CultureInfo.InvariantCulture,
                        $"<note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><voice>{staff}</voice><type>quarter</type><staff>{staff}</staff></note>");
                }
            }

            bars.Append("</measure>");
        }

        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">"
            + "<part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list>"
            + $"<part id=\"P1\">{bars}</part></score-partwise>");
    }

    private static string MarksAt(string marks, int bar, int beat, int staff, string offset)
    {
        var here = marks.Split(' ').Select(mark => mark.Split(':'))
            .Where(mark => mark[0] == bar.ToString(CultureInfo.InvariantCulture) && mark[1] == beat.ToString(CultureInfo.InvariantCulture))
            .Where(mark => (mark.Length > 3 ? mark[3] : "1") == staff.ToString(CultureInfo.InvariantCulture));
        string shift = offset.Length > 0 ? $"<offset>{offset}</offset>" : "";
        return string.Concat(here.Select(mark => $"<direction><direction-type><pedal type=\"{mark[2]}\"/></direction-type>"
            + $"{(mark[2] == "stop" ? shift : "")}<staff>{staff}</staff></direction>"));
    }

    private static string Spans(Score score, int staff = 0) => string.Join(",",
        RollSustainPedals.SpansOf(score, 0, staff, RollTimeMap.From(score))
            .Select(span => string.Create(CultureInfo.InvariantCulture, $"{span.Start}-{span.End}")));

    [Theory]
    [InlineData("1:1:start 2:1:stop", "0-3840")]
    [InlineData("1:1:start 4:1:stop", "0-11520")]
    [InlineData("1:1:start 2:1:change 3:1:change 4:3:stop", "0-3840,3840-7680,7680-13440")]
    [InlineData("1:2:start 1:4:stop", "960-2880")]
    [InlineData("1:1:start 1:2:stop 1:3:start 1:4:stop", "0-960,1920-2880")]
    [InlineData("1:3:start 3:1:stop", "1920-7680")]
    [InlineData("1:1:start 2:2:start 3:1:stop", "0-4800,4800-7680")]
    [InlineData("1:1:start 2:1:discontinue 3:1:resume 4:1:stop", "0-3840,7680-11520")]
    public void TheStretchesAreThoseOfTheFile_AlsoAfterTwoSaves(string marks, string expected)
    {
        var score = ScoreReader.Load(Song(marks));
        var saved = TestSongs.RoundTrip(score);
        var savedTwice = TestSongs.RoundTrip(saved);

        Assert.Equal(expected, Spans(score));
        Assert.Equal(expected, Spans(saved));
        Assert.Equal(expected, Spans(savedTwice));
    }

    [Fact]
    public void AStopWithAnOffset_LiftsThere()
    {
        var score = ScoreReader.Load(Song("1:1:start 2:1:stop", offset: "2"));

        Assert.Equal("0-5760", Spans(score));
    }

    [Fact]
    public void TwoStaves_HaveTheirOwnPedal()
    {
        var score = ScoreReader.Load(Song("1:1:start 2:1:stop 2:3:start:2 3:3:stop:2", staves: 2));

        Assert.Equal("0-3840", Spans(score));
        Assert.Equal("5760-9600", Spans(score, staff: 1));
    }

    [Fact]
    public void APedalWithoutAStop_GoesOn()
    {
        var score = ScoreReader.Load(Song("2:1:start"));

        var span = Assert.Single(RollSustainPedals.SpansOf(score, 0, 0, RollTimeMap.From(score)));
        Assert.Equal(3840, span.Start);
    }

    [Fact]
    public void ASostenutoPedal_IsLeftOutAndNamed()
    {
        byte[] song = Song("1:1:sostenuto 2:1:stop");
        var warnings = new List<string>();

        SongProcessor.ReadScore(song, warnings, out _, warnsOfNoteRange: false);

        Assert.Equal("", Spans(ScoreReader.Load(song)));
        Assert.Contains("Not taken over from this MusicXML file: 1 sostenuto pedal mark.", warnings);
    }
}
