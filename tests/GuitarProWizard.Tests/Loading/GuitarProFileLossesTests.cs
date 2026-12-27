using System.IO.Compression;
using System.Xml.Linq;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>The look through an old .gp file before it is saved over: it names only what is really there and a save cannot keep.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class GuitarProFileLossesTests : IDisposable
{
    private readonly TempFolder folder = new("losses");

    public void Dispose() => folder.Dispose();

    private string SentenceFor(string elements, params string[] settings) =>
        GuitarProFileLosses.Sentence(GuitarProFiles.Write(folder, $"{Guid.NewGuid():N}.gp", elements, settings));

    private static string Track(string content) => $"<Tracks><Track id=\"0\">{content}</Track></Tracks>";

    private static string Automation(int type, int bar, string position = "0") =>
        $"<Automations><Automation><Type>DSPParam_{type}</Type><Bar>{bar}</Bar><Position>{position}</Position><Value>0.5</Value></Automation></Automations>";

    [Fact]
    public void SoundsEffectsVolumeChangesAndPageSettings_AreNamed()
    {
        string track = Track("<AudioEngineState>RSE</AudioEngineState><RSE><EffectChain><Effect id=\"A\" /></EffectChain></RSE>" + Automation(12, 5));

        string sentence = SentenceFor(track, "PageSetup/pageOrientation");

        Assert.Equal("Guitar Pro's own sounds, effects, volume changes and page settings in this file cannot be kept.", sentence);
    }

    [Theory]
    [InlineData(12, 0, "0", "")]
    [InlineData(12, 0, "0.5", "Volume changes in this file cannot be kept.")]
    [InlineData(11, 2, "0", "Pan changes in this file cannot be kept.")]
    public void VolumeAndPan_CountOnlyAfterTheStart(int type, int bar, string position, string expected)
    {
        Assert.Equal(expected, SentenceFor(Track(Automation(type, bar, position))));
    }

    private const string PartlyTapped = "Tapping on only some notes of a chord (the whole chord becomes tapped) in this file cannot be kept.";

    [Theory]
    [InlineData(true, false, PartlyTapped)]
    [InlineData(false, true, PartlyTapped)]
    [InlineData(true, true, "")]
    [InlineData(false, false, "")]
    public void AChordWithOnlySomeNotesTapped_IsNamed(bool isFirstTapped, bool isSecondTapped, string expected)
    {
        static string Note(int id, bool isTapped) =>
            $"<Note id=\"{id}\"><Properties>{(isTapped ? "<Property name=\"Tapped\"><Enable /></Property>" : "")}</Properties></Note>";

        string chord = "<Beats><Beat id=\"0\"><Notes>0 1</Notes></Beat></Beats>";

        Assert.Equal(expected, SentenceFor($"{chord}<Notes>{Note(0, isFirstTapped)}{Note(1, isSecondTapped)}</Notes>"));
    }

    [Theory]
    [InlineData("false", "The switched-off audio track in this file cannot be kept.")]
    [InlineData("true", "")]
    public void AnAudioTrack_IsNamedWhenItIsSwitchedOff(string enabled, string expected)
    {
        Assert.Equal(expected, SentenceFor($"<BackingTrack><Enabled>{enabled}</Enabled></BackingTrack>"));
    }

    private const string NotStored = "The song's audio track in this file cannot be kept.";
    private const string SoundReset = "The audio track's pitch change and volume in this file cannot be kept.";
    private const string StandardStrip = "0.5 0.5 0.5 0.5 0.5 0.5 0.5 0.5 0.5 0.0 0.5 0.5 0.800000 0.5 0.5 0.5";

    private static string AudioTrack(string source, string semitones = "0", string cents = "0", string strip = StandardStrip) =>
        $"<BackingTrack><Enabled>true</Enabled><Source>{source}</Source><AssetId>0</AssetId><ChannelStrip><Parameters>{strip}</Parameters></ChannelStrip>" +
        $"<Semitones>{semitones}</Semitones><Cents>{cents}</Cents></BackingTrack>";

    private string SentenceWithStoredAudio(string elements)
    {
        string path = GuitarProFiles.Write(folder, $"{Guid.NewGuid():N}.gp", elements);
        using (var zip = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Update))
        {
            using var entry = zip.CreateEntry("Content/Assets/band.ogg").Open();
            entry.Write("sound"u8);
        }

        return GuitarProFileLosses.Sentence(path);
    }

    [Theory]
    [InlineData("YouTube")]
    [InlineData("Local")]
    public void AnAudioTrackThatIsNotInTheFile_IsNamed(string source)
    {
        Assert.Equal(NotStored, SentenceFor(AudioTrack(source)));
    }

    [Theory]
    [InlineData("0", "0", StandardStrip, "")]
    [InlineData("2", "0", StandardStrip, SoundReset)]
    [InlineData("0", "-15", StandardStrip, SoundReset)]
    [InlineData("0", "0", "0.5 0.5 0.5 0.5 0.5 0.5 0.5 0.5 0.5 0.0 0.5 0.5 0.6 0.5 0.5 0.5", SoundReset)]
    public void AStoredAudioTrack_IsNamedWhenItsPitchOrVolumeIsNotTheStandard(string semitones, string cents, string strip, string expected)
    {
        Assert.Equal(expected, SentenceWithStoredAudio(AudioTrack("Local", semitones, cents, strip)));
    }

    [Fact]
    public void TheAudioTrackOfAFileScoreShaperWrote_IsKept()
    {
        var score = TestSongs.FromBarFrets(0);
        score.BackingTrack = new AlphaTab.Model.BackingTrack { RawAudioFile = new AlphaTab.Core.EcmaScript.Uint8Array(new byte[] { 1, 2, 3 }) };
        string path = Path.Combine(folder.Path, "audio.gp");
        File.WriteAllBytes(path, GuitarProWriter.ToBytes(score));

        Assert.Equal("", GuitarProFileLosses.Sentence(path));
        Assert.NotNull(ScoreReader.LoadFile(path).BackingTrack?.RawAudioFile);
    }

    [Theory]
    [InlineData(2, "000111", "The partial capo in this file cannot be kept.")]
    [InlineData(2, "000000", "")]
    [InlineData(0, "000111", "")]
    public void APartialCapo_NeedsAFretAndAString(int fret, string strings, string expected)
    {
        string staff = $"<Staves><Staff><Properties><Property name=\"PartialCapoFret\"><Fret>{fret}</Fret></Property>" +
            $"<Property name=\"PartialCapoStringFlags\"><Bitset>{strings}</Bitset></Property></Properties></Staff></Staves>";

        Assert.Equal(expected, SentenceFor(Track(staff)));
    }

    /// <summary>Two bars of two beats each; the note of beat 1 carries the mark and the note of the target beat is on the same string.</summary>
    private static string TwoBars(string mark, int targetBeat)
    {
        string OnString(string id, string extra) => $"<Note id=\"{id}\"><Properties><Property name=\"String\"><String>2</String></Property>{extra}</Properties></Note>";
        string Beat(int id) => id == 1 || id == targetBeat ? $"<Beat id=\"{id}\"><Notes>{id}</Notes></Beat>" : $"<Beat id=\"{id}\" />";
        return "<MasterBars><MasterBar><Bars>0</Bars></MasterBar><MasterBar><Bars>1</Bars></MasterBar></MasterBars>" +
            "<Bars><Bar id=\"0\"><Voices>0 -1 -1 -1</Voices></Bar><Bar id=\"1\"><Voices>1 -1 -1 -1</Voices></Bar></Bars>" +
            "<Voices><Voice id=\"0\"><Beats>0 1</Beats></Voice><Voice id=\"1\"><Beats>2 3</Beats></Voice></Voices>" +
            $"<Beats>{Beat(0)}{Beat(1)}{Beat(2)}{Beat(3)}</Beats><Notes>{OnString("1", mark)}{OnString($"{targetBeat}", "")}</Notes>";
    }

    [Theory]
    [InlineData("<Property name=\"HopoOrigin\"><Enable /></Property>", 3, true)]
    [InlineData("<Property name=\"HopoOrigin\"><Enable /></Property>", 2, false)]
    [InlineData("<Property name=\"Slide\"><Flags>1</Flags></Property>", 3, true)]
    [InlineData("<Property name=\"Slide\"><Flags>2</Flags></Property>", 2, false)]
    [InlineData("<Property name=\"Slide\"><Flags>4</Flags></Property>", 3, false)]
    public void ASlideOrHammerOn_IsNamedWithItsBar_WhenItsNoteComesAfterTheFirstBeatOfTheNextBar(string mark, int targetBeat, bool isLost)
    {
        string expected = isLost ? "Slides, hammer-ons or pull-offs to a later note (bar 1) in this file cannot be kept." : "";

        Assert.Equal(expected, SentenceFor(TwoBars(mark, targetBeat)));
    }

    [Fact]
    public void AFileScoreShaperWrote_GivesNoSentence()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" :4 5.3{h} 7.3 5.3{sl} 7.3 | 3.6 3.6 3.6 3.6 |");
        string path = Path.Combine(folder.Path, "own.gp");
        File.WriteAllBytes(path, GuitarProWriter.ToBytes(score));

        Assert.Equal("", GuitarProFileLosses.Sentence(path));
    }

    [Fact]
    public void ADamagedFile_GivesWhatWasFoundUpToThere()
    {
        string damaged = Track("<AudioEngineState>RSE</AudioEngineState>") + "<Beats><Beat><FreeText>\u0011</FreeText></Beat></Beats>";

        Assert.Equal("Guitar Pro's own sounds in this file cannot be kept.", SentenceFor(damaged));
    }

    [Fact]
    public void AFileThatCannotBeRead_GivesNoSentence()
    {
        string notAZip = Path.Combine(folder.Path, "text.gp");
        File.WriteAllText(notAZip, "old song");
        string locked = GuitarProFiles.Write(folder, "locked.gp", GuitarProFiles.RealisticSound);
        using var hold = new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        Assert.Equal("", GuitarProFileLosses.Sentence(notAZip));
        Assert.Equal("", GuitarProFileLosses.Sentence(locked));
        Assert.Equal("", GuitarProFileLosses.Sentence(Path.Combine(folder.Path, "missing.gp")));
    }

    /// <summary>A song as alphaTab writes it, with these values for the partial capo of its first track.</summary>
    private static byte[] SongWithPartialCapo(int fret, string strings)
    {
        var song = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Guitar 1\" \\capo 2 :1 0.1 | \\track \"Guitar 2\" :1 0.1 |");
        using var stream = new MemoryStream();
        stream.Write(TestSongs.ToGuitarProBytes(song));
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("Content/score.gpif")!;
            XDocument score;
            using (var old = entry.Open())
            {
                score = XDocument.Load(old);
            }

            var properties = score.Descendants("Track").First().Descendants("Property").ToList();
            properties.Single(property => (string?)property.Attribute("name") == "PartialCapoFret").Element("Fret")!.SetValue(fret);
            properties.Single(property => (string?)property.Attribute("name") == "PartialCapoStringFlags").Element("Bitset")!.SetValue(strings);
            entry.Delete();
            using var written = zip.CreateEntry("Content/score.gpif").Open();
            score.Save(written);
        }

        return stream.ToArray();
    }

    [Theory]
    [InlineData(2, "000111", 1)]
    [InlineData(2, "000000", 0)]
    [InlineData(0, "000111", 0)]
    public void OpeningASong_WarnsOfAPartialCapo_OncePerTrack(int fret, string strings, int expected)
    {
        var warnings = new List<string>();

        SongProcessor.ReadScore(SongWithPartialCapo(fret, strings), warnings, out _);

        string sentence = "Guitar 1: the partial capo is not supported, so some strings sound lower than in Guitar Pro.";
        Assert.Equal(expected, warnings.Count(warning => warning == sentence));
        Assert.Equal(expected, warnings.Count(warning => warning.Contains("partial capo", StringComparison.Ordinal)));
    }
}
