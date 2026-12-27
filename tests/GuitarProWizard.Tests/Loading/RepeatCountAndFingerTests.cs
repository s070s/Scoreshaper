using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A huge repeat count is lowered to 99 with one warning, and an old song's missing finger is no open-string mark.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RepeatCountAndFingerTests
{
    private const string Attributes = "<attributes><divisions>1</divisions><time><beats>1</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";

    private static byte[] MusicXml(string notations, string barlines) => Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list><score-part id=\"P1\"><part-name>Lead</part-name></score-part></part-list>" +
        $"<part id=\"P1\"><measure number=\"1\">{Attributes}<barline location=\"left\"><repeat direction=\"forward\"/></barline>" +
        $"<note><pitch><step>C</step><octave>5</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type>{notations}</note>" +
        $"{barlines}</measure></part></score-partwise>");

    private static byte[] Repeated(int times) => MusicXml("", $"<barline location=\"right\"><repeat direction=\"backward\" times=\"{times.ToString(System.Globalization.CultureInfo.InvariantCulture)}\"/></barline>");

    private static int CountOf(Score score) => (int)score.MasterBars[0].RepeatCount;

    [Fact]
    public void ARepeatOfTwoBillionTimes_Plays99Times_AndOnlyTheReadingWarnsOnce()
    {
        byte[] song = Repeated(2_000_000_000);
        var warnings = new List<string>();

        var read = SongProcessor.ReadScore(song, warnings, out _, warnsOfNoteRange: false);

        Assert.Equal(99, CountOf(read));
        Assert.Equal("Bar 1: the repeat sign said to play more than 99 times, so it plays 99 times.", Assert.Single(warnings, warning => warning.Contains("99", StringComparison.Ordinal)));
        Assert.Equal(99, CountOf(ScoreReader.Load(song)));
        Assert.Equal(99, CountOf(new ScoreSource(song).LoadFresh()));
        Assert.Equal(99, CountOf(ScoreCopier.DeepCopy(read)));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    [InlineData(8)]
    [InlineData(99)]
    public void ARepeatUpTo99_StaysWithoutAWarning(int times)
    {
        var warnings = new List<string>();

        var read = SongProcessor.ReadScore(Repeated(times), warnings, out _, warnsOfNoteRange: false);

        Assert.Equal(times, CountOf(read));
        Assert.DoesNotContain(warnings, warning => warning.Contains("99 times", StringComparison.Ordinal));
    }

    [Fact]
    public void AnOldSong_WithAFingerForOneHandOnly_HasNoFingerForTheOther()
    {
        var beat = new TestBeat { Notes = [new TestNote(1, 4) { Fingers = (-1, 1) }, new TestNote(2, 5) { Fingers = (2, -1) }] };

        var score = ScoreReader.Load(new OldSongBuilder().Build([[beat]]));

        var notes = ScoreFacts.AllNotes(score).ToDictionary(note => (int)note.Fret);
        Assert.Equal((Fingers.Unknown, Fingers.IndexFinger), (notes[4].LeftHandFinger, notes[4].RightHandFinger));
        Assert.Equal((Fingers.MiddleFinger, Fingers.Unknown), (notes[5].LeftHandFinger, notes[5].RightHandFinger));
    }

    [Fact]
    public void AMusicXmlFingeringZero_Stays()
    {
        var score = ScoreReader.Load(MusicXml("<notations><technical><fingering>0</fingering></technical></notations>", ""));

        Assert.Equal(Fingers.NoOrDead, Assert.Single(ScoreFacts.AllNotes(score)).LeftHandFinger);
    }
}
