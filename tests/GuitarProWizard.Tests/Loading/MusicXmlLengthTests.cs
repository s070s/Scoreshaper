using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Loading;

/// <summary>
/// A MusicXML file gives every beat a length of its own and writes a pause as a jump. A Guitar Pro file holds only note values, dots and tuplets,
/// so after opening every beat has a written length that says the same.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlLengthTests : IDisposable
{
    private const int Quarter = 960;
    private const int FullBar = 4 * Quarter;

    private readonly TempFolder folder = new("xmllength");

    public void Dispose() => folder.Dispose();

    private static string Note(string step, int duration, string type = "quarter", int voice = 1, int octave = 4, int tupletNotes = 0, int tupletInTimeOf = 0)
    {
        string typeElement = type.Length > 0 ? $"<type>{type}</type>" : "";
        string tuplet = tupletNotes > 0 ? $"<time-modification><actual-notes>{tupletNotes}</actual-notes><normal-notes>{tupletInTimeOf}</normal-notes></time-modification>" : "";
        return $"<note><pitch><step>{step}</step><octave>{octave}</octave></pitch><duration>{duration}</duration><voice>{voice}</voice>{typeElement}{tuplet}</note>";
    }

    private static string Quarters(int duration, params string[] steps) => string.Concat(steps.Select(step => Note(step, duration)));

    private static string Backup(int duration) => $"<backup><duration>{duration}</duration></backup>";

    private static string Forward(int duration) => $"<forward><duration>{duration}</duration></forward>";

    private static byte[] Song(int divisions, int beatsInBar, params string[] measures)
    {
        string attributes = $"<attributes><divisions>{divisions}</divisions><time><beats>{beatsInBar}</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";
        string bars = string.Concat(measures.Select((measure, index) => $"<measure number=\"{index + 1}\">{(index == 0 ? attributes : "")}{measure}</measure>"));
        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            $"<part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list><part id=\"P1\">{bars}</part></score-partwise>");
    }

    /// <summary>Four quarter notes in voice 1, and in voice 2 a half note on beat 3, reached by a jump back.</summary>
    private static byte[] LateSecondVoice(bool jumpsForward)
    {
        string jump = jumpsForward ? Backup(4) + Forward(2) : Backup(2);
        return Song(1, 4, Quarters(1, "C", "D", "E", "F") + jump + Note("E", 2, "half", voice: 2, octave: 3));
    }

    private static List<Beat> Voice(Score score, int bar, int voice) => [.. score.Tracks[0].Staves[0].Bars[bar].Voices[voice].Beats];

    private static List<double> NoteStarts(Score score, int bar, int voice) =>
        Voice(score, bar, voice).Where(beat => beat.Notes.Count > 0).Select(beat => beat.DisplayStart).ToList();

    private static List<Beat> AllBeats(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).ToList();

    /// <summary>Every beat with notes as "bar.voice start+length pitches", rounded to ticks.</summary>
    private static List<string> Describe(Score score) =>
        AllBeats(score).Where(beat => beat.Notes.Count > 0).Select(beat =>
            $"{beat.Voice.Bar.Index}.{beat.Voice.Index} {Math.Round(beat.DisplayStart)}+{Math.Round(beat.DisplayDuration)} " +
            string.Join(",", beat.Notes.Select(note => $"{(note.IsTieDestination ? "~" : "")}{(int)note.RealValue}").Order())).ToList();

    private List<string> Run(byte[] song, OutputFormat format, int semitones = 0)
    {
        string input = Path.Combine(folder.Path, "in");
        Directory.CreateDirectory(input);
        string path = Path.Combine(input, "song.musicxml");
        File.WriteAllBytes(path, song);
        var settings = BuiltInPresets.Create(BuiltInPresets.ConvertOnlyPresetName);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(folder.Path, "out");
        settings.Output.Format = format;
        if (semitones != 0)
        {
            settings.Pitch.Mode = TransposeMode.BySemitones;
            settings.Pitch.Semitones = semitones;
        }

        var report = new SongProcessor(settings, false, new HashSet<string>()).Process(path, "song.musicxml", _ => { }, CancellationToken.None);
        Assert.True(report.Status == FileStatus.Success, report.Reason);
        return report.Parts.SelectMany(part => part.Outputs).ToList();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALateSecondVoice_StaysOnBeatThree_InARunsGpAndInTheEditorsSave(bool jumpsForward)
    {
        byte[] song = LateSecondVoice(jumpsForward);
        string opened = Path.Combine(folder.Path, "opened.musicxml");
        File.WriteAllBytes(opened, song);
        var editor = EditorSongs.Open(opened, "", folder.Path);
        Assert.True(editor.Song is not null, editor.Message);
        string saved = Path.Combine(folder.Path, "saved.gp");

        Assert.Equal("", new SongSaver(null, null, null, false).Save(editor.Song!.Score, saved, null, out _));
        string fromRun = Run(song, OutputFormat.GuitarPro).Single();

        Assert.Equal([2 * Quarter], NoteStarts(ScoreReader.LoadFile(saved), 0, 1));
        Assert.Equal([2 * Quarter], NoteStarts(ScoreReader.LoadFile(fromRun), 0, 1));
    }

    [Fact]
    public void TheMidiFileOfATransposedRun_HasTheNoteOnBeatThree()
    {
        string midiPath = Run(LateSecondVoice(jumpsForward: true), OutputFormat.Midi, semitones: 2).Single();

        var lowNote = MidiFile.Read(midiPath).GetNotes().Single(note => (int)note.NoteNumber == 54);

        Assert.Equal(2 * Quarter, lowNote.Time);
    }

    [Fact]
    public void APauseOfOneTripletEighth_KeepsTheNextNotesStart()
    {
        string second = Forward(1) + Note("E", 1, "eighth", 2, 3, 3, 2) + Note("F", 1, "eighth", 2, 3, 3, 2);
        byte[] song = Song(3, 4, Quarters(3, "C", "D", "E", "F") + Backup(12) + second);

        var reopened = TestSongs.RoundTrip(ScoreReader.Load(song));

        Assert.Equal([320, 640], NoteStarts(reopened, 0, 1));
    }

    [Fact]
    public void AMeasureRestWithoutAType_InThreeFour_StillFillsTheBar()
    {
        const string rest = "<note><rest measure=\"yes\"/><duration>3</duration><voice>1</voice></note>";
        byte[] song = Song(1, 3, rest, Quarters(1, "C", "D", "E"));

        var reopened = TestSongs.RoundTrip(ScoreReader.Load(song));

        Assert.Equal(3 * Quarter, Assert.Single(Voice(reopened, 0, 0)).DisplayDuration);
    }

    private static string Septuplets(int count, int voice) =>
        string.Concat(Enumerable.Range(0, count).Select(_ => Note("C", 1, "16th", voice, 4, 7, 4)));

    [Fact]
    public void RoundingLeftOversOfSeptuplets_AreNoPause()
    {
        string first = Septuplets(7, 1) + Septuplets(7, 1) + Septuplets(7, 1) + Note("C", 7);
        byte[] song = Song(7, 4, first + Backup(28) + Note("E", 28, "whole", voice: 2, octave: 3));

        var opened = ScoreReader.Load(song);

        Assert.Single(Voice(opened, 0, 1));
        Assert.Single(Voice(TestSongs.RoundTrip(opened), 0, 1));
    }

    [Fact]
    public void APauseOfOneSeventh_IsOneSixteenthRestOfAGroupOfSeven()
    {
        string second = Forward(1) + Septuplets(6, 2) + Note("E", 21, "half", voice: 2);
        byte[] song = Song(7, 4, Quarters(7, "C", "D", "E", "F") + Backup(28) + second);

        var voice = Voice(TestSongs.RoundTrip(ScoreReader.Load(song)), 0, 1);

        Assert.Empty(voice[0].Notes);
        Assert.Equal((Duration.Sixteenth, 7.0, 4.0), (voice[0].Duration, voice[0].TupletNumerator, voice[0].TupletDenominator));
        Assert.InRange(voice[1].DisplayStart, 136, 138);
    }

    [Fact]
    public void EmptySpace_ThroughTheAppsMusicXmlAndThenGp_KeepsEveryNoteStart()
    {
        var score = TestSongs.FromAlphaTex("\\title \"M\" . :4 0.6 2.6 3.6 0.6 | :4 5.6 5.6 5.6 5.6 |");
        var beats = Voice(score, 1, 0);
        foreach (var beat in beats.Skip(1).Take(2))
        {
            beat.Notes.Clear();
            beat.IsEmpty = true;
        }

        var reopened = TestSongs.RoundTrip(ScoreReader.Load(MusicXmlWriter.Write(score).Bytes));

        Assert.Equal([0, 3 * Quarter], NoteStarts(reopened, 1, 0));
    }

    [Fact]
    public void AfterOpening_NoBeatHasAFixedLength_AndEveryNoteStartsAsInTheFile()
    {
        var opened = ScoreReader.Load(LateSecondVoice(jumpsForward: true));

        Assert.All(AllBeats(opened), beat => Assert.Null(beat.OverrideDisplayDuration));
        Assert.Equal([0, Quarter, 2 * Quarter, 3 * Quarter], NoteStarts(opened, 0, 0));
        Assert.Equal([2 * Quarter], NoteStarts(opened, 0, 1));
    }

    [Fact]
    public void AnUntypedDottedQuarter_KeepsItsLengthInTheGp()
    {
        byte[] song = Song(2, 4, Note("C", 3, type: "") + Note("D", 1, "eighth") + Note("E", 4, "half"));

        var first = Voice(TestSongs.RoundTrip(ScoreReader.Load(song)), 0, 0)[0];

        Assert.Equal((Duration.Quarter, 1.0, 1440.0), (first.Duration, first.Dots, first.DisplayDuration));
    }

    [Fact]
    public void AnUntypedLengthThatNoSingleValueHas_BecomesTiedNotes()
    {
        byte[] song = Song(4, 4, Note("C", 5, type: "") + Note("D", 3, type: "") + Note("E", 8, "half"));

        var reopened = TestSongs.RoundTrip(ScoreReader.Load(song));

        Assert.Equal(["0.0 0+960 60", "0.0 960+240 ~60", "0.0 1200+720 62", "0.0 1920+1920 64"], Describe(reopened));
    }

    private static byte[] TwoFullBars() => Song(1, 4, Quarters(1, "C", "D", "E", "F"), Quarters(1, "G", "A", "B", "C"));

    [Fact]
    public void AQuarterMadeAHalfInAFullBar_PushesTheMusicOn_AndEveryBarStaysFull()
    {
        var score = ScoreReader.Load(TwoFullBars());
        var history = new EditHistory(score);

        var result = history.Do(new SetLengthCommand([new BeatPosition(0, 0, 0, 0, 0)], Duration.Half));

        Assert.True(result.Success, result.Message);
        var reopened = TestSongs.RoundTrip(score);
        Assert.Equal([0, 2 * Quarter, 3 * Quarter], NoteStarts(reopened, 0, 0));
        Assert.All(reopened.Tracks[0].Staves[0].Bars, bar => Assert.Equal(FullBar, bar.Voices[0].Beats.Sum(beat => beat.DisplayDuration)));
    }

    private const int MiddleC = 60;
    private static readonly BeatPosition First = new(0, 0, 0, 0, 0);

    private static IEditCommand CommandNamed(string name) => name switch
    {
        "shorten" => new SetLengthCommand([First], Duration.Eighth),
        "dot" => new DotCommand([First], 1),
        "split" => new SplitCommand([First]),
        "triplet" => new TupletCommand([First], 3, 2),
        _ => new RollChangeCommand(0, 0, 0, [new SelectedItem(First, MiddleC)],
            [new RollNoteChange(0, Quarter / 2, Quarter / 2, MiddleC, new SelectedItem(First, MiddleC))], "Resize"),
    };

    [Theory]
    [InlineData("shorten")]
    [InlineData("dot")]
    [InlineData("split")]
    [InlineData("triplet")]
    [InlineData("piano roll resize")]
    public void AnEdit_WorksAsInTheSameSongOpenedFromGp(string name)
    {
        var fromMusicXml = ScoreReader.Load(TwoFullBars());
        var fromGuitarPro = TestSongs.RoundTrip(ScoreReader.Load(TwoFullBars()));

        var expected = new EditHistory(fromGuitarPro).Do(CommandNamed(name));
        var actual = new EditHistory(fromMusicXml).Do(CommandNamed(name));

        Assert.Equal((expected.Success, expected.Message), (actual.Success, actual.Message));
        Assert.Equal(Describe(fromGuitarPro), Describe(fromMusicXml));
    }
    private const string RepeatEnd = "<barline location=\"right\"><repeat direction=\"backward\"/></barline>";
    private static readonly string[] FourSteps = ["C", "D", "E", "F"];

    private static string FullBarOfQuarters => Quarters(1, FourSteps);

    private static List<double> BarStarts(Score score) => [.. score.MasterBars.Select(bar => (double)bar.Start)];

    private static List<string> Signatures(Score score) =>
        [.. score.MasterBars.Select(bar => $"{(int)bar.TimeSignatureNumerator}/{(int)bar.TimeSignatureDenominator}")];

    private static double NoteStart(Score score) => AllBeats(score).First(beat => beat.Notes.Count > 0).DisplayStart;

    [Theory]
    [InlineData(4, 4, 0)]
    [InlineData(4, 2, 2 * Quarter)]
    public void SkippedSpaceBeforeTheFirstNote_IsJoinedWithTheWayBack(int forward, int backup, int start)
    {
        byte[] song = Song(1, 4, Forward(forward) + Backup(backup) + Note("E", 2, "half", voice: 2, octave: 3), FullBarOfQuarters);

        var score = ScoreReader.Load(song);

        Assert.Equal(start, NoteStart(score));
        Assert.Equal([0, FullBar], BarStarts(score));
    }

    [Fact]
    public void ALeftHandUnderAnEmptyRightHand_StartsWithItsBar()
    {
        string left = "<note><pitch><step>C</step><octave>3</octave></pitch><duration>4</duration><voice>5</voice><type>whole</type><staff>2</staff></note>";
        byte[] song = Song(1, 4, "<attributes><staves>2</staves></attributes>" + Forward(4) + Backup(4) + left, FullBarOfQuarters);

        var score = ScoreReader.Load(song);

        Assert.Equal(0, NoteStart(score));
        Assert.Empty(BarRules.FindLengthProblems(score));
    }

    [Fact]
    public void ATempoMarkBetweenTwoSkips_StillCountsOnBeatThree()
    {
        string tempo = "<direction><sound tempo=\"90\"/></direction>";
        byte[] song = Song(1, 4, Forward(2) + tempo + Forward(2) + Backup(4) + Note("C", 4, "whole"));

        var score = ScoreReader.Load(song);

        Assert.Equal(0, NoteStart(score));
        Assert.Contains(score.MasterBars[0].TempoAutomations, mark => mark.Value == 90 && Math.Abs(mark.RatioPosition - 0.5) < 0.001);
    }

    [Fact]
    public void ASkipBehindANote_StaysAsItIs()
    {
        byte[] song = Song(1, 4, Note("C", 1) + Forward(2) + Note("D", 1));

        Assert.Equal([0, 3 * Quarter], NoteStarts(ScoreReader.Load(song), 0, 0));
    }

    [Fact]
    public void BrokenSkips_WithoutDivisionsOrNotes_StillOpen()
    {
        byte[] song = Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            "<part-list><score-part id=\"P1\"><part-name>Piano</part-name></score-part></part-list><part id=\"P1\">" +
            $"<measure number=\"1\">{Backup(8)}{Note("C", 1)}</measure><measure number=\"2\"/><measure number=\"3\">{Forward(2)}{Backup(4)}</measure></part></score-partwise>");

        var score = ScoreReader.Load(song);

        Assert.Equal(3, score.MasterBars.Count);
        Assert.Equal(0, NoteStart(score));
    }

    private static string Part(string id, string bars) => $"<part id=\"{id}\">{bars}</part>";

    private static string Divisions(int divisions) =>
        $"<attributes><divisions>{divisions}</divisions><time><beats>4</beats><beat-type>4</beat-type></time></attributes>";

    private static byte[] TwoParts(string root, string body) => Encoding.UTF8.GetBytes(
        $"<?xml version=\"1.0\" encoding=\"utf-8\"?><{root} version=\"4.0\"><part-list>" +
        "<score-part id=\"P1\"><part-name>One</part-name></score-part><score-part id=\"P2\"><part-name>Two</part-name></score-part>" +
        $"</part-list>{body}</{root}>");

    [Fact]
    public void ATimewiseFile_GivesTheSameNotesAsThePartwiseForm()
    {
        // The unit read last is the second part's, so a second bar of the first part was measured with it.
        string firstOne = Divisions(480) + Quarters(480, FourSteps);
        string firstTwo = Divisions(1) + Quarters(1, FourSteps);
        string secondOne = Quarters(480, FourSteps);
        string secondTwo = Quarters(1, FourSteps);
        byte[] partwise = TwoParts("score-partwise",
            Part("P1", $"<measure number=\"1\">{firstOne}</measure><measure number=\"2\">{secondOne}</measure>") +
            Part("P2", $"<measure number=\"1\">{firstTwo}</measure><measure number=\"2\">{secondTwo}</measure>"));
        byte[] timewise = TwoParts("score-timewise",
            $"<measure number=\"1\">{Part("P1", firstOne)}{Part("P2", firstTwo)}</measure>" +
            $"<measure number=\"2\">{Part("P1", secondOne)}{Part("P2", secondTwo)}</measure>");

        Assert.Equal(Describe(ScoreReader.Load(partwise)), Describe(ScoreReader.Load(timewise)));
    }

    [Fact]
    public void APartMissingInATimewiseBar_GetsAnEmptyBar()
    {
        byte[] song = TwoParts("score-timewise",
            $"<measure number=\"1\">{Part("P1", Divisions(1) + FullBarOfQuarters)}{Part("P2", Divisions(1) + FullBarOfQuarters)}</measure>" +
            $"<measure number=\"2\">{Part("P1", FullBarOfQuarters)}</measure>");

        var score = ScoreReader.Load(song);

        Assert.Equal(2, score.MasterBars.Count);
        Assert.All(score.Tracks[1].Staves[0].Bars[1].Voices.SelectMany(voice => voice.Beats), beat => Assert.Empty(beat.Notes));
    }

    [Fact]
    public void ABarSplitAtARepeat_PlaysWithoutAGap_AlsoAfterASave()
    {
        byte[] song = Song(1, 4, FullBarOfQuarters, Quarters(1, "C", "D", "E") + RepeatEnd, Quarters(1, "F"), FullBarOfQuarters);
        double[] starts = [0, FullBar, FullBar + (3 * Quarter), 2 * FullBar];

        var score = ScoreReader.Load(song);

        Assert.Equal(starts, BarStarts(score));
        Assert.Equal(starts, BarStarts(TestSongs.RoundTrip(score)));
    }

    [Fact]
    public void AShortFirstBarWithoutTheMark_IsThePickup()
    {
        var score = ScoreReader.Load(Song(1, 4, Quarters(1, "C"), FullBarOfQuarters));

        Assert.True(score.MasterBars[0].IsAnacrusis);
        Assert.Equal([0, Quarter], BarStarts(score));
    }

    [Fact]
    public void ALongBar_GetsTheTimeSignatureOfItsLength_AndTheNextKeepsTheSongs()
    {
        byte[] song = Song(1, 4, FullBarOfQuarters, Quarters(1, "C", "D", "E", "F", "G", "A", "B"), FullBarOfQuarters);

        var score = ScoreReader.Load(song);

        Assert.Equal(["4/4", "7/4", "4/4"], Signatures(score));
        Assert.Equal([0, FullBar, FullBar + (7 * Quarter)], BarStarts(score));
    }

    [Fact]
    public void AShortLastBarAndAnEmptyBar_StayFull()
    {
        var score = ScoreReader.Load(Song(1, 4, FullBarOfQuarters, "", Quarters(1, "C")));

        Assert.Equal(["4/4", "4/4", "4/4"], Signatures(score));
        Assert.False(score.MasterBars[2].IsAnacrusis);
        Assert.Equal([0, FullBar, 2 * FullBar], BarStarts(score));
    }

    [Fact]
    public void ABarThatOnlyOnePartFillsShort_StaysAsLongAsItsSignature()
    {
        string bars = $"<measure number=\"1\">{Divisions(1)}{FullBarOfQuarters}</measure><measure number=\"2\">{FullBarOfQuarters}</measure>";
        string shorter = $"<measure number=\"1\">{Divisions(1)}{Quarters(1, "C")}</measure><measure number=\"2\">{FullBarOfQuarters}</measure>";

        var score = ScoreReader.Load(TwoParts("score-partwise", Part("P1", bars) + Part("P2", shorter)));

        Assert.False(score.MasterBars[0].IsAnacrusis);
        Assert.Equal([0, FullBar], BarStarts(score));
    }

    [Fact]
    public void TheAppsOwnFile_WithAShortVoice_KeepsItsTimeSignature()
    {
        var made = TestSongs.FromAlphaTex("\\title \"T\" . :4 3.6 3.6 3.6 3.6 | 5.6 5.6 | 3.6 3.6 3.6 3.6 |");

        var score = ScoreReader.Load(MusicXmlWriter.Write(made).Bytes);

        Assert.Equal(["4/4", "4/4", "4/4"], Signatures(score));
        Assert.Equal([0, FullBar, 2 * FullBar], BarStarts(score));
    }

    private static string Time(params (string Beats, int Type)[] pairs) =>
        "<attributes><time>" + string.Concat(pairs.Select(pair => $"<beats>{pair.Beats}</beats><beat-type>{pair.Type}</beat-type>")) + "</time></attributes>";

    private static string Eighths(int count) => string.Concat(Enumerable.Repeat(Note("C", 1, "eighth"), count));

    private static byte[] CompositeSong(string firstTime, int eighths) => Song(
        2, 4, firstTime + Eighths(eighths), Eighths(eighths), Time(("4", 4)) + Eighths(8));

    [Theory]
    [InlineData("2", 4, "3", 8)]
    [InlineData("3", 8, "2", 4)]
    public void ATimeSignatureOfTwoPairs_IsAddedUp_AndSaidOnce(string firstBeats, int firstType, string secondBeats, int secondType)
    {
        byte[] song = CompositeSong(Time((firstBeats, firstType), (secondBeats, secondType)), 7);
        var warnings = new List<string>();

        var score = SongProcessor.ReadScore(song, warnings, out _);

        Assert.Equal(["7/8", "7/8", "4/4"], Signatures(score));
        Assert.Empty(BarRules.FindLengthProblems(score));
        Assert.Equal($"The time signature {firstBeats}/{firstType} + {secondBeats}/{secondType} is shown as 7/8.",
            Assert.Single(warnings, warning => warning.StartsWith("The time signature", StringComparison.Ordinal)));
    }

    [Fact]
    public void ASumInOneElement_StaysAsItIs()
    {
        var score = ScoreReader.Load(CompositeSong(Time(("3+2", 8)), 5));

        Assert.Equal(["5/8", "5/8", "4/4"], Signatures(score));
    }

}
