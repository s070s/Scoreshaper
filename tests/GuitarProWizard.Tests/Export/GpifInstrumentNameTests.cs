using System.IO.Compression;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Export;

/// <summary>A Guitar Pro save names instruments, flats, frets and sounds as Guitar Pro's own files do.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class GpifInstrumentNameTests
{
    private const string Tuning = "\\tuning E4 B3 G3 D3 A2 E2";

    private static XDocument Gpif(byte[] file)
    {
        using var zip = new ZipArchive(new MemoryStream(file));
        using var content = zip.GetEntry("Content/score.gpif")!.Open();
        return XDocument.Load(content);
    }

    private static List<XElement> Tracks(XDocument file) => [.. file.Root!.Element("Tracks")!.Elements("Track")];

    private static List<XElement> Properties(XDocument file, string name) =>
        [.. file.Descendants("Property").Where(property => (string?)property.Attribute("name") == name)];

    private static Score Guitar(string bars = ":4 3.6 3.6 3.6 3.6 |") =>
        TestSongs.FromAlphaTex($"\\title \"G\" . \\track \"Guitar\" \\instrument 25 {Tuning} {bars}");

    [Fact]
    public void GuitarsSayGuitar_AndAFiveStringBassSaysBass()
    {
        var score = TrackSongs.Build(
            $"\\track \"Six\" \\instrument 25 {Tuning} :4 3.6 r r r |",
            "\\track \"Seven\" \\instrument 29 \\tuning E4 B3 G3 D3 A2 E2 B1 :4 3.7 r r r |",
            "\\track \"Five\" \\instrument 33 \\tuning G2 D2 A1 E1 B0 :4 3.5 r r r |");

        byte[] file = GuitarProWriter.ToBytes(score);

        Assert.Equal(["Guitar", "Guitar", "Bass"], Properties(Gpif(file), "Tuning").Select(tuning => tuning.Element("Instrument")!.Value));
        Assert.Equal(EditTestHelper.NoteFacts(score), EditTestHelper.NoteFacts(ScoreReader.Load(file)));
    }

    [Theory]
    [InlineData(KeySignature.C, false)]
    [InlineData(KeySignature.G, false)]
    [InlineData(KeySignature.F, true)]
    public void TheFlatMarks_StandOnlyInAKeyWithFlats(KeySignature key, bool wanted)
    {
        var score = Guitar();
        score.Tracks[0].Staves[0].Bars[0].KeySignature = key;

        var file = Gpif(GuitarProWriter.ToBytes(score));

        Assert.Equal(wanted, Properties(file, "Tuning").Single().Element("Flat") is not null);
        Assert.Equal(wanted, Properties(file, "TuningFlat").Count == 1);
    }

    [Fact]
    public void TheFretCount_IsANumber()
    {
        var file = Gpif(GuitarProWriter.ToBytes(Guitar()));

        Assert.Equal("24", Properties(file, "FretCount").Single().Element("Number")?.Value);
        Assert.Null(Properties(file, "FretCount").Single().Element("Fret"));
    }

    [Fact]
    public void NoTrackBrushesByItself_AndMultiVoiceIsZero()
    {
        var score = TrackSongs.Build(
            $"\\track \"Guitar\" \\instrument 25 {Tuning} \\voice :4 3.6 3.6 3.6 3.6 | \\voice :4 5.5 5.5 5.5 5.5 |",
            $"\\track \"Piano\" \\instrument piano {Tuning} :4 3.5 r r r |",
            "\\track \"Drums\" \\instrument percussion :4 36 38 42 38 |");

        byte[] file = GuitarProWriter.ToBytes(score);

        var xml = Gpif(file);
        Assert.Empty(xml.Descendants("AutoBrush"));
        Assert.Equal("0>", xml.Descendants("MultiVoice").Single().Value);
        Assert.Equal(EditTestHelper.NoteFacts(score), EditTestHelper.NoteFacts(ScoreReader.Load(file)));
    }

    private static void Change(Score score, int bar, AutomationType type, int value) =>
        score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[0].Automations.Add(new Automation { Type = type, Value = value });

    private static List<(int Bar, int Value)> Changes(Score score, AutomationType type) =>
    [
        .. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats.SelectMany(beat => beat.Automations)
            .Where(change => change.Type == type)
            .Select(change => ((int)bar.Index, (int)change.Value))),
    ];

    /// <summary>The names of the track's sounds, and how many sound changes point to each of them.</summary>
    private static List<(string Name, int Changes)> Sounds(byte[] file)
    {
        var track = Tracks(Gpif(file))[0];
        var values = track.Element("Automations")!.Elements("Automation").Where(change => change.Element("Type")!.Value == "Sound")
            .Select(change => change.Element("Value")!.Value).ToList();
        return
        [
            .. track.Element("Sounds")!.Elements("Sound").Select(sound =>
            {
                string key = $"{sound.Element("Path")!.Value};{sound.Element("Name")!.Value};{sound.Element("Role")!.Value}";
                Assert.Equal(sound.Element("Name")!.Value, sound.Element("Label")!.Value);
                return (sound.Element("Name")!.Value, values.Count(value => value == key));
            }),
        ];
    }

    [Fact]
    public void TheSameSoundAgain_IsOneEntryWithItsName()
    {
        var score = Guitar(string.Join(" ", Enumerable.Repeat(":1 3.6 |", 28)));
        score.Tracks[0].PlaybackInfo.Program = 81;
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Automations.Clear();
        (int Bar, int Program)[] wanted = [(0, 81), (11, 99), (23, 81), (27, 99)];
        foreach (var (bar, program) in wanted)
        {
            Change(score, bar, AutomationType.Instrument, program);
        }

        byte[] file = GuitarProWriter.ToBytes(score);

        Assert.Equal([(InstrumentFamilies.SoundName(81), 2), (InstrumentFamilies.SoundName(99), 2)], Sounds(file));
        Assert.Equal(Changes(score, AutomationType.Instrument), Changes(ScoreReader.Load(file), AutomationType.Instrument));
    }

    [Fact]
    public void OneProgramWithTwoBanks_HasTwoEntriesWithDifferentNames()
    {
        var score = Guitar(":1 3.6 | 3.6 | 3.6 |");
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Automations.Clear();
        Change(score, 0, AutomationType.Instrument, 25);
        Change(score, 2, AutomationType.Instrument, 25);
        Change(score, 2, AutomationType.Bank, 1);

        byte[] file = GuitarProWriter.ToBytes(score);

        string name = InstrumentFamilies.SoundName(25);
        Assert.Equal([(name, 1), ($"{name} 2", 1)], Sounds(file));
        // The first bank is the usual one, which the opened song does not show as a change.
        Assert.Equal([(2, 1)], Changes(ScoreReader.Load(file), AutomationType.Bank));
    }
}
