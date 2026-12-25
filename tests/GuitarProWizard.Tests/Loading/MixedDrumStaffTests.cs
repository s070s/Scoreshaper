using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A part with a drum staff and a normal staff: only the drum staff is turned into drums.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MixedDrumStaffTests
{
    private const int SnareKey = 38;
    private static readonly int[] TunePitches = [72, 74, 76, 77];

    private static byte[] Song(bool hasDrumList)
    {
        string drumList = hasDrumList
            ? "<score-instrument id=\"P1-I39\"><instrument-name>Snare</instrument-name></score-instrument>" +
              $"<midi-instrument id=\"P1-I39\"><midi-unpitched>{SnareKey + 1}</midi-unpitched></midi-instrument>"
            : "";
        string instrument = hasDrumList ? "<instrument id=\"P1-I39\"/>" : "";
        string tune = string.Concat("CDEF".Select(step =>
            $"<note><pitch><step>{step}</step><octave>5</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type><staff>1</staff></note>"));
        string drums = string.Concat(Enumerable.Repeat(
            $"<note><unpitched><display-step>C</display-step><display-octave>5</display-octave></unpitched><duration>1</duration>{instrument}<voice>5</voice><type>quarter</type><staff>2</staff></note>", 4));
        string attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves>" +
            "<clef number=\"1\"><sign>G</sign><line>2</line></clef><clef number=\"2\"><sign>percussion</sign></clef></attributes>";
        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            $"<part-list><score-part id=\"P1\"><part-name>Keys</part-name>{drumList}</score-part></part-list>" +
            $"<part id=\"P1\"><measure number=\"1\">{attributes}{tune}<backup><duration>4</duration></backup>{drums}</measure></part></score-partwise>");
    }

    private static List<Note> Notes(Staff staff) => staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();

    private static void AssertTuneAndDrums(Staff tune, Staff drums, bool hasDrumList)
    {
        Assert.All(Notes(tune), note => Assert.False(note.IsPercussion));
        Assert.Equal(TunePitches, Notes(tune).Select(note => (int)note.RealValue));
        Assert.Equal(4, Notes(drums).Count);
        Assert.All(Notes(drums), note => Assert.True(note.IsPercussion));
        if (hasDrumList)
        {
            Assert.All(Notes(drums), note => Assert.Equal(SnareKey, DrumSounds.SoundingPitch(note)));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MusicXml_TheTuneKeepsItsPitches_AndTheDrumStaffPlaysDrums(bool hasDrumList)
    {
        var opened = ScoreReader.Load(Song(hasDrumList));

        AssertTuneAndDrums(opened.Tracks[0].Staves[0], opened.Tracks[0].Staves[1], hasDrumList);
    }

    // The drum staff stands first here: alphaTab's Guitar Pro reader marks only the first staff of a saved drum track as a drum staff.
    [Fact]
    public void AlphaTex_TheTuneKeepsItsPitches_AndTheDrumStaffPlaysDrums_AlsoInASavedFile()
    {
        var opened = TestSongs.FromAlphaTex("\\title \"K\" . \\track \"Keys\" \\instrument percussion :4 38 38 38 38 | \\staff{score} \\tuning piano :4 c5 d5 e5 f5 |");
        var saved = TestSongs.RoundTrip(opened);

        AssertTuneAndDrums(opened.Tracks[0].Staves[1], opened.Tracks[0].Staves[0], hasDrumList: true);
        AssertTuneAndDrums(saved.Tracks[0].Staves[1], saved.Tracks[0].Staves[0], hasDrumList: true);
    }
}
