using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A part with a drum staff and a normal staff opens as two tracks, because a Guitar Pro file cannot hold both in one.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MixedDrumStaffTests
{
    private const int SnareKey = 38;
    private const int DrumChannel = 9;
    private static readonly int[] TunePitches = [72, 74, 76, 77];
    private static readonly int[] BassPitches = [36, 36, 36, 36];

    private static string NoteXml(string step, int octave, string extra, int staff, int voice) =>
        $"<note><pitch><step>{step}</step><octave>{octave}</octave></pitch><duration>1</duration>{extra}<voice>{voice}</voice><type>quarter</type><staff>{staff}</staff></note>";

    /// <summary>A part "Keys" with a tune staff and a drum staff, then a part "Bass".</summary>
    private static byte[] Song(bool hasDrumList, bool isDrumStaffAbove)
    {
        string drumList = hasDrumList
            ? "<score-instrument id=\"P1-I39\"><instrument-name>Snare</instrument-name></score-instrument>" +
              $"<midi-instrument id=\"P1-I39\"><midi-unpitched>{SnareKey + 1}</midi-unpitched><volume>50</volume><pan>-90</pan></midi-instrument>"
            : "";
        string instrument = hasDrumList ? "<instrument id=\"P1-I39\"/>" : "";
        int tuneStaff = isDrumStaffAbove ? 2 : 1;
        int drumStaff = 3 - tuneStaff;
        string tune = string.Concat("CDEF".Select(step => NoteXml(step.ToString(), 5, "", tuneStaff, 1)));
        string drums = string.Concat(Enumerable.Repeat(
            $"<note><unpitched><display-step>C</display-step><display-octave>5</display-octave></unpitched><duration>1</duration>{instrument}<voice>5</voice><type>quarter</type><staff>{drumStaff}</staff></note>", 4));
        string attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves>" +
            $"<clef number=\"{tuneStaff}\"><sign>G</sign><line>2</line></clef><clef number=\"{drumStaff}\"><sign>percussion</sign></clef></attributes>";
        string bassAttributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>F</sign><line>4</line></clef></attributes>";
        string bass = string.Concat(Enumerable.Repeat(NoteXml("C", 2, "", 1, 1), 4));
        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            $"<part-list><score-part id=\"P1\"><part-name>Keys</part-name>{drumList}</score-part><score-part id=\"P2\"><part-name>Bass</part-name></score-part></part-list>" +
            $"<part id=\"P1\"><measure number=\"1\">{attributes}{tune}<backup><duration>4</duration></backup>{drums}</measure></part>" +
            $"<part id=\"P2\"><measure number=\"1\">{bassAttributes}{bass}</measure></part></score-partwise>");
    }

    private static List<Note> Notes(Track track) => TrackSongs.Notes(track).ToList();

    private static void AssertTuneAndDrums(Track tune, Track drums, bool hasDrumList, int semitones = 0)
    {
        Assert.False(Assert.Single(tune.Staves).IsPercussion);
        Assert.True(Assert.Single(drums.Staves).IsPercussion);
        Assert.Empty(tune.PercussionArticulations);
        Assert.Equal((tune.Name + " drums").Replace('\u00a0', ' '), drums.Name.Replace('\u00a0', ' '));
        Assert.All(Notes(tune), note => Assert.False(note.IsPercussion));
        Assert.Equal(TunePitches.Select(pitch => pitch + semitones), Notes(tune).Select(note => (int)note.RealValue));
        Assert.Equal(4, Notes(drums).Count);
        Assert.All(Notes(drums), note => Assert.True(note.IsPercussion));
        if (hasDrumList)
        {
            Assert.All(Notes(drums), note => Assert.Equal(SnareKey, DrumSounds.SoundingPitch(note)));
        }
    }

    private static void AssertTracks(Score score, bool hasDrumList, int semitones = 0)
    {
        // alphaTab's MusicXML reader turns the spaces of a part name into non-breaking ones.
        Assert.Equal(["Keys", "Keys drums", "Bass"], TrackSongs.Names(score).Select(name => name.Replace('\u00a0', ' ')));
        AssertTuneAndDrums(score.Tracks[0], score.Tracks[1], hasDrumList, semitones);
        Assert.Equal([0, 1, 2], score.Tracks.Select(track => (int)track.Index));
        Assert.All(score.Tracks.SelectMany(track => track.Staves), staff => Assert.Equal(score.MasterBars.Count, staff.Bars.Count));
        Assert.Equal(BassPitches.Select(pitch => pitch + semitones), Notes(score.Tracks[2]).Select(note => (int)note.RealValue));
        var channels = score.Tracks.Select(track => (int)track.PlaybackInfo.PrimaryChannel).ToList();
        Assert.Equal(DrumChannel, channels[1]);
        Assert.NotEqual(DrumChannel, channels[0]);
        Assert.NotEqual(DrumChannel, channels[2]);
        Assert.NotEqual(channels[0], channels[2]);
    }

    private static (double Volume, double Balance, bool IsMute, bool IsSolo) MixOf(Track track) =>
        (track.PlaybackInfo.Volume, track.PlaybackInfo.Balance, track.PlaybackInfo.IsMute, track.PlaybackInfo.IsSolo);

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void MusicXml_OpensAsATuneTrackAndADrumTrack_AndStaysSoAfterSaving(bool hasDrumList, bool isDrumStaffAbove)
    {
        var opened = ScoreReader.Load(Song(hasDrumList, isDrumStaffAbove));

        AssertTracks(opened, hasDrumList);
        Assert.Equal(MixOf(opened.Tracks[0]), MixOf(opened.Tracks[1]));
        AssertTracks(TestSongs.RoundTrip(opened), hasDrumList);
        AssertTracks(ScoreReader.Load(MusicXmlWriter.Write(opened).Bytes), hasDrumList);
    }

    [Fact]
    public void Transpose_MovesTheTuneAndLeavesTheDrums()
    {
        var opened = ScoreReader.Load(Song(hasDrumList: true, isDrumStaffAbove: false));

        Repitcher.Apply(opened, new PitchPlan { Semitones = 2 });

        AssertTracks(opened, hasDrumList: true, semitones: 2);
    }

    [Fact]
    public void TheDrumsStillSound_InAMidiFileOfTheSavedSong()
    {
        var saved = TestSongs.RoundTrip(ScoreReader.Load(Song(hasDrumList: true, isDrumStaffAbove: false)));

        var keys = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(saved))).GetNotes()
            .Where(note => (int)note.Channel == DrumChannel).Select(note => (int)note.NoteNumber);

        Assert.Equal(Enumerable.Repeat(SnareKey, 4), keys);
    }

    // The drum staff stands first: in alphaTex a percussion instrument named after a normal staff marks the whole track.
    [Fact]
    public void AlphaTex_OpensAsATuneTrackAndADrumTrack_AndStaysSoAfterSaving()
    {
        var opened = TestSongs.FromAlphaTex("\\title \"K\" . \\track \"Keys\" \\instrument percussion :4 38 38 38 38 | \\staff{score} \\tuning piano :4 c5 d5 e5 f5 |");
        var saved = TestSongs.RoundTrip(opened);

        Assert.Equal(["Keys", "Keys drums"], TrackSongs.Names(opened));
        AssertTuneAndDrums(opened.Tracks[0], opened.Tracks[1], hasDrumList: true);
        AssertTuneAndDrums(saved.Tracks[0], saved.Tracks[1], hasDrumList: true);
    }

    [Fact]
    public void ReadingSuchASong_SaysThatTheDrumsGotTheirOwnTrack()
    {
        var warnings = new List<string>();

        SongProcessor.ReadScore(Song(hasDrumList: true, isDrumStaffAbove: false), warnings, out _);

        Assert.Contains("The drums of \"Keys\" are now a track of their own, \"Keys drums\".", warnings);
    }

    [Fact]
    public void APianoAndADrumTrackWithTwoStaves_StayOneTrack()
    {
        var piano = ScoreReader.Load(MusicXmlSongs.Piano());
        var drums = TestSongs.RoundTrip(TestSongs.FromAlphaTex(
            "\\title \"D\" . \\track \"Kit\" \\instrument percussion :4 38 38 38 38 | \\staff{score} \\instrument percussion :4 36 36 36 36 |"));

        Assert.Equal(2, Assert.Single(piano.Tracks).Staves.Count);
        // alphaTab's Guitar Pro reader marks only the first staff of a saved drum track, and the second one has no pitches: no tune.
        Assert.Equal(2, Assert.Single(drums.Tracks).Staves.Count);
    }
}
