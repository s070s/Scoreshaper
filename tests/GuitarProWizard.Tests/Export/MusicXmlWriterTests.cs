using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Export;

/// <summary>
/// The MusicXML writer. Every song is written, read again with alphaTab's own MusicXML reader (the one the app opens .musicxml files with) and compared note by note: bar, place,
/// length, dots, tuplet, pitch, string, fret and tie. The only losses allowed are the ones alphaTab's reader makes itself: a hammer-on or pull-off is read as a mark on both its notes, a bend is read with evenly spaced points, and a slide into or out of a single note is not written (it is named in the notice). The tests below leave out exactly these.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlWriterTests : IDisposable
{
    private const string Header = "\\title \"M\" . ";

    private readonly TempFolder temp = new("musicxml");

    public void Dispose() => temp.Dispose();

    private static Score Song(string bars) => TestSongs.FromAlphaTex(Header + bars);

    private static MusicXmlResult Written(Score score) => MusicXmlWriter.Write(score);

    private static Score ThroughMusicXml(Score score) => ScoreReader.Load(Written(score).Bytes);

    private static XDocument Xml(Score score)
    {
        using var stream = new MemoryStream(Written(score).Bytes);
        return XDocument.Load(stream);
    }

    private static string Text(Score score) => Encoding.UTF8.GetString(Written(score).Bytes);

    /// <summary>Every beat that is not empty space: track, staff, bar, voice, place and length in ticks, kind, dots, tuplet, and each note with its sound, string, fret and tie.</summary>
    private static List<string> Beats(Score score)
    {
        var lines = new List<string>();
        foreach (var track in score.Tracks)
        {
            foreach (var staff in track.Staves)
            {
                foreach (var beat in staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Where(beat => !beat.IsEmpty))
                {
                    lines.Add(Describe(beat));
                }
            }
        }

        return lines;
    }

    private static string Describe(Beat beat)
    {
        var bar = beat.Voice.Bar;
        string place = $"t{bar.Staff.Track.Index}s{bar.Staff.Index} bar{bar.Index} v{beat.Voice.Index} @{Math.Round(beat.DisplayStart)}+{Math.Round(beat.DisplayDuration)}";
        string shape = $"{(int)beat.Duration}{new string('.', (int)beat.Dots)}{(beat.HasTuplet ? $" {beat.TupletNumerator}:{beat.TupletDenominator}" : "")}";
        string notes = beat.Notes.Count == 0 ? "rest" : string.Join(" ", beat.Notes.Select(DescribeNote).Order());
        return $"{place} {shape} [{notes}]";
    }

    private static string DescribeNote(Note note)
    {
        string sound = note.IsPercussion ? $"drum{MusicReader.SoundingPitch(note)}" : $"{(int)note.RealValue}";
        string strings = note.IsStringed ? $"s{(int)note.String}f{(int)note.Fret}" : "";
        return $"{sound}{strings}{(note.IsTieDestination ? "~" : "")}";
    }

    private static List<string> WithoutStarts(List<string> beats) => beats.Select(beat => System.Text.RegularExpressions.Regex.Replace(beat, @"@\d+\+", "@")).ToList();

    private static int StartOf(string beat) => int.Parse(System.Text.RegularExpressions.Regex.Match(beat, @"@(\d+)\+").Groups[1].Value, CultureInfo.InvariantCulture);

    private static void AssertSameNotes(Score score)
    {
        var read = ThroughMusicXml(score);

        Assert.Equal(Beats(score), Beats(read));
        Assert.Equal(score.MasterBars.Count, read.MasterBars.Count);
        Assert.Equal(score.Tracks.Count, read.Tracks.Count);
    }

    // ----- Staves and voices -----

    [Fact]
    public void APianoWithTwoStaves_WrittenReadAndWrittenAgain_HasTheSameNotesOnBothStaves()
    {
        var score = ScoreReader.Load(MusicXmlSongs.Piano());

        var read = ThroughMusicXml(score);

        Assert.Equal(8, read.Tracks[0].Staves[1].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Sum(beat => beat.Notes.Count));
        AssertSameNotes(score);
        AssertSameNotes(read);
    }

    [Fact]
    public void NotesInAFifthVoice_AreCountedInTheNotice()
    {
        var score = ScoreReader.Load(MusicXmlSongs.FiveVoices());

        var notices = Written(score).Notices;

        Assert.Contains("note in voice 5 or higher (2)", Assert.Single(notices));
    }

    [Theory]
    [InlineData(0, "Piano")]
    [InlineData(53, "Lead Vocals")]
    public void ATrackNotPlayedOnStrings_WithSixStrings_IsWrittenAsNotes(int program, string name)
    {
        var score = Song($"\\track \"{name}\" \\instrument {program} \\tuning E4 B3 G3 D3 A2 E2 :4 0.6 2.5 3.4 0.1 |");

        var xml = Xml(score);

        Assert.DoesNotContain(xml.Descendants("sign"), sign => sign.Value == "TAB");
        Assert.Empty(xml.Descendants("staff-lines"));
        Assert.Empty(xml.Descendants("string"));
        Assert.Empty(xml.Descendants("fret"));
        Assert.Equal(TrackSongs.SortedPitches(score.Tracks[0]), TrackSongs.SortedPitches(ThroughMusicXml(score).Tracks[0]));
    }

    [Theory]
    [InlineData(25, "Guitar", "E4 B3 G3 D3 A2 E2")]
    [InlineData(33, "Bass", "G2 D2 A1 E1")]
    [InlineData(105, "Banjo", "D4 B3 G3 D3 G4")]
    public void AGuitarABassAndABanjo_KeepTheTab(int program, string name, string tuning)
    {
        var score = Song($"\\track \"{name}\" \\instrument {program} \\tuning {tuning} :4 0.1 2.1 3.1 0.1 |");

        var xml = Xml(score);

        Assert.Equal("TAB", Assert.Single(xml.Descendants("sign")).Value);
        Assert.Equal(4, xml.Descendants("fret").Count());
    }

    // ----- The file -----

    [Fact]
    public void File_IsWellFormed_HasTheHeaderAndTheDocType_AndOnePartForEachTrack()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"Lead\" :4 0.6 2.6 3.6 0.6 | 5.6 5.6 5.6 5.6 | \\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 r r | 5.4 5.4 5.4 5.4 |");

        string text = Text(score);
        var root = Xml(score).Root!;

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"no\"?>", text);
        Assert.Contains("<!DOCTYPE score-partwise PUBLIC \"-//Recordare//DTD MusicXML 4.0 Partwise//EN\" \"http://www.musicxml.org/dtds/partwise.dtd\">", text);
        Assert.Equal("score-partwise", root.Name.LocalName);
        Assert.Equal("4.0", root.Attribute("version")!.Value);
        Assert.Equal("M", root.Element("work")!.Element("work-title")!.Value);
        Assert.Equal(["Lead", "Bass"], root.Element("part-list")!.Elements("score-part").Select(part => part.Element("part-name")!.Value));
        Assert.Equal(["P1", "P2"], root.Elements("part").Select(part => part.Attribute("id")!.Value));
        Assert.All(root.Elements("part"), part => Assert.Equal(2, part.Elements("measure").Count()));
        Assert.NotEqual(0xEF, Written(score).Bytes[0]);
    }

    [Fact]
    public void Part_StartsWithDivisionsKeyTimeClefAndTheTuning_InTheOrderTheFormatAsks()
    {
        var score = Song("\\tuning D4 A3 F3 C3 G2 D2 \\capo 2 \\ts 3 4 :4 0.6 3.5 5.4 |");

        var attributes = Xml(score).Root!.Element("part")!.Element("measure")!.Element("attributes")!;

        Assert.Equal(["divisions", "key", "time", "clef", "staff-details"], attributes.Elements().Select(element => element.Name.LocalName));
        Assert.Equal("3", attributes.Element("time")!.Element("beats")!.Value);
        Assert.Equal("4", attributes.Element("time")!.Element("beat-type")!.Value);
        Assert.Equal("TAB", attributes.Element("clef")!.Element("sign")!.Value);
        var details = attributes.Element("staff-details")!;
        Assert.Equal("6", details.Element("staff-lines")!.Value);
        Assert.Equal("2", details.Element("capo")!.Value);
        // Line 1 is the lowest string.
        Assert.Equal(["D2", "G2", "C3", "F3", "A3", "D4"], details.Elements("staff-tuning").Select(line => line.Element("tuning-step")!.Value + line.Element("tuning-octave")!.Value));
    }

    [Fact]
    public void Write_ASongWithoutTracks_Throws()
    {
        Assert.Throws<ArgumentException>(() => MusicXmlWriter.Write(new Score()));
    }

    [Fact]
    public void Compressed_IsAZipWithTheContainerAndTheSong_AndReadsBackTheSame()
    {
        var score = Song(":4 0.6 2.6 3.6 0.6 | :8 5.6 7.6 8.6 7.6 5.6 7.6 8.6 10.6 |");

        byte[] mxl = MusicXmlWriter.ToCompressedBytes(Written(score).Bytes);

        using var archive = new ZipArchive(new MemoryStream(mxl));
        Assert.Equal(["META-INF/container.xml", "score.musicxml"], archive.Entries.Select(entry => entry.FullName));
        using var container = archive.GetEntry("META-INF/container.xml")!.Open();
        var rootfile = XDocument.Load(container).Root!.Element("rootfiles")!.Element("rootfile")!;
        Assert.Equal("score.musicxml", rootfile.Attribute("full-path")!.Value);
        Assert.Equal(Beats(score), Beats(ScoreReader.Load(mxl)));
    }

    [Fact]
    public void Text_LettersXmlCannotHold_AreTakenOut_AndANameKeepsItsOtherLetters()
    {
        var score = Song("\\track \"Lead\" :4 0.6 2.6 3.6 0.6 |");
        score.Tracks[0].Name = "Le\u0001ad \u00e9 \U0001F3B8";

        var names = Xml(score).Root!.Element("part-list")!.Elements("score-part").Select(part => part.Element("part-name")!.Value);

        Assert.Equal(["Lead \u00e9 \U0001F3B8"], names);
    }

    // ----- Notes, rests, rhythm -----

    [Fact]
    public void RoundTrip_NotesChordsRestsAndEveryLength_AreTheSameNoteByNote()
    {
        AssertSameNotes(Song(":4 (3.5 2.4 0.3) 5.6 :8 7.6 12.6 :4 (5.1 3.2) | :2 5.6 :4 7.6 :8 8.6 9.6 | :1 0.6 | :4 r 5.6.4 {d} 7.6.8 3.6.2 | :16 3.6 5.6 7.6 8.6 :32 3.6 5.6 7.6 8.6 :16 r 0.1 0.1 0.1 :8 r r |"));
    }

    [Fact]
    public void RoundTrip_DoubleDottedNotes_AndAWholeRestInThreeFourTime()
    {
        AssertSameNotes(Song("\\ts 3 4 :4 5.6 {dd} :8 7.6 | r.1 |"));
    }

    [Fact]
    public void RoundTrip_Tuplets_StayExactInPlaceAndLength()
    {
        AssertSameNotes(Song(":8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} :4 8.6 | :16 3.6 {tu 5} 5.6 {tu 5} 7.6 {tu 5} 8.6 {tu 5} 10.6 {tu 5} :4 8.6 {tu 3} 7.6 {tu 3} 5.6 {tu 3} :8 3.6 3.6 |"));
    }

    [Fact]
    public void RoundTrip_ATripletAndASeptuplet_AndAQuintuplet_InOnePartAreExactToo()
    {
        var score = Song(":8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} :4 8.6 {tu 3} 7.6 {tu 3} 5.6 {tu 3} | :16 3.6 {tu 7} 5.6 {tu 7} 7.6 {tu 7} 8.6 {tu 7} 10.6 {tu 7} 12.6 {tu 7} 13.6 {tu 7} :4 5.6 5.6 5.6 | :16 3.6 {tu 5} 5.6 {tu 5} 7.6 {tu 5} 8.6 {tu 5} 10.6 {tu 5} :4 8.6 5.6 5.6 |");

        // alphaTab itself counts a septuplet sixteenth as 137 ticks (seven of them are a tick short of a bar), the file holds the exact 137 1/7 and alphaTab reads it
        // back rounded up, so the starts of the later notes of a septuplet may differ by one tick; everything else must be the same.
        var read = ThroughMusicXml(score);
        Assert.Equal(WithoutStarts(Beats(score)), WithoutStarts(Beats(read)));
        Assert.True(Beats(score).Select(StartOf).Zip(Beats(read).Select(StartOf), (before, after) => Math.Abs(before - after)).Max() <= 2);
        Assert.Equal(["105"], Xml(score).Descendants("divisions").Select(element => element.Value));
    }

    [Fact]
    public void Divisions_AreAsSmallAsTheLengthsAllow()
    {
        Assert.Equal("1", Xml(Song(":4 0.6 2.6 3.6 0.6 | :2 5.6 5.6 |")).Descendants("divisions").Single().Value);
        Assert.Equal("2", Xml(Song(":8 0.6 2.6 3.6 0.6 :4 0.6 0.6 |")).Descendants("divisions").Single().Value);
        Assert.Equal("3", Xml(Song(":8 3.6 {tu 3} 5.6 {tu 3} 7.6 {tu 3} :4 8.6 5.6 5.6 |")).Descendants("divisions").Single().Value);
    }

    [Fact]
    public void RoundTrip_EmptySpaceInTheMiddleOfABar_KeepsTheNotesAfterItInPlace()
    {
        var score = Song(":4 0.6 2.6 3.6 0.6 | :4 5.6 5.6 5.6 5.6 |");
        var beats = score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats;
        beats[1].Notes.Clear();
        beats[1].IsEmpty = true;
        beats[2].Notes.Clear();
        beats[2].IsEmpty = true;

        var read = ThroughMusicXml(score);

        Assert.Equal(Beats(score), Beats(read));
        Assert.Contains("<forward>", Text(score));
    }

    [Fact]
    public void RoundTrip_TwoVoices_AreWrittenOneAfterTheOtherWithABackup()
    {
        var score = Song("\\voice :4 0.6 2.6 3.6 0.6 \\voice :2 5.1 7.1 |");

        string text = Text(score);

        Assert.Contains("<backup>", text);
        Assert.Equal(Beats(score), Beats(ThroughMusicXml(score)));
        Assert.Equal(["1", "2"], Xml(score).Descendants("voice").Select(element => element.Value).Distinct());
    }

    [Fact]
    public void RoundTrip_Ties_AcrossBarsAndInsideABar_AreTheSame()
    {
        var score = Song(":2 5.6 :4 7.6 -.6 | :1 -.6 | :4 3.6 -.6 :2 3.6 | :4 (3.6 5.5) (-.6 5.5) r r |");

        AssertSameNotes(score);
        Assert.Contains("<tie type=\"stop\"", Text(score));
        Assert.Contains("<tied type=\"start\"", Text(score));
    }

    /// <summary>What the MIDI file sounds: each note with its pitch, its start and its length, so a tie joined to the wrong note shows.</summary>
    private static List<(int Pitch, long Start, long Length)> Sounds(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Select(note => ((int)note.NoteNumber, note.Time, note.Length)).Order()];

    /// <summary>The song has the same notes, strings, frets and lengths after the MusicXML file, and still after a save as .gp.</summary>
    private static void AssertSameHeldNotes(Score score, Score read)
    {
        foreach (var reopened in new[] { read, TestSongs.RoundTrip(read) })
        {
            Assert.Equal(Beats(score), Beats(reopened));
            Assert.Equal(Sounds(score), Sounds(reopened));
        }
    }

    [Theory]
    [InlineData(":4 (0.1 5.2) (-.1 -.2) :2 (-.1 -.2) |")]
    [InlineData("r :2 (0.1 5.2) :4 (-.1 -.2) | :4 (-.1 -.2) (-.1 -.2) r r |")]
    [InlineData("\\voice :4 0.1 -.1 -.1 r \\voice :4 5.2 -.2 -.2 r")]
    public void RoundTrip_TwoHeldNotesOfTheSamePitch_KeepTheirStringsFretsAndLengths(string bars)
    {
        var score = Song(bars);

        AssertSameHeldNotes(score, ThroughMusicXml(score));
    }

    [Fact]
    public void RoundTrip_ATieFromOneVoiceToAnother_Stays()
    {
        static string Quarter(int voice, string content) => $"<note>{content}<duration>1</duration><voice>{voice}</voice><type>quarter</type></note>";
        static string Held(string type) => $"<pitch><step>C</step><octave>4</octave></pitch><tie type=\"{type}\"/>";
        static string Marked(string type) => $"<notations><tied type=\"{type}\"/></notations>";
        const string attributes = "<attributes><divisions>1</divisions><time><beats>2</beats><beat-type>4</beat-type></time></attributes>";
        string first = $"<note>{Held("start")}<duration>1</duration><voice>1</voice><type>quarter</type>{Marked("start")}</note>" + Quarter(1, "<rest/>");
        string second = Quarter(2, "<rest/>") + $"<note>{Held("stop")}<duration>1</duration><voice>2</voice><type>quarter</type>{Marked("stop")}</note>";
        var score = ScoreReader.Load(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            "<part-list><score-part id=\"P1\"><part-name>Flute</part-name></score-part></part-list><part id=\"P1\">" +
            $"<measure number=\"1\">{attributes}{first}<backup><duration>2</duration></backup>{second}</measure></part></score-partwise>"));
        var sound = Assert.Single(Sounds(score));

        var read = ThroughMusicXml(score);

        // Only as far as MusicXML: a .gp file does not say which voice a held note comes from.
        Assert.Equal(2 * 960, sound.Length);
        Assert.Equal(Beats(score), Beats(read));
        Assert.Equal(Sounds(score), Sounds(read));
    }

    [Fact]
    public void RoundTrip_APianoWithHeldNotesOnBothStaves_IsUnchanged()
    {
        static string Half(string step, int octave, int voice, int staff, string tie) =>
            $"<note><pitch><step>{step}</step><octave>{octave}</octave></pitch><duration>2</duration><voice>{voice}</voice><type>half</type>" +
            $"<staff>{staff}</staff><notations><tied type=\"{tie}\"/></notations></note>";
        const string attributes = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><staves>2</staves>" +
            "<clef number=\"1\"><sign>G</sign><line>2</line></clef><clef number=\"2\"><sign>F</sign><line>4</line></clef></attributes>";
        string bar = Half("C", 4, 1, 1, "start") + Half("C", 4, 1, 1, "stop") + "<backup><duration>4</duration></backup>" +
            Half("C", 3, 5, 2, "start") + Half("C", 3, 5, 2, "stop");
        var score = ScoreReader.Load(Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            "<part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list><part id=\"P1\">" +
            $"<measure number=\"1\">{attributes}{bar}</measure></part></score-partwise>"));

        var read = ThroughMusicXml(score);

        Assert.Equal([3840L, 3840L], Sounds(score).Select(sound => sound.Length));
        AssertSameHeldNotes(score, read);
    }

    [Fact]
    public void Ties_ATiedNoteWithAnotherFret_IsWrittenAtThePitchOfTheNoteItIsTiedFrom()
    {
        var score = Song(":4 5.6 -.6 3.6 3.6 |");
        var tied = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];
        tied.Fret = 7;

        var read = ThroughMusicXml(score);

        var first = read.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        var second = read.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];
        Assert.True(second.IsTieDestination);
        Assert.Equal((int)first.RealValue, (int)second.RealValue);
        Assert.Equal(45, (int)second.RealValue);
    }

    // ----- The length of a measure -----

    private static List<XElement> Measures(XDocument document, int part) => [.. document.Root!.Elements("part").ElementAt(part).Elements("measure")];

    private static double DivisionsOf(XDocument document, int part) =>
        double.Parse(Measures(document, part)[0].Element("attributes")!.Element("divisions")!.Value, CultureInfo.InvariantCulture);

    private static double UnitsOf(XElement element) => double.Parse(element.Element("duration")!.Value, CultureInfo.InvariantCulture);

    /// <summary>In quarter notes: the furthest place the measure reaches, and the place where the voice written last ends.</summary>
    private static (double Furthest, double End) LengthOf(XDocument document, int part, int measure)
    {
        double place = 0;
        double furthest = 0;
        foreach (var element in Measures(document, part)[measure].Elements().Where(element => element.Element("duration") is not null))
        {
            if (element.Name.LocalName == "backup")
            {
                place -= UnitsOf(element);
            }
            else if (element.Element("chord") is null)
            {
                place += UnitsOf(element);
            }

            furthest = Math.Max(furthest, place);
        }

        return (furthest / DivisionsOf(document, part), place / DivisionsOf(document, part));
    }

    private static List<string> Sounding(Score score) => Beats(score).Where(beat => !beat.EndsWith("[rest]", StringComparison.Ordinal)).ToList();

    [Fact]
    public void Measure_ARestTooManyInOneTrack_IsLeftOut()
    {
        var score = Song("\\track \"A\" :4 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 | \\track \"B\" :4 0.6 0.6 0.6 0.6 r | 0.6 0.6 0.6 0.6 |");

        var document = Xml(score);

        Assert.Equal((4, 4), LengthOf(document, 1, 0));
        Assert.DoesNotContain(Written(score).Notices, notice => notice.Contains("more music", StringComparison.Ordinal));
        Assert.Equal(Sounding(score), Sounding(ThroughMusicXml(score)));
    }

    [Fact]
    public void Measure_ARestThatCrossesTheEnd_IsWrittenUpToTheEnd()
    {
        var document = Xml(Song(":4 0.6 0.6 0.6 :2 r |"));

        Assert.Equal((4, 4), LengthOf(document, 0, 0));
        Assert.Equal("quarter", Measures(document, 0)[0].Elements("note").Last().Element("type")!.Value);
    }

    [Fact]
    public void Measure_RestsBeforeALaterNote_Stay_AndTheBarIsNamed()
    {
        var score = Song(":4 0.6 0.6 0.6 0.6 r r 5.6 | 0.6 0.6 0.6 0.6 |");

        Assert.Equal((7, 7), LengthOf(Xml(score), 0, 0));
        Assert.Contains("Bar 1 holds more music than its time signature, so other programs may show it longer.", Written(score).Notices);
    }

    [Fact]
    public void Measure_TwoLongBars_AreNamedInOneSentence()
    {
        var score = Song(":4 0.6 0.6 0.6 0.6 0.6 | 0.6 0.6 0.6 0.6 0.6 |");

        Assert.Contains("Bars 1 and 2 hold more music than their time signature, so other programs may show them longer.", Written(score).Notices);
    }

    [Fact]
    public void Measure_ARestWithFortyTicksLeft_IsEmptyTime()
    {
        var score = Song(":2 0.6 :4 0.6 :8 0.6 :16 0.6 :32 0.6 :64 0.6 {tu 3} 0.6 {tu 3} :4 r |");

        var document = Xml(score);

        var last = Measures(document, 0)[0].Elements().Last();
        Assert.Equal("forward", last.Name.LocalName);
        Assert.Equal(40, UnitsOf(last) * 960 / DivisionsOf(document, 0));
        Assert.DoesNotContain(Measures(document, 0)[0].Elements("note"), note => note.Element("rest") is not null);
    }

    [Theory]
    [InlineData("\\ts 5 16 :16 0.6 0.6 0.6 0.6 |")]
    [InlineData("\\ts 5 16 :4 0.6 |")]
    public void Measure_AFiveSixteenthBarWithFourSixteenths_GetsOneSixteenthOfEmptyTime(string bars)
    {
        var document = Xml(Song(bars));

        var last = Measures(document, 0)[0].Elements().Last();
        Assert.Equal("forward", last.Name.LocalName);
        Assert.Equal(240, UnitsOf(last) * 960 / DivisionsOf(document, 0));
    }

    [Fact]
    public void Measure_TheSecondVoiceShorter_IsFilledUpToTheEnd()
    {
        var score = Song("\\voice :4 0.6 0.6 0.6 0.6 \\voice :4 5.1 5.1");

        Assert.Equal((4, 4), LengthOf(Xml(score), 0, 0));
        Assert.Equal(Beats(score), Beats(ThroughMusicXml(score)));
    }

    [Fact]
    public void Measure_ABarWithoutAnything_IsOneStretchOfEmptyTime()
    {
        var score = Song(":4 0.6 0.6 0.6 0.6 | r.1 |");
        var bar = score.Tracks[0].Staves[0].Bars[1];
        bar.Voices[0].Beats[0].IsEmpty = true;
        BarRules.Finish([bar]);

        var document = Xml(score);

        Assert.Equal((4, 4), LengthOf(document, 0, 1));
        Assert.Equal("forward", Assert.Single(Measures(document, 0)[1].Elements()).Name.LocalName);
        var read = ThroughMusicXml(score);
        Assert.Equal(2, read.MasterBars.Count);
        Assert.Equal(Beats(score), Beats(read));
    }

    [Fact]
    public void Measure_APickup_IsNotFilled()
    {
        var document = Xml(Song("\\ac :4 0.6 | 0.6 0.6 0.6 0.6 |"));

        Assert.Empty(Measures(document, 0)[0].Elements("forward"));
    }

    [Fact]
    public void Measure_TheBarLineOfAnEnding_StaysAfterTheEmptyTime()
    {
        var document = Xml(Song(". \\ro :4 0.6 0.6 0.6 0.6 | \\ae 1 \\rc 2 :4 0.6 0.6 |"));

        var elements = Measures(document, 0)[1].Elements().ToList();
        Assert.Equal("barline", elements[^1].Name.LocalName);
        Assert.Equal("forward", elements[^2].Name.LocalName);
    }

    // ----- Key, time, tempo, repeats -----

    [Fact]
    public void RoundTrip_TimeSignaturesAndKeys_ChangeInTheMiddle()
    {
        var score = Song("\\ts 3 4 \\ks Bb :4 0.6 2.6 3.6 | \\ts 6 8 \\ks A :8 5.6 5.6 5.6 5.6 5.6 5.6 | \\ts 4 4 \\ks C :4 0.6 0.6 0.6 0.6 |");

        var read = ThroughMusicXml(score);

        Assert.Equal([(3, 4), (6, 8), (4, 4)], read.MasterBars.Select(bar => ((int)bar.TimeSignatureNumerator, (int)bar.TimeSignatureDenominator)));
        Assert.Equal(score.MasterBars.Select(bar => ((int)bar.KeySignature, bar.KeySignatureType)), read.MasterBars.Select(bar => ((int)bar.KeySignature, bar.KeySignatureType)));
        Assert.Equal([-2, 3, 0], score.MasterBars.Select(bar => (int)bar.KeySignature));
        Assert.Equal(Beats(score), Beats(read));
        Assert.Equal(1, Xml(score).Root!.Element("part")!.Elements("measure").Count(measure => measure.Element("attributes")?.Element("key") is not null && measure.Attribute("number")!.Value == "2"));
    }

    [Fact]
    public void RoundTrip_TempoAtTheStart_AndAChangeInTheMiddleOfABar()
    {
        var score = Song("\\tempo 96 :4 0.6 2.6 {tempo 140} 3.6 0.6 | :4 5.6 5.6 5.6 5.6 |");
        var written = score.MasterBars[0].TempoAutomations.Select(automation => (automation.RatioPosition, automation.Value)).ToList();

        var read = ThroughMusicXml(score);

        Assert.Equal(2, written.Count);
        Assert.Equal(written, read.MasterBars[0].TempoAutomations.Select(automation => (automation.RatioPosition, automation.Value)));
        Assert.Equal(96, read.Tempo);
        Assert.Equal(2, Xml(score).Descendants("sound").Count());
    }

    [Fact]
    public void RoundTrip_RepeatSignsAndEndings_AreTheSame()
    {
        var score = Song(". :1 0.6 | \\ro 2.6 | \\ae 1 3.6 | \\ae 2 \\rc 3 5.6 | \\ae 3 7.6 | 8.6 |");

        var read = ThroughMusicXml(score);

        Assert.Equal(score.MasterBars.Select(bar => bar.IsRepeatStart), read.MasterBars.Select(bar => bar.IsRepeatStart));
        Assert.Equal(score.MasterBars.Select(bar => (int)bar.RepeatCount), read.MasterBars.Select(bar => (int)bar.RepeatCount));
        Assert.Equal(score.MasterBars.Select(bar => (int)bar.AlternateEndings), read.MasterBars.Select(bar => (int)bar.AlternateEndings));
        Assert.Equal(Beats(score), Beats(read));
    }

    [Fact]
    public void Repeats_AreBarLinesWithRepeatsAndEndingsNumbered()
    {
        var score = Song(". :1 0.6 | \\ro 2.6 | \\ae (1 2) \\rc 3 3.6 | 5.6 |");

        var measures = Xml(score).Root!.Element("part")!.Elements("measure").ToList();

        Assert.Equal("forward", measures[1].Element("barline")!.Element("repeat")!.Attribute("direction")!.Value);
        var start = measures[2].Element("barline")!.Element("ending")!;
        Assert.Equal(("1,2", "start"), (start.Attribute("number")!.Value, start.Attribute("type")!.Value));
        var stop = measures[2].Elements("barline").Last();
        Assert.Equal("stop", stop.Element("ending")!.Attribute("type")!.Value);
        Assert.Equal(("backward", "3"), (stop.Element("repeat")!.Attribute("direction")!.Value, stop.Element("repeat")!.Attribute("times")!.Value));
    }

    // ----- Strings, tuning, pitch -----

    [Fact]
    public void RoundTrip_ABassAndASevenStringGuitarAndACapo_KeepTheirTuningStringAndFret()
    {
        var score = TestSongs.FromAlphaTex(Header
            + "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 5.3 7.2 | "
            + "\\track \"Seven\" \\tuning E4 B3 G3 D3 A2 E2 B1 :4 0.7 3.6 5.1 12.2 | "
            + "\\track \"Capo\" \\capo 3 :4 0.6 3.6 5.1 12.2 |");

        var read = ThroughMusicXml(score);

        Assert.Equal(Beats(score), Beats(read));
        Assert.Equal(score.Tracks.Select(track => track.Staves[0].Tuning.Select(pitch => (int)pitch)), read.Tracks.Select(track => track.Staves[0].Tuning.Select(pitch => (int)pitch)));
        Assert.Equal([0, 0, 3], read.Tracks.Select(track => (int)track.Staves[0].Capo));
        Assert.Equal(["Bass", "Seven", "Capo"], read.Tracks.Select(track => track.Name));
    }

    [Fact]
    public void RoundTrip_EveryFretOnEveryString_AtItsExactPitch()
    {
        var bars = Enumerable.Range(1, 6).Select(stringNumber => ":8 " + string.Join(" ", Enumerable.Range(0, 24).Select(fret => $"{fret}.{stringNumber}")) + " |");
        var score = Song(string.Join(" ", bars));

        var read = ThroughMusicXml(score);

        var original = score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToList();
        var readBack = read.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToList();
        Assert.Equal(144, original.Count);
        Assert.Equal(original, readBack);
        Assert.Equal(Beats(score), Beats(read));
    }

    [Fact]
    public void Pitch_IsTheSoundingPitchOfEveryNote_InTheFile()
    {
        // Each written pitch (step, alter, octave) is turned back into a MIDI number and must be the number of the note.
        var score = Song(":8 0.6 1.6 2.6 3.6 4.6 5.6 6.6 7.6 | 8.1 9.1 10.1 11.1 12.1 13.1 14.1 15.1 |");
        var expected = score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue).ToList();

        var written = Xml(score).Descendants("pitch").Select(PitchNumber).ToList();

        Assert.Equal(expected, written);
    }

    [Theory]
    [InlineData(NoteAccidentalMode.Default)]
    [InlineData(NoteAccidentalMode.ForceSharp)]
    [InlineData(NoteAccidentalMode.ForceFlat)]
    public void Spell_EveryPitchFromC0ToB9_ComesBackAsTheSameNumberInEveryKey(NoteAccidentalMode sign)
    {
        for (int key = -7; key <= 7; key++)
        {
            for (int pitch = 12; pitch <= 131; pitch++)
            {
                var spelled = MusicXmlPitch.Spell(pitch, (KeySignature)key, sign);
                int back = (spelled.Octave + 1) * 12 + "C.D.EF.G.A.B".IndexOf(spelled.Step, StringComparison.Ordinal) + spelled.Alter;
                Assert.Equal(pitch, back);
                Assert.InRange(spelled.Octave, 0, 9);
            }
        }
    }

    private static List<(string Step, string Alter, string Octave)> Names(Score score) => [.. Xml(score).Descendants("pitch")
        .Select(pitch => (pitch.Element("step")!.Value, pitch.Element("alter")?.Value ?? "0", pitch.Element("octave")!.Value))];

    [Theory]
    [InlineData("F#", "1.1", "E", "1", "4")]
    [InlineData("Gb", "0.2", "C", "-1", "4")]
    [InlineData("C#", "1.2", "B", "1", "3")]
    public void Spell_ANameOfTheKey_IsUsed(string key, string note, string step, string alter, string octave)
    {
        var score = Song($"\\ks {key} :4 {note} {note} {note} {note} |");

        Assert.Equal((step, alter, octave), Names(score)[0]);
    }

    [Fact]
    public void Spell_AForcedFlat_IsWrittenInASharpKey()
    {
        var score = Song("\\ks A :4 3.3 3.3 3.3 3.3 |");
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].AccidentalMode = NoteAccidentalMode.ForceFlat;

        Assert.Equal([("B", "-1", "3"), ("A", "1", "3")], Names(score).Take(2));
    }

    [Fact]
    public void Spell_ATiedNote_KeepsTheNameItIsTiedFrom()
    {
        var score = Song("\\ks Gb :4 0.6 0.6 0.6 2.1 | \\ks F# 2.1{t} 0.6 0.6 0.6 |");

        var names = Names(score);

        Assert.Equal([("G", "-1", "4"), ("G", "-1", "4")], names.Skip(3).Take(2));
    }

    [Theory]
    [InlineData("pm")]
    [InlineData("lr")]
    public void Notices_CountEachMarkedNoteOnce_AndAMarkOfTheBeatAlone(string mark)
    {
        string words = mark == "pm" ? "palm mute" : "let ring";
        var one = Song($":4 3.6{{{mark}}} 3.6 3.6 3.6 |");
        var chord = Song($":4 (3.6{{{mark}}} 3.5{{{mark}}} 3.4{{{mark}}}) 3.6 3.6 3.6 |");
        var beatAlone = Song(":4 3.6 3.6 3.6 3.6 |");
        var beat = beatAlone.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];
        beat.IsPalmMute = mark == "pm";
        beat.IsLetRing = mark == "lr";

        Assert.Contains($"{words} (1)", Assert.Single(Written(one).Notices), StringComparison.Ordinal);
        Assert.Contains($"{words} (3)", Assert.Single(Written(chord).Notices), StringComparison.Ordinal);
        Assert.Contains($"{words} (1)", Assert.Single(Written(beatAlone).Notices), StringComparison.Ordinal);
    }

    // For each tuplet sign in the file: "start" or "stop", and the place of its note or rest among all of them.
    private static List<(string Type, int Note)> TupletSigns(Score score)
    {
        var notes = Xml(score).Descendants("note").ToList();
        return [.. notes.SelectMany((note, index) => note.Descendants("tuplet").Select(sign => (sign.Attribute("type")!.Value, index)))];
    }

    [Fact]
    public void Tuplets_EachGroupHasOneStartAndOneStop()
    {
        var two = Song(":8 (3.6 3.5){tu 3} 5.6{tu 3} 7.6{tu 3} 3.6{tu 3} 5.6{tu 3} 7.6{tu 3} :4 0.6 0.6 |");
        var rests = Song(":8 r{tu 3} 5.6{tu 3} r{tu 3} :4 0.6 0.6 0.6 |");
        var grace = Song(":8 3.6{tu 3} 4.6{gr} 5.6{tu 3} 7.6{tu 3} :4 0.6 0.6 0.6 |");
        var none = Song(":4 0.6 0.6 0.6 0.6 |");

        Assert.Equal([("start", 0), ("stop", 3), ("start", 4), ("stop", 6)], TupletSigns(two));
        Assert.Equal([("start", 0), ("stop", 2)], TupletSigns(rests));
        Assert.Equal([("start", 0), ("stop", 2)], TupletSigns(grace));
        Assert.Empty(TupletSigns(none));
    }

    [Fact]
    public void Tuplets_AGroupThatEndsInEmptySpace_IsClosedOnItsLastWrittenBeat()
    {
        var score = Song(":8 3.6{tu 3} 5.6{tu 3} r{tu 3} |");
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].IsEmpty = true;

        Assert.Equal([("start", 0), ("stop", 1)], TupletSigns(score));
    }

    [Fact]
    public void Frets_BelowZero_AreLeftOutWithTheString_AndThePitchStays()
    {
        var score = Song(":4 0.6 3.6 3.6 3.6 |");
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        note.Fret = -2;

        var first = Xml(score).Descendants("note").First();

        Assert.NotNull(first.Element("pitch"));
        Assert.Empty(first.Descendants("fret"));
        Assert.Empty(first.Descendants("string"));
    }

    [Fact]
    public void Pitch_AFlatKeySpellsWithFlats_AndASharpKeyWithSharps()
    {
        var flats = Song("\\ks Bb :4 10.6 {} 1.6 :4 2.6 3.6 |");
        var sharps = Song("\\ks A :4 1.6 2.6 3.6 6.6 |");

        Assert.Contains("<alter>-1</alter>", Text(flats));
        Assert.DoesNotContain("<alter>1</alter>", Text(flats));
        Assert.Contains("<alter>1</alter>", Text(sharps));
        Assert.DoesNotContain("<alter>-1</alter>", Text(sharps));
    }

    [Fact]
    public void Pitch_ANoteAboveB9_CannotBeWritten_AndSaysSo()
    {
        var score = Song("\\tuning B9 B8 B7 B6 B5 B4 :4 0.6 2.6 3.6 1.1 |");

        var error = Assert.Throws<InvalidDataException>(() => MusicXmlWriter.Write(score));

        Assert.Contains("higher than B9", error.Message);
    }

    [Fact]
    public void Pitched_AStaffWrittenAnOctaveHigher_SaysSoWithATranspose_AndKeepsTheSoundOnReading()
    {
        var score = Song("\\tuning piano :4 c4 d4 e4 f4 |");
        var staff = score.Tracks[0].Staves[0];
        staff.DisplayTranspositionPitch = -12;

        var read = ThroughMusicXml(score);

        var transpose = Xml(score).Descendants("transpose").Single();
        Assert.Equal(("0", "-1"), (transpose.Element("chromatic")!.Value, transpose.Element("octave-change")!.Value));
        Assert.Equal(Beats(score), Beats(read));
        Assert.Equal([60, 62, 64, 65], read.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Select(beat => (int)beat.Notes[0].RealValue));
        Assert.Equal(-12, (int)read.Tracks[0].Staves[0].DisplayTranspositionPitch);
        Assert.Equal([72, 74, 76, 77], Xml(score).Descendants("pitch").Select(PitchNumber));
    }

    [Fact]
    public void Pitched_ATieOnAStaffWrittenAnOctaveHigher_StaysThroughExportAndOpening()
    {
        var score = Song("\\tuning piano :4 c4 d4 e4 f4 | f4{t} d4 e4 c4 |");
        score.Tracks[0].Staves[0].DisplayTranspositionPitch = -12;
        Assert.True(score.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0].IsTieDestination);

        var read = ThroughMusicXml(score);

        var held = read.Tracks[0].Staves[0].Bars[1].Voices[0].Beats[0].Notes[0];
        Assert.True(held.IsTieDestination);
        Assert.Equal(65, (int)held.RealValue);
        Assert.Equal(65, (int)held.TieOrigin!.RealValue);
        Assert.Equal(Beats(score), Beats(read));
    }

    [Theory]
    [InlineData(29, "E4 B3 G3 D3 A2 E2", AlphaTab.Model.Clef.G2, -12)]
    [InlineData(33, "G2 D2 A1 E1", AlphaTab.Model.Clef.F4, -12)]
    [InlineData(0, "E4 B3 G3 D3 A2 E2", AlphaTab.Model.Clef.G2, 0)]
    public void Read_ATabStaff_HasTheWrittenOctaveOfItsSound(int program, string tuning, AlphaTab.Model.Clef clef, int shift)
    {
        var score = Song($"\\track \"T\" \\instrument {program} \\tuning {tuning} :4 0.4 2.4 3.4 5.4 | 0.3 2.3 3.3 5.3 |");

        var read = ThroughMusicXml(score);

        var staff = read.Tracks[0].Staves[0];
        Assert.Equal(shift, (int)staff.DisplayTranspositionPitch);
        Assert.All(staff.Bars, bar => Assert.Equal(clef, bar.Clef));
        Assert.Equal(Pitches(score), Pitches(read));
    }

    private static List<int> Pitches(Score score) => [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices)
        .SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Select(note => (int)note.RealValue)];

    [Fact]
    public void Read_AGuitarWithAnOctaveClef_KeepsWhatTheFileSays()
    {
        var score = Song("\\track \"T\" \\instrument 29 \\tuning E4 B3 G3 D3 A2 E2 :4 0.4 2.4 3.4 5.4 |");
        string text = System.Text.RegularExpressions.Regex.Replace(Text(score), @"<sign>TAB</sign>\s*<line>\d+</line>",
            "<sign>G</sign><line>2</line><clef-octave-change>-1</clef-octave-change>");

        var read = ScoreReader.Load(Encoding.UTF8.GetBytes(text));

        Assert.Equal(0, (int)read.Tracks[0].Staves[0].DisplayTranspositionPitch);
    }

    private static int PitchNumber(XElement pitch)
    {
        int step = "C.D.EF.G.A.B".IndexOf(pitch.Element("step")!.Value, StringComparison.Ordinal);
        int alter = pitch.Element("alter") is { } alterElement ? int.Parse(alterElement.Value, CultureInfo.InvariantCulture) : 0;
        return (int.Parse(pitch.Element("octave")!.Value, CultureInfo.InvariantCulture) + 1) * 12 + step + alter;
    }

    // ----- Drums -----

    [Fact]
    public void Drums_AreUnpitchedNotes_WithTheGeneralMidiKeyAsTheInstrumentId()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"Drums\" \\instrument percussion :4 36 38 42 38 | (36 42) 38 46 49 |");

        var read = ThroughMusicXml(score);

        var root = Xml(score).Root!;
        var part = root.Element("part-list")!.Element("score-part")!;
        Assert.Equal(["P1-I36", "P1-I38", "P1-I42", "P1-I46", "P1-I49"], part.Elements("score-instrument").Select(instrument => instrument.Attribute("id")!.Value));
        Assert.Equal(["37", "39", "43", "47", "50"], part.Elements("midi-instrument").Select(instrument => instrument.Element("midi-unpitched")!.Value));
        Assert.Equal(["P1-I36", "P1-I38", "P1-I42", "P1-I38", "P1-I36", "P1-I42", "P1-I38", "P1-I46", "P1-I49"], root.Descendants("note").Select(note => note.Element("instrument")!.Attribute("id")!.Value));
        Assert.Empty(root.Descendants("pitch"));
        Assert.Equal("percussion", root.Descendants("clef").Single().Element("sign")!.Value);
        Assert.Equal(Beats(score), Beats(read));
        Assert.True(read.Tracks[0].Staves[0].IsPercussion);
    }

    [Fact]
    public void Drums_AreDrawnWhereTheKitDrawsThem_SnareAboveTheKickBelowTheHiHat()
    {
        var score = TestSongs.FromAlphaTex(Header + "\\track \"Drums\" \\instrument percussion :4 36 38 42 38 |");

        var places = Xml(score).Descendants("unpitched").Select(note => note.Element("display-step")!.Value + note.Element("display-octave")!.Value).ToList();

        Assert.Equal(["F4", "C5", "G5", "C5"], places);
    }

    // ----- Marks -----

    [Fact]
    public void Marks_HammerOnPullOffSlideAndBend_AreWrittenAsTechnicalMarksAndReadBack()
    {
        var score = Song(":8 5.6{h} 7.6 7.6{h} 5.6 5.6{ss} 7.6 7.6{sl} 5.6 | 7.6{b (0 4)} 7.6{b (0 4 0)} 7.6{b (4 4)} 5.6 :4 3.6 3.6 |");

        string text = Text(score);
        var read = ThroughMusicXml(score);

        Assert.Contains("<hammer-on type=\"start\" number=\"1\" />", text);
        Assert.Contains("<hammer-on type=\"stop\" number=\"1\" />", text);
        Assert.Contains("<pull-off type=\"start\" number=\"1\" />", text);
        Assert.Contains("<pull-off type=\"stop\" number=\"1\" />", text);
        Assert.Equal(2, Regex(text, "<slide type=\"start\"").Count);
        Assert.Equal(2, Regex(text, "<slide type=\"stop\"").Count);
        Assert.Equal(Beats(score), Beats(read));
        AssertMarksRead(score, read);
        Assert.Empty(Written(score).Notices);
    }

    /// <summary>Marks after the round trip, leaving out the known losses: alphaTab's importer cannot link a hammer-on or pull-off (it looks the next note up before the note has its string), so those marks are checked in the file text only; each slide pair, each bend's highest point and last point.</summary>
    private static void AssertMarksRead(Score original, Score read)
    {
        var before = original.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).ToList();
        var after = read.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).SelectMany(beat => beat.Notes).ToList();
        Assert.Equal(before.Count, after.Count);
        for (int index = 0; index < before.Count; index++)
        {
            Assert.Equal(before[index].SlideTarget is not null, after[index].SlideTarget is not null);
            Assert.Equal(BendEnds(before[index]), BendEnds(after[index]));
        }
    }

    private static (double Highest, double Last) BendEnds(Note note) =>
        note.BendPoints is { Count: > 0 } points ? (points.Max(point => point.Value), points[^1].Value) : (0, 0);

    [Fact]
    public void Marks_AHammerOnIsHigherAndAPullOffLower_ByTheNotesTheyGoTo()
    {
        var score = Song(":8 5.6{h} 7.6 7.6{h} 5.6 |");

        var marks = Xml(score).Descendants("technical").Elements().Where(element => element.Attribute("type")?.Value == "start").Select(element => element.Name.LocalName);

        Assert.Equal(["hammer-on", "pull-off"], marks);
    }

    private static List<string> BendsOf(Score score) =>
        [.. Xml(score).Descendants("bend").Select(bend => string.Join(" ", bend.Elements().Select(element => element.Name.LocalName + element.Value)))];

    private static string PointsOf(Score score) => string.Join(" ", ScoreFacts.AllNotes(score)
        .Where(note => note.BendPoints is { Count: > 0 })
        .Select(note => string.Join(",", note.BendPoints!.Select(point => point.Value.ToString(CultureInfo.InvariantCulture)))));

    [Theory]
    [InlineData(":4 5.3{b (0 4)} -.3{b (4 4)} r r", "bend-alter2", "0,4 4,4")]
    [InlineData(":4 5.3{b (0 4)} -.3{b (4 0)} r r", "bend-alter2|bend-alter-2 release", "0,4 4,0")]
    [InlineData(":4 5.3{b (0 4)} -.3{b (4 4)} -.3{b (4 4)} r", "bend-alter2", "0,4 4,4 4,4")]
    [InlineData(":4 5.3{b (0 4)} -.3{b (4 8)} r r", "bend-alter2|bend-alter2", "0,4 4,8")]
    [InlineData(":4 5.3{b (4 4)} r r r", "bend-alter2 pre-bend", "4,4")]
    public void Marks_AHeldBend_IsNoNewPreBend_AndReadsBackTheSame(string bars, string steps, string points)
    {
        var score = Song(bars);
        Assert.Equal(points, PointsOf(score));

        Assert.Equal(steps.Split('|'), BendsOf(score));
        Assert.Equal(points, PointsOf(ThroughMusicXml(score)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RoundTrip_AHeldDrumHit_IsATieOfOneDrum(bool saysAnotherDrum)
    {
        var score = Song("\\track \"Drums\" \\instrument percussion :4 45 45 41 r |");
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        var first = beats[0].Notes[0];
        var held = beats[1].Notes[0];
        if (saysAnotherDrum)
        {
            held.PercussionArticulation = beats[2].Notes[0].PercussionArticulation;
        }

        held.IsTieDestination = true;
        held.TieOrigin = first;
        first.TieDestination = held;

        var written = Xml(score).Descendants("note").Take(2).ToList();
        var read = ThroughMusicXml(score).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Notes[0];

        Assert.Equal(written[0].Element("unpitched")!.ToString(), written[1].Element("unpitched")!.ToString());
        Assert.Equal(written[0].Element("instrument")!.ToString(), written[1].Element("instrument")!.ToString());
        Assert.True(read.IsTieDestination);
        Assert.Equal(45, MusicReader.SoundingPitch(read));
    }

    [Fact]
    public void Marks_ABendIsSemitoneSteps_APreBendComesFirst_AndAReleaseFollowsTheBend()
    {
        var bends = Xml(Song(":4 7.6{b (0 4 0)} 7.6{b (4 4)} 7.6{b (0 2)} 5.6 |")).Descendants("bend").Select(bend => string.Join(" ", bend.Elements().Select(element => element.Name.LocalName + element.Value))).ToList();

        Assert.Equal(["bend-alter2", "bend-alter-2 release", "bend-alter2 pre-bend", "bend-alter1"], bends);
    }

    [Fact]
    public void Marks_ABendAndReleaseReadBack_HasTheSameBendPoints()
    {
        var read = ThroughMusicXml(Song(":4 7.6{b (0 4 0)} 5.6 5.6 5.6 |"));

        var points = read.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0].BendPoints!.Select(point => ((int)point.Offset, (int)point.Value));
        Assert.Equal([(0, 0), (30, 4), (30, 4), (60, 0)], points);
    }

    [Fact]
    public void Tempo_AHiddenMarkIsWrittenAsNotPrinted_AndReadBackAtItsPlace()
    {
        var score = Song("\\tempo 96 :4 0.6 2.6 {tempo 140} 3.6 0.6 |");
        score.MasterBars[0].TempoAutomations[1].IsVisible = false;

        var document = Xml(score);
        var read = ThroughMusicXml(score);

        Assert.Equal(2, document.Descendants("sound").Count(sound => sound.Attribute("tempo") is not null));
        Assert.Equal([null, "no"], document.Descendants("metronome").Select(metronome => metronome.Attribute("print-object")?.Value));
        Assert.Equal([(0.0, 96.0, true), (0.25, 140.0, false)],
            read.MasterBars[0].TempoAutomations.Select(mark => (mark.RatioPosition, mark.Value, mark.IsVisible)));
    }

    [Fact]
    public void Tempo_TheWordsOfAMarkStandBeforeItsMetronome_AndAHiddenMarkHasNone()
    {
        var score = Song("\\tempo 96 :4 0.6 2.6 3.6 0.6 |");
        var mark = score.MasterBars[0].TempoAutomations[0];
        mark.Text = "Moderate";

        var directions = Xml(score).Descendants("direction").Select(direction => direction.Element("direction-type")!.Elements().Single()).ToList();
        mark.IsVisible = false;
        var hidden = Xml(score).Descendants("words");

        Assert.Equal(["words", "metronome"], directions.Select(element => element.Name.LocalName));
        Assert.Equal("Moderate", directions[0].Value);
        Assert.Empty(hidden);
    }

    [Fact]
    public void Marks_ALegatoSlideAndAShiftSlide_ComeBackAsWhatTheyWere()
    {
        var score = Song(":8 5.6{sl} 7.6{sl} 9.6 r 5.5{ss} 7.5 r r |");

        var read = ThroughMusicXml(score);

        var notes = read.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.SelectMany(beat => beat.Notes).ToList();
        Assert.Equal([SlideOutType.Legato, SlideOutType.Legato, SlideOutType.None, SlideOutType.Shift, SlideOutType.None], notes.Select(note => note.SlideOutType));
        Assert.All(notes, note => Assert.False(note.IsSlurOrigin || note.IsSlurDestination));
        Assert.Equal(["start", "stop", "start", "stop"], Xml(score).Descendants("slur").Select(slur => slur.Attribute("type")!.Value));
        Assert.Empty(Written(read).Notices);
    }

    [Theory]
    [InlineData(HarmonicType.Pinch)]
    [InlineData(HarmonicType.Tap)]
    [InlineData(HarmonicType.Semi)]
    [InlineData(HarmonicType.Feedback)]
    [InlineData(HarmonicType.Artificial)]
    [InlineData(HarmonicType.Natural)]
    public void Marks_AHarmonicWrittenAsAnotherKindIsNamed(HarmonicType kind)
    {
        var score = Song(":4 5.6 5.6 5.6 5.6 |");
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        note.HarmonicType = kind;
        note.HarmonicValue = 12;

        var notices = Written(score).Notices;

        if (kind is HarmonicType.Artificial or HarmonicType.Natural)
        {
            Assert.Empty(notices);
            return;
        }

        Assert.Contains("kind of harmonic (written as artificial) (1)", Assert.Single(notices));
    }

    /// <summary>The kind, value and pitch of each harmonic, with its string and fret.</summary>
    private static List<string> Harmonics(Score score) => score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats)
        .SelectMany(beat => beat.Notes)
        .Select(note => $"{note.HarmonicType} {(note.HarmonicType == HarmonicType.None ? 0 : note.HarmonicValue)} {(int)note.RealValue} s{(int)note.String}f{(int)note.Fret}")
        .ToList();

    [Theory]
    [InlineData(0, HarmonicType.Natural, 5, 5)]
    [InlineData(0, HarmonicType.Natural, 7, 7)]
    [InlineData(0, HarmonicType.Natural, 12, 12)]
    [InlineData(0, HarmonicType.Artificial, 5, 12)]
    [InlineData(2, HarmonicType.Natural, 7, 7)]
    public void Harmonics_ReadBackWithTheSamePitchStringFretAndKind(int capo, HarmonicType kind, int fret, int value)
    {
        var score = Song($":4 {fret}.6 {fret}.5 {fret}.4 0.6 |");
        score.Tracks[0].Staves[0].Capo = capo;
        foreach (var note in score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Take(3).SelectMany(beat => beat.Notes))
        {
            note.HarmonicType = kind;
            note.HarmonicValue = value;
        }

        var read = ThroughMusicXml(score);

        Assert.Equal(Harmonics(score), Harmonics(read));
    }

    [Fact]
    public void GraceNotes_LeaveNoHalfOfASlideHammerOnOrTie()
    {
        var score = Song(":4 5.6{ss} 7.6 9.6{gr ss} 9.6 5.5 | 5.5{gr h} 7.5 7.4{gr} -.4 5.6 5.6 |");

        var xml = Xml(score);

        Assert.Equal(["start", "stop"], xml.Descendants("slide").Select(slide => slide.Attribute("type")!.Value));
        Assert.Empty(xml.Descendants("hammer-on"));
        Assert.Empty(xml.Descendants("tie"));
        Assert.Empty(xml.Descendants("tied"));
        var first = ThroughMusicXml(score).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        Assert.Equal(7, (int)first.SlideTarget!.Fret);
    }

    [Fact]
    public void Harmonic_IsWrittenAsATechnicalMark_AndReadBack()
    {
        var score = Song(":4 12.6{nh} 7.6{ah} 5.6 5.6 |");

        var harmonics = Xml(score).Descendants("harmonic").Select(harmonic => harmonic.Elements().Single().Name.LocalName);

        Assert.Equal(["natural", "artificial"], harmonics);
        Assert.Equal(Beats(score), Beats(ThroughMusicXml(score)));
        Assert.Empty(Written(score).Notices);
    }

    [Fact]
    public void Notices_NameWhatTheFileDoesNotHold_AndAreEmptyForWhatItHolds()
    {
        var plain = Song(":4 0.6 2.6 3.6 0.6 |");
        var marked = Song(":8 5.6{v} 7.6{pm} 7.6{x} 5.6{g} :4 5.6{ac} 7.6{st} | 7.6{sib} 5.6 |");

        var notice = Assert.Single(Written(marked).Notices);

        Assert.Empty(Written(plain).Notices);
        foreach (string left in new[] { "vibrato (", "palm mute (", "dead note (", "ghost note (", "accent (", "staccato (", "slide into a note (" })
        {
            Assert.Contains(left, notice);
        }

        Assert.EndsWith("It keeps hammer-ons, pull-offs, slides between two notes, bends and harmonics.", notice);
    }

    [Fact]
    public void Notices_AGraceNote_IsLeftOut_AndTheNotesAroundItKeepTheirPlace()
    {
        var score = Song(":4 0.6 3.6{gr} 2.6 3.6 0.6 |");
        int noteCount = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats.Count(beat => beat.GraceType == GraceType.None);

        var read = ThroughMusicXml(score);

        Assert.Contains("grace note (1)", Assert.Single(Written(score).Notices));
        Assert.Equal(noteCount, Beats(read).Count);
        Assert.Equal(Beats(score).Where(line => !line.Contains("+0")).Count(), Beats(read).Count);
    }

    // ----- Files from the Editor -----

    [Fact]
    public void SaveTo_WritesTheFile_AndTheDemoRefusesBeforeAnyFileIsMade()
    {
        var score = Song(":4 5.6 5.6 5.6 5.6 |");
        string path = Path.Combine(temp.Path, "M - All tracks.musicxml");

        var refused = EditorMusicXml.SaveTo(score, path, isDemo: true);
        var saved = EditorMusicXml.SaveTo(score, path, isDemo: false);

        Assert.Equal(EditorMusicXml.DemoLine, refused.Problem);
        Assert.False(refused.Files.Count > 0);
        Assert.Equal("", saved.Problem);
        Assert.Equal([path], saved.Files);
        Assert.Equal(Written(score).Bytes, File.ReadAllBytes(path));
        Assert.Equal("Exported M - All tracks.musicxml.", EditorExport.DoneLine(saved.Files));
    }

    [Fact]
    public void SaveTo_AMxlEnding_WritesTheCompressedFile()
    {
        var score = Song(":4 5.6 5.6 5.6 5.6 |");
        string path = Path.Combine(temp.Path, "M.mxl");

        var saved = EditorMusicXml.SaveTo(score, path, isDemo: false);

        Assert.Equal("", saved.Problem);
        Assert.Equal(ZipEntriesOf(MusicXmlWriter.ToCompressedBytes(Written(score).Bytes)), ZipEntriesOf(File.ReadAllBytes(path)));
        Assert.Equal(Beats(score), Beats(ScoreReader.LoadFile(path)));
    }

    /// <summary>The name and text of each file in the zip, without the time a zip stamps on them.</summary>
    private static List<(string Name, string Text)> ZipEntriesOf(byte[] zipped)
    {
        using var zip = new ZipArchive(new MemoryStream(zipped), ZipArchiveMode.Read);
        var entries = new List<(string Name, string Text)>();
        foreach (var entry in zip.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            entries.Add((entry.FullName, reader.ReadToEnd()));
        }

        return entries;
    }

    [Fact]
    public void SaveTo_NamesWhatTheFileLeavesOut_AsAWarning()
    {
        var score = Song(":4 5.6{v} 5.6 5.6 5.6 |");
        string path = Path.Combine(temp.Path, "M.musicxml");

        var saved = EditorMusicXml.SaveTo(score, path, isDemo: false);

        Assert.Equal("", saved.Problem);
        Assert.Contains("vibrato (1)", saved.Warning);
    }

    [Fact]
    public void SaveTo_ANoteMusicXmlCannotHold_GivesASentence_AndLeavesNoFile()
    {
        var score = Song("\\tuning B9 B8 B7 B6 B5 B4 :4 0.6 2.6 3.6 1.1 |");
        string path = Path.Combine(temp.Path, "M.musicxml");

        var saved = EditorMusicXml.SaveTo(score, path, isDemo: false);

        Assert.Contains("higher than B9", saved.Problem);
        Assert.Empty(saved.Files);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void SaveTo_AFolderThatIsNotThere_GivesASentence_AndLeavesNoFile()
    {
        var score = Song(":4 5.6 5.6 5.6 5.6 |");
        string path = Path.Combine(temp.Path, "nowhere", "M.musicxml");

        var saved = EditorMusicXml.SaveTo(score, path, isDemo: false);

        Assert.NotEqual("", saved.Problem);
        Assert.Empty(saved.Files);
    }

    [Fact]
    public void SuggestedName_IsTheSongAndAllTracks_WithTheEnding()
    {
        Assert.Equal("My song - All tracks.musicxml", EditorMusicXml.SuggestedName("My song"));
        Assert.Equal("a_b - All tracks.musicxml", EditorMusicXml.SuggestedName("a/b"));
    }

    private static List<string> Regex(string text, string pattern) =>
        [.. System.Text.RegularExpressions.Regex.Matches(text, pattern).Select(match => match.Value)];

    [Theory]
    [MemberData(nameof(PercentBarSongs.Cases), MemberType = typeof(PercentBarSongs))]
    public void PercentBars_AreWrittenAsTheSongWrittenOutInFull(string marked, int[] marks, string full)
    {
        var score = PercentBarSongs.Marked(Song(marked), marks);

        Assert.Equal(Text(Song(full)), Text(score));
    }
}
