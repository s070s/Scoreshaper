using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The sound changes and the swing of a MusicXML part: a sound element inside a direction, and notes that name another instrument.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlSoundTests
{
    private const string Attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";
    private const int BarTicks = 3840;

    private static string Instrument(string id, int program, int channel = 1) =>
        $"<score-instrument id=\"{id}\"><instrument-name>{id}</instrument-name></score-instrument>" +
        $"<midi-instrument id=\"{id}\"><midi-channel>{channel}</midi-channel><midi-program>{program}</midi-program></midi-instrument>";

    private static string Notes(string instrument = "") => string.Concat(Enumerable.Repeat(
        "<note><pitch><step>C</step><octave>5</octave></pitch><duration>1</duration>" +
        (instrument.Length > 0 ? $"<instrument id=\"{instrument}\"/>" : "") + "<voice>1</voice><type>quarter</type></note>", 4));

    private static string Sound(string inside) => $"<direction><direction-type><words>Change</words></direction-type><sound>{inside}</sound></direction>";

    private static string Program(int program) => Sound($"<midi-instrument id=\"I1\"><midi-program>{program}</midi-program></midi-instrument>");

    private static Score Opened(string instruments, string[] bars)
    {
        string measures = string.Concat(bars.Select((bar, index) => $"<measure number=\"{index + 1}\">{(index == 0 ? Attributes : "")}{bar}</measure>"));
        return ScoreReader.Load(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            $"<part-list><score-part id=\"P1\"><part-name>Lead</part-name>{instruments}</score-part></part-list><part id=\"P1\">{measures}</part></score-partwise>"));
    }

    /// <summary>
    /// Every change on a beat of the first track: bar, kind and value. The sound alphaTab itself puts on the first beat, the track's own, is left out.
    /// </summary>
    private static List<string> Changes(Score score)
    {
        var track = score.Tracks[0];
        return
        [
            .. track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
                .SelectMany(beat => beat.Automations
                    .Where(mark => !(beat.Voice.Bar.Index == 0 && beat.Index == 0 && mark.Type == AutomationType.Instrument && mark.Value == track.PlaybackInfo.Program))
                    .Select(mark => $"{beat.Voice.Bar.Index + 1}: {mark.Type} {mark.Value}")),
        ];
    }

    private const string TwoStaves = "<attributes><staves>2</staves></attributes>";

    /// <summary>A bar of four quarters on the first staff and, after a backup, four more in another voice.</summary>
    private static string Both(string first, string second, int secondStaff) =>
        Notes(first) + "<backup><duration>4</duration></backup>" +
        Notes(second).Replace("<voice>1</voice>", "<voice>2</voice>", StringComparison.Ordinal)
            .Replace("</type>", $"</type><staff>{secondStaff}</staff>", StringComparison.Ordinal);

    [Theory]
    [InlineData(2)]
    [InlineData(1)]
    public void TwoInstrumentsThatPlayTogether_KeepTheSoundOfTheTrack(int secondStaff)
    {
        string staves = secondStaff > 1 ? TwoStaves : "";
        string bar = Both("I1", "I2", secondStaff);

        var score = Opened(Instrument("I1", 74) + Instrument("I2", 73, 2), [staves + bar, bar, bar]);

        Assert.Empty(Changes(score));
    }

    [Fact]
    public void BothStavesChangingToTheSameInstrument_GiveOneChange()
    {
        var score = Opened(
            Instrument("I1", 74) + Instrument("I2", 73, 2),
            [TwoStaves + Both("I1", "I1", 2), Both("I1", "I1", 2), Both("I2", "I2", 2), Both("I2", "I2", 2)]);

        Assert.Equal(["3: Instrument 72"], Changes(score));
    }

    [Fact]
    public void AStaffThatChanges_WhileTheOtherRests_ChangesTheSound()
    {
        const string rests = "<backup><duration>4</duration></backup><note><rest/><duration>4</duration><voice>2</voice><type>whole</type><staff>2</staff></note>";

        var score = Opened(Instrument("I1", 74) + Instrument("I2", 73, 2), [TwoStaves + Notes("I1") + rests, Notes("I1") + rests, Notes("I2") + rests]);

        Assert.Equal(["3: Instrument 72"], Changes(score));
    }

    [Fact]
    public void ASoundInADirection_ChangesTheSoundAtItsBar()
    {
        var score = Opened(Instrument("I1", 28), [Notes(), Notes(), Notes(), Notes(), Program(31) + Notes()]);

        Assert.Equal(["5: Instrument 30"], Changes(score));
        var midi = MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score)));
        Assert.Contains(midi.GetTimedEvents(), timed => timed.Time == 4 * BarTicks && timed.Event is ProgramChangeEvent change && change.ProgramNumber == 30);
    }

    [Fact]
    public void VolumeAndPanInADirection_AreChangedToo()
    {
        var score = Opened(Instrument("I1", 28), [Notes(), Sound("<midi-instrument id=\"I1\"><volume>50</volume><pan>-90</pan></midi-instrument>") + Notes()]);

        Assert.Equal(["2: Volume 8", "2: Balance 0"], Changes(score));
    }

    [Fact]
    public void NotesThatNameAnotherInstrument_ChangeTheSound_AndBack()
    {
        var score = Opened(Instrument("I1", 74) + Instrument("I2", 73, 2), [Notes("I1"), Notes("I2"), Notes("I1")]);

        Assert.Equal(["2: Instrument 72", "3: Instrument 73"], Changes(score));
    }

    [Fact]
    public void TheSameSoundAsBefore_ChangesNothing()
    {
        var score = Opened(Instrument("I1", 28) + Instrument("I2", 28, 2), [Notes("I1"), Program(28) + Notes("I2"), Notes()]);

        Assert.Empty(Changes(score));
    }

    [Fact]
    public void ADrumPart_GetsNoSoundChange()
    {
        string drums = "<score-instrument id=\"I1\"><instrument-name>Snare</instrument-name></score-instrument>" +
            "<midi-instrument id=\"I1\"><midi-channel>10</midi-channel><midi-program>1</midi-program><midi-unpitched>39</midi-unpitched></midi-instrument>";
        string hits = string.Concat(Enumerable.Repeat(
            "<note><unpitched><display-step>C</display-step><display-octave>5</display-octave></unpitched><duration>1</duration><instrument id=\"I1\"/><voice>1</voice><type>quarter</type></note>", 4));

        var score = Opened(drums, [hits, Program(31) + hits]);

        Assert.DoesNotContain(Changes(score), change => change.Contains("Instrument", StringComparison.Ordinal));
    }

    [Fact]
    public void Swing_HoldsUpToTheStraightSign()
    {
        string swing = Sound("<swing><first>2</first><second>1</second></swing>");
        string straight = Sound("<swing><straight/></swing>");
        string[] bars = [swing + Notes(), Notes(), Notes(), Notes(), Notes(), Notes(), Notes(), Notes(), straight + Notes(), Notes()];

        var score = Opened(Instrument("I1", 28), bars);

        var wanted = Enumerable.Repeat(TripletFeel.Triplet8th, 8).Concat(Enumerable.Repeat(TripletFeel.NoTripletFeel, 2));
        Assert.Equal(wanted, score.MasterBars.Select(bar => bar.TripletFeel));
    }

    [Theory]
    [InlineData(3, 1, "eighth", TripletFeel.Dotted8th)]
    [InlineData(1, 3, "16th", TripletFeel.Scottish16th)]
    [InlineData(2, 1, "16th", TripletFeel.Triplet16th)]
    public void Swing_OfTheOtherKinds_IsRead(int first, int second, string type, TripletFeel feel)
    {
        string swing = Sound($"<swing><first>{first}</first><second>{second}</second><swing-type>{type}</swing-type></swing>");

        var score = Opened(Instrument("I1", 28), [swing + Notes(), Notes()]);

        Assert.All(score.MasterBars, bar => Assert.Equal(feel, bar.TripletFeel));
    }
}
