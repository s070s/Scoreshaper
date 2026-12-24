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
}
