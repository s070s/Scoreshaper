using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Tracks;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>MusicXML parts that name their instrument in words and not as a MIDI number.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlSoundNameTests
{
    private static string Named(string id, string name, string sound = "") =>
        $"<score-instrument id=\"{id}\"><instrument-name>{name}</instrument-name>" +
        (sound.Length > 0 ? $"<instrument-sound>{sound}</instrument-sound>" : "") + "</score-instrument>";

    private static string PartEntry(string id, string name, string instruments = "") =>
        $"<score-part id=\"{id}\"><part-name>{name}</part-name>{instruments}</score-part>";

    private static string Part(string id, string notes, string clef = "G") =>
        $"<part id=\"{id}\"><measure number=\"1\"><attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time>" +
        $"<clef><sign>{clef}</sign><line>2</line></clef></attributes>{notes}</measure></part>";

    private static string Pitched(string step, string instrument = "") =>
        $"<note><pitch><step>{step}</step><octave>4</octave></pitch><duration>1</duration>" +
        (instrument.Length > 0 ? $"<instrument id=\"{instrument}\"/>" : "") + "<type>quarter</type></note>";

    private static string Hit(string instrument) =>
        "<note><unpitched><display-step>C</display-step><display-octave>5</display-octave></unpitched><duration>2</duration>" +
        $"<instrument id=\"{instrument}\"/><type>half</type></note>";

    private static string Four() => Pitched("C") + Pitched("D") + Pitched("E") + Pitched("F");

    private static byte[] Song(string partList, string parts) => Encoding.UTF8.GetBytes(
        $"<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\"><part-list>{partList}</part-list>{parts}</score-partwise>");

    private static int Program(Score score, int track = 0) => (int)score.Tracks[track].PlaybackInfo.Program;

    [Theory]
    [InlineData("pluck.guitar.acoustic", 25)]
    [InlineData("pluck.guitar.electric", 27)]
    [InlineData("pluck.bass.electric", 33)]
    [InlineData("wind.flutes.flute", 73)]
    [InlineData("brass.trumpet", 56)]
    public void ASoundName_GivesThePartItsSound(string sound, int program)
    {
        var score = ScoreReader.Load(Song(PartEntry("P1", "Part", Named("I1", "Lead", sound)), Part("P1", Four())));

        Assert.Equal(program, Program(score));
    }

    [Theory]
    [InlineData("Guitar", 25)]
    [InlineData("Bass Guitar", 33)]
    [InlineData("Bass Voice", 0)]
    [InlineData("Soprano", 0)]
    [InlineData("Vocals", 0)]
    public void APartWithATitleOnly_GoesByItsTitle(string name, int program)
    {
        var score = ScoreReader.Load(Song(PartEntry("P1", name), Part("P1", Four())));

        Assert.Equal(program, Program(score));
    }

    [Theory]
    [InlineData("drum.bass-drum", "drum.snare-drum", "One", "Two")]
    [InlineData("", "", "Kick", "Snare")]
    public void ADrumPartNamedInWords_PlaysKickAndSnare(string firstSound, string secondSound, string firstName, string secondName)
    {
        string instruments = Named("I1", firstName, firstSound) + Named("I2", secondName, secondSound);

        var score = ScoreReader.Load(Song(PartEntry("P1", "Kit", instruments), Part("P1", Hit("I1") + Hit("I2"), "percussion")));

        Assert.True(score.Tracks[0].IsPercussion);
        Assert.Equal([36, 38], TrackSongs.Notes(score.Tracks[0]).Select(DrumSounds.SoundingPitch));
        Assert.Equal(9, (int)score.Tracks[0].PlaybackInfo.PrimaryChannel);
    }

    [Fact]
    public void APartThatNamesAMidiSound_StaysAsTheFileSaysIt()
    {
        string instruments = Named("I1", "Guitar", "pluck.guitar.electric") +
            "<midi-instrument id=\"I1\"><midi-program>1</midi-program></midi-instrument>";
        byte[] song = Song(PartEntry("P1", "Guitar", instruments), Part("P1", Four()));

        Assert.Same(song, MusicXmlSoundNameFixer.Fix(song).Bytes);
        Assert.Equal(0, Program(ScoreReader.Load(song)));
    }

    [Fact]
    public void TwoInstrumentsOfOnePart_KeepTheirPitches_AndChangeTheSound()
    {
        string instruments = Named("I1", "Flute", "wind.flutes.flute") + Named("I2", "Piccolo", "wind.flutes.flute.piccolo");
        string notes = Pitched("C", "I1") + Pitched("D", "I2") + Pitched("E", "I2") + Pitched("F", "I2");

        var score = ScoreReader.Load(Song(PartEntry("P1", "Winds", instruments), Part("P1", notes)));

        Assert.Equal(73, Program(score));
        Assert.All(TrackSongs.Notes(score.Tracks[0]), note => Assert.False(note.IsPercussion));
        var changes = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Automations.Where(change => change.Type == AutomationType.Instrument);
        Assert.Equal(72, (int)Assert.Single(changes).Value);
    }

    private static string Numbered(string id, int channel, int unpitched) =>
        $"<midi-instrument id=\"{id}\"><midi-channel>{channel}</midi-channel><midi-program>1</midi-program>" +
        (unpitched > 0 ? $"<midi-unpitched>{unpitched}</midi-unpitched>" : "") + "</midi-instrument>";

    [Fact]
    public void ADrumPartWithASoundButNoDrumNumbers_GetsThem()
    {
        string instruments = Named("I1", "Kick") + Named("I2", "Snare") + Numbered("I1", 10, 0) + Numbered("I2", 10, 0);

        var score = ScoreReader.Load(Song(PartEntry("P1", "Kit", instruments), Part("P1", Hit("I1") + Hit("I2"), "percussion")));

        Assert.Equal([36, 38], TrackSongs.Notes(score.Tracks[0]).Select(DrumSounds.SoundingPitch));
    }

    [Fact]
    public void ADrumPartWithAllItsNumbers_IsNotRewritten()
    {
        string instruments = Named("I1", "Kick") + Numbered("I1", 10, 37);
        byte[] song = Song(PartEntry("P1", "Kit", instruments), Part("P1", Hit("I1") + Hit("I1"), "percussion"));

        Assert.Same(song, MusicXmlSoundNameFixer.Fix(song).Bytes);
    }

    [Theory]
    [InlineData("<part-name></part-name>", "", "Track 1 is, so it is")]
    [InlineData("", "", "Track 1 is, so it is")]
    [InlineData("<part-name>Horn</part-name>", "<part-name> </part-name>", "Horn and Track 2 are, so they are")]
    public void TheWarning_GivesAPartWithoutANameTheNameOfItsTrack(string first, string second, string which)
    {
        bool hasTwo = second.Length > 0;
        string list = $"<score-part id=\"P1\">{first}</score-part>" + (hasTwo ? $"<score-part id=\"P2\">{second}</score-part>" : "");
        string parts = Part("P1", Four()) + (hasTwo ? Part("P2", Four()) : "");
        var warnings = new List<string>();

        SongProcessor.ReadScore(Song(list, parts), warnings, out _, warnsOfNoteRange: false);

        Assert.Contains($"The file does not say which instrument {which} written as piano notes without a tab.", warnings);
    }

    [Fact]
    public void TheWarning_NamesOnlyThePartsThatStayAPiano()
    {
        string list = PartEntry("P1", "Electric Guitar") + PartEntry("P2", "Horn") + PartEntry("P3", "Piano") +
            PartEntry("P4", "Solo", Named("I1", "Solo", "wind.flutes.flute"));
        byte[] song = Song(list, Part("P1", Four()) + Part("P2", Four()) + Part("P3", Four()) + Part("P4", Four()));
        var warnings = new List<string>();

        SongProcessor.ReadScore(song, warnings, out _, warnsOfNoteRange: false);

        Assert.Contains("The file does not say which instrument Horn is, so it is written as piano notes without a tab.", warnings);
        Assert.DoesNotContain(warnings, warning => warning.Contains("Guitar", StringComparison.Ordinal));
    }
}
