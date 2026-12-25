using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;
using Note = AlphaTab.Model.Note;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Notes from a MusicXML file stand on their strings and keep their ties and hammer-ons; a part without tab keeps its pitches.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class MusicXmlNoteTests : IDisposable
{
    // alphaTab counts the strings from the lowest one; the file counts them from the highest.
    private const int TopString = 6;
    private const int SecondString = 5;
    private const int ThirdString = 4;

    private readonly TempFolder folder = new("xmlnote");

    public void Dispose() => folder.Dispose();

    private static string Tied(string? type) => type is null ? "" : $"<tied type=\"{type}\"/>";

    private static string Note(string step, int octave, string marks, bool isChord = false, int alter = 0) =>
        $"<note>{(isChord ? "<chord/>" : "")}<pitch><step>{step}</step><alter>{alter}</alter><octave>{octave}</octave></pitch><duration>1</duration><voice>1</voice><type>quarter</type>" +
        $"<notations>{marks}</notations></note>";

    private static string Tab(int stringNumber, int fret, string extra = "") => $"<technical><string>{stringNumber}</string><fret>{fret}</fret>{extra}</technical>";

    private static string Hammer(string type) => $"<hammer-on type=\"{type}\" number=\"1\">H</hammer-on>";

    private static byte[] Song(string attributes, params string[] measures)
    {
        string first = $"<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time>{attributes}</attributes>";
        string bars = string.Concat(measures.Select((measure, index) => $"<measure number=\"{index + 1}\">{(index == 0 ? first : "")}{measure}</measure>"));
        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"utf-8\"?><score-partwise version=\"4.0\">" +
            $"<part-list><score-part id=\"P1\"><part-name>Guitar</part-name></score-part></part-list><part id=\"P1\">{bars}</part></score-partwise>");
    }

    private static string TabStaff()
    {
        (string Step, int Octave)[] strings = [("E", 2), ("A", 2), ("D", 3), ("G", 3), ("B", 3), ("E", 4)];
        string tunings = string.Concat(strings.Select((tuning, index) =>
            $"<staff-tuning line=\"{index + 1}\"><tuning-step>{tuning.Step}</tuning-step><tuning-octave>{tuning.Octave}</tuning-octave></staff-tuning>"));
        return $"<clef><sign>TAB</sign><line>5</line></clef><staff-details><staff-lines>6</staff-lines>{tunings}</staff-details>";
    }

    /// <summary>A chord, a hammer-on from fret 5 to 7, and fret 3 of the fourth string held over the bar line.</summary>
    private static byte[] TabSong() => Song(
        TabStaff(),
        Note("G", 4, Tab(1, 3)) + Note("C", 4, Tab(2, 1), isChord: true) + Note("C", 4, Tab(3, 5, Hammer("start"))) +
            Note("D", 4, Tab(3, 7, Hammer("stop"))) + Note("F", 3, Tied("start") + Tab(4, 3)),
        Note("F", 3, Tied("stop") + Tab(4, 3)) + Note("E", 4, Tab(1, 0)) + Note("E", 4, Tab(1, 0)) + Note("E", 4, Tab(1, 0)));

    private static List<Note> Notes(Score score, int bar, int beat) => [.. score.Tracks[0].Staves[0].Bars[bar].Voices[0].Beats[beat].Notes];

    private static List<Note> AllNotes(Score score) =>
        score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();

    private static void AssertTieAndHammerOn(Score score)
    {
        Assert.True(Assert.Single(Notes(score, 1, 0)).IsTieDestination);
        var hammerStart = Assert.Single(AllNotes(score), note => note.IsHammerPullOrigin);
        Assert.Equal(5, (int)hammerStart.Fret);
    }

    private List<string> Run(byte[] song)
    {
        string input = Path.Combine(folder.Path, "in");
        Directory.CreateDirectory(input);
        string path = Path.Combine(input, "song.musicxml");
        File.WriteAllBytes(path, song);
        var settings = BuiltInPresets.Create(BuiltInPresets.ConvertOnlyPresetName);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(folder.Path, "out");
        settings.Output.Format = OutputFormat.GuitarProAndMidi;

        var report = new SongProcessor(settings, false, new HashSet<string>()).Process(path, "song.musicxml", _ => { }, CancellationToken.None);
        Assert.True(report.Status == FileStatus.Success, report.Reason);
        return report.Parts.SelectMany(part => part.Outputs).ToList();
    }

    [Fact]
    public void ARunOfATab_KeepsTheTieAsOneHeldNote_AndTheHammerOn()
    {
        var outputs = Run(TabSong());

        AssertTieAndHammerOn(ScoreReader.LoadFile(outputs.Single(path => path.EndsWith(".gp", StringComparison.Ordinal))));
        var midi = MidiFile.Read(outputs.Single(path => path.EndsWith(".mid", StringComparison.Ordinal)));
        var held = Assert.Single(midi.GetNotes(), note => (int)note.NoteNumber == 53);
        Assert.Equal(2 * 960, held.Length);
    }

    [Fact]
    public void TheEditor_ReplacesTheFretOnAUsedString_AndAnEditKeepsTheTie()
    {
        var score = ScoreReader.Load(TabSong());
        var history = new EditHistory(score);

        var result = history.Do(new SetFretCommand(new BeatPosition(0, 0, 0, 0, 0), TopString, 5));

        Assert.True(result.Success, result.Message);
        Assert.Equal([(SecondString, 1), (TopString, 5)], Notes(score, 0, 0).Select(note => ((int)note.String, (int)note.Fret)).Order());
        var reopened = TestSongs.RoundTrip(score);
        AssertTieAndHammerOn(reopened);
        Assert.False(Notes(reopened, 0, 2)[0].IsHammerPullOrigin);
    }

    [Fact]
    public void TheEditor_DeletesAndMovesOneNoteOfAChord()
    {
        var score = ScoreReader.Load(TabSong());
        var history = new EditHistory(score);
        var chord = new BeatPosition(0, 0, 0, 0, 0);

        var moved = history.Do(MoveNoteCommand.ToOtherString(chord, SecondString, ThirdString, 5));
        Assert.True(moved.Success, moved.Message);
        Assert.Equal([(ThirdString, 5), (TopString, 3)], Notes(score, 0, 0).Select(note => ((int)note.String, (int)note.Fret)).Order());
        var removed = history.Do(new RemoveNoteCommand(chord, ThirdString));

        Assert.True(removed.Success, removed.Message);
        Assert.Equal(TopString, (int)Assert.Single(Notes(score, 0, 0)).String);
    }

    [Fact]
    public void TwoStringsWithTheSamePitch_HeldTwice_KeepTheirStringsAndFrets()
    {
        string Chord(string? type) => Note("E", 4, Tied(type) + Tab(1, 0)) + Note("E", 4, Tied(type) + Tab(2, 5), isChord: true);
        string Middle() =>
            Note("E", 4, Tied("stop") + Tied("start") + Tab(1, 0)) + Note("E", 4, Tied("stop") + Tied("start") + Tab(2, 5), isChord: true);
        var score = ScoreReader.Load(Song(TabStaff(), Chord("start") + Middle() + Chord("stop")));

        var last = Notes(score, 0, 2);

        Assert.Equal([(SecondString, 5), (TopString, 0)], last.Select(note => ((int)note.String, (int)note.Fret)).Order());
        Assert.All(last, note => Assert.Equal(note.String, note.TieOrigin!.String));
    }

    [Fact]
    public void AClarinetPart_HoldsItsTiedNotesAtTheirOwnPitch()
    {
        const string attributes = "<clef><sign>G</sign><line>2</line></clef><transpose><chromatic>-2</chromatic></transpose>";
        string rests = string.Concat(Enumerable.Repeat("<note><rest/><duration>1</duration><voice>1</voice><type>quarter</type></note>", 2));
        byte[] song = Song(
            attributes,
            rests + Note("B", 4, "") + Note("D", 5, Tied("start")),
            Note("D", 5, Tied("stop")) + rests + Note("C", 5, Tied("start")),
            Note("C", 5, Tied("stop")) + rests + Note("B", 4, ""));

        var score = ScoreReader.Load(song);

        var held = AllNotes(score).Where(note => note.IsTieDestination).ToList();
        Assert.Equal([72, 70], held.Select(note => (int)note.RealValue));
        Assert.Equal([72, 70], held.Select(note => (int)note.TieOrigin!.RealValue));
    }

    private const string TrebleClef = "<clef><sign>G</sign><line>2</line></clef>";

    private static string Rests(int count) => string.Concat(Enumerable.Repeat("<note><rest/><duration>1</duration><voice>1</voice><type>quarter</type></note>", count));

    private static long[] MidiLengthsOf(Score score, int pitch) =>
        MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Where(note => (int)note.NoteNumber == pitch).Select(note => note.Length).ToArray();

    [Fact]
    public void AClarinetPart_HoldsAD5AndTenBarsLaterAC5AsOneLongNoteEach()
    {
        string[] between = [.. Enumerable.Repeat(Rests(4), 10)];
        string[] measures =
        [
            Rests(3) + Note("D", 5, Tied("start")),
            Note("D", 5, Tied("stop")) + Rests(3),
            .. between,
            Rests(3) + Note("C", 5, Tied("start")),
            Note("C", 5, Tied("stop")) + Rests(3),
        ];

        var score = ScoreReader.Load(Song(TrebleClef + "<transpose><chromatic>-2</chromatic></transpose>", measures));

        Assert.Equal([2 * 960L], MidiLengthsOf(score, 72));
        Assert.Equal([2 * 960L], MidiLengthsOf(score, 70));
    }

    [Theory]
    [InlineData("<transpose><chromatic>0</chromatic><octave-change>-1</octave-change></transpose>", 28)]
    [InlineData("", 40)]
    public void APartAnOctaveLower_OrWithoutAShift_HoldsItsTiedNote(string transpose, int sounding)
    {
        var score = ScoreReader.Load(Song(
            "<clef><sign>F</sign><line>4</line></clef>" + transpose,
            Rests(3) + Note("E", 2, Tied("start")),
            Note("E", 2, Tied("stop")) + Rests(3)));

        var held = Assert.Single(AllNotes(score), note => note.IsTieDestination);
        Assert.Equal(sounding, (int)held.RealValue);
        Assert.Equal(sounding, (int)held.TieOrigin!.RealValue);
        Assert.Equal([2 * 960L], MidiLengthsOf(score, sounding));
    }

    [Fact]
    public void ATieFromVoice1ToVoice2_Stays()
    {
        string inVoice2 = "<backup><duration>4</duration></backup>" + Note("D", 4, Tied("stop")).Replace("<voice>1</voice>", "<voice>2</voice>");
        var score = ScoreReader.Load(Song(TrebleClef, Rests(3) + Note("D", 4, Tied("start")), Rests(4) + inVoice2));

        var held = Assert.Single(AllNotes(score), note => note.IsTieDestination);
        Assert.Equal(62, (int)held.RealValue);
        Assert.NotEqual(held.TieOrigin!.Beat.Voice.Index, held.Beat.Voice.Index);
        Assert.Equal([2 * 960L], MidiLengthsOf(score, 62));
    }

    [Fact]
    public void ATiedElementWithANumber_HoldsItsNote()
    {
        static string Numbered(string type) => $"<tied type=\"{type}\" number=\"1\"/>";
        var score = ScoreReader.Load(Song(
            TrebleClef + "<transpose><chromatic>-2</chromatic></transpose>",
            Rests(3) + Note("D", 5, Numbered("start")),
            Note("D", 5, Numbered("stop")) + Rests(3)));

        Assert.Equal([2 * 960L], MidiLengthsOf(score, 72));
    }

    private static byte[] CircledStringSong(string technical) =>
        Song("<clef><sign>G</sign><line>2</line></clef>", Note("E", 5, technical) + Note("C", 4, "") + Note("C", 4, "") + Note("C", 4, ""));

    [Theory]
    [InlineData("<technical><string>1</string></technical>")]
    [InlineData("<technical><string>1</string><fret>3</fret></technical>")]
    public void ACircledStringNumberWithoutTab_KeepsThePitch_AndTheSongRunsPlaysAndSaves(string technical)
    {
        byte[] song = CircledStringSong(technical);
        string opened = Path.Combine(folder.Path, "opened.musicxml");
        File.WriteAllBytes(opened, song);
        var editor = EditorSongs.Open(opened, "", folder.Path);
        Assert.True(editor.Song is not null, editor.Message);
        var score = editor.Song!.Score;

        Assert.Equal(76, (int)Notes(score, 0, 0)[0].RealValue);
        Assert.NotEmpty(MidiWriter.ToBytes(score));
        string saved = Path.Combine(folder.Path, "saved.gp");
        Assert.Equal("", new SongSaver(null, null, null, false).Save(score, saved, null, out _));
        Assert.Equal(76, (int)Notes(ScoreReader.LoadFile(saved), 0, 0)[0].RealValue);
        Assert.Equal([".gp", ".mid"], Run(song).Select(path => Path.GetExtension(path)).Order());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheAppsOwnFile_ComesBackWithItsHammerOnAndPullOff(bool isCompressed)
    {
        var original = TestSongs.FromAlphaTex("\\title \"T\" . :4 5.3{h} 7.3 7.3{h} 5.3 |");
        byte[] written = MusicXmlWriter.Write(original).Bytes;

        var read = ScoreReader.Load(isCompressed ? MusicXmlWriter.ToCompressedBytes(written) : written);

        Assert.Equal([true, false, true, false], AllNotes(read).Select(note => note.IsHammerPullOrigin));
    }
}
