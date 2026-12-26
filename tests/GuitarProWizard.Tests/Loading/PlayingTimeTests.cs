using System.IO.Compression;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Tracks;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;
using MidiWriter = GuitarProWizard.Core.Export.MidiWriter;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Arpeggio times and trill speeds of Guitar Pro files, and notes that a slow strum or a grace note leaves no time.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class PlayingTimeTests
{
    private const string ArpeggioTime = "687931393";
    private const string StrumTime = "687935489";
    private const string TrillSpeed = "688062467";
    private const int QuarterTicks = 960;
    private const string FourStrings = "\\title \"T\" . \\track \"G\" \\instrument 27 :4 (0.1 0.2 0.3 0.4) r r r |";

    private static Beat FirstBeat(Score score) => score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0];

    private static Score Brushed(string alphaTex, BrushType brush, int ticks)
    {
        var score = TestSongs.FromAlphaTex(alphaTex);
        FirstBeat(score).BrushType = brush;
        FirstBeat(score).BrushDuration = ticks;
        return score;
    }

    private static string ScoreTextOf(byte[] file)
    {
        using var zip = new ZipArchive(new MemoryStream(file), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry("Content/score.gpif")!.Open());
        return reader.ReadToEnd();
    }

    /// <summary>The file with the extra property in every element of this name, as Guitar Pro writes it.</summary>
    private static byte[] WithProperty(byte[] file, string elements, string element, string id, int value)
    {
        var document = XDocument.Parse(ScoreTextOf(file));
        foreach (var found in document.Root!.Element(elements)!.Elements(element))
        {
            var properties = found.Element("XProperties");
            if (properties is null)
            {
                properties = new XElement("XProperties");
                found.Add(properties);
            }

            properties.Add(new XElement("XProperty", new XAttribute("id", id), new XElement("Int", value)));
        }

        using var stream = new MemoryStream();
        stream.Write(file);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry("Content/score.gpif")!.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("Content/score.gpif").Open());
            writer.Write(document.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
        }

        return stream.ToArray();
    }

    private static Score OpenedArpeggio(int ticks)
    {
        byte[] file = TestSongs.ToGuitarProBytes(Brushed(FourStrings, BrushType.ArpeggioDown, 0));
        return ScoreReader.Load(ticks > 0 ? WithProperty(file, "Beats", "Beat", ArpeggioTime, ticks) : file);
    }

    private static List<long> Starts(Score score) =>
        [.. MidiFile.Read(new MemoryStream(MidiWriter.ToBytes(score))).GetNotes().Select(note => note.Time).Order()];

    /// <summary>The same starts as Play and the WAV have them, turned back into MIDI ticks: at 120 bpm a quarter takes 500 ms.</summary>
    private static List<long> PlayedStarts(Score score) =>
        [.. SoundTimeline.From(MidiWriter.ToBytes(score)).Events.Where(message => message.IsNoteOn)
            .Select(message => (long)Math.Round(message.Milliseconds * QuarterTicks / 500)).Order()];

    [Theory]
    [InlineData(240, 80)]
    [InlineData(0, 40)]
    public void AnArpeggio_PlaysItsStringsOneAfterTheOther(int ticks, int step)
    {
        var opened = OpenedArpeggio(ticks);

        Assert.Equal([0, step, 2 * step, 3 * step], Starts(opened));
        Assert.Equal([0, step, 2 * step, 3 * step], PlayedStarts(opened));
    }

    [Fact]
    public void AStrum_KeepsItsTime()
    {
        var opened = TestSongs.RoundTrip(Brushed(FourStrings, BrushType.BrushDown, 240));

        Assert.Equal([0, 80, 160, 240], Starts(opened));
        Assert.Contains(StrumTime, ScoreTextOf(GuitarProWriter.ToBytes(opened)), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(240, 240)]
    [InlineData(0, 120)]
    public void AnOpenedArpeggio_IsSavedWithoutARefusal_AsTheTimeOfAnArpeggio(int ticks, int expected)
    {
        using var folder = new TempFolder("arpeggio");
        string path = Path.Combine(folder.Path, "arpeggio.gp");

        string problem = new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false)
            .Save(OpenedArpeggio(ticks), path, null, out _);

        Assert.Equal("", problem);
        string text = ScoreTextOf(File.ReadAllBytes(path));
        Assert.Contains(ArpeggioTime, text, StringComparison.Ordinal);
        Assert.DoesNotContain(StrumTime, text, StringComparison.Ordinal);
        Assert.Equal(expected, FirstBeat(ScoreReader.LoadFile(path)).BrushDuration);
    }

    private static Score ShortChord()
    {
        return Brushed("\\title \"T\" . \\track \"G\" \\instrument 27 :32 (0.1 0.2 0.3 0.4 0.5 0.6) r r r r r r r |", BrushType.BrushDown, 480);
    }

    private static Score DeadChord()
    {
        var score = Brushed("\\title \"T\" . \\track \"G\" \\instrument 27 :4 (0.1 0.2 0.3 0.4 0.5 0.6) r r r |", BrushType.BrushDown, 480);
        foreach (var note in FirstBeat(score).Notes)
        {
            note.IsDead = true;
        }

        return score;
    }

    private static Score BeforeAGrace() =>
        TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" \\instrument 27 :32 3.1 5.1{gr} :4 7.1 r r |");

    private static Score SongOf(string name) => name switch
    {
        "short chord" => ShortChord(),
        "dead chord" => DeadChord(),
        _ => BeforeAGrace(),
    };

    [Theory]
    [InlineData("short chord")]
    [InlineData("dead chord")]
    [InlineData("before a grace")]
    public void EveryNoteStopsAfterItStarts_InTheFileAndWhilePlaying(string song)
    {
        byte[] midi = MidiWriter.ToBytes(SongOf(song));

        var sounding = new Dictionary<(int Channel, int Key), long>();
        foreach (var timed in MidiFile.Read(new MemoryStream(midi)).GetTimedEvents())
        {
            if (timed.Event is NoteOnEvent on && on.Velocity > 0)
            {
                sounding.Add((on.Channel, on.NoteNumber), timed.Time);
            }
            else if (timed.Event is NoteEvent off)
            {
                Assert.True(sounding.Remove((off.Channel, off.NoteNumber), out long start), "a stop without a start");
                Assert.True(timed.Time > start);
            }
        }

        Assert.Empty(sounding);
        var playing = new Dictionary<(int Channel, int Key), double>();
        foreach (var message in SoundTimeline.From(midi).Events.Where(message => message.IsNoteOn || message.IsNoteOff))
        {
            if (message.IsNoteOn)
            {
                playing.Add((message.Channel, message.Data1), message.Milliseconds);
            }
            else
            {
                Assert.True(playing.Remove((message.Channel, message.Data1), out double start), "a stop without a start");
                Assert.True(message.Milliseconds > start);
            }
        }

        Assert.Empty(playing);
    }

    // The speeds are put into the file note by note in the order the file has them: tracks, bars, voices, also a tied note.
    [Fact]
    public void EveryTrillKeepsItsOwnSpeed_InAllTracksBarsAndVoices()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" \\instrument 27 \\voice :4 5.1 r r 5.1 | -.1 r r r | \\voice :4 5.3 r r r | 5.3 r r r | "
            + "\\track \"B\" \\instrument 27 :4 5.2 r r r | 5.2 r r r |");
        Duration[] speeds = [Duration.Eighth, Duration.Sixteenth, Duration.ThirtySecond, Duration.SixtyFourth];
        var written = ScoreFacts.AllNotes(score).Select((note, index) => (Note: note, Speed: speeds[index % speeds.Length])).ToList();
        foreach (var (note, speed) in written)
        {
            note.TrillValue = note.RealValue + 2;
            note.TrillSpeed = speed;
        }

        var saved = ScoreReader.Load(GuitarProWriter.ToBytes(score));

        Assert.Equal(7, written.Count);
        Assert.Contains(written, entry => entry.Note.IsTieDestination);
        Assert.Equal(written.Select(entry => entry.Speed), ScoreFacts.AllNotes(saved).Select(note => note.TrillSpeed));
    }

    [Theory]
    [InlineData(30, 16)]
    [InlineData(240, 2)]
    [InlineData(75, 8)]
    public void ATrillPlaysAtTheSpeedOfTheFile_AlsoAfterASave(int ticks, int notes)
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"G\" \\instrument 27 :4 5.1 r r r |");
        var note = FirstBeat(score).Notes[0];
        note.TrillValue = note.RealValue + 2;
        note.TrillSpeed = Duration.Sixteenth;
        byte[] file = WithProperty(TestSongs.ToGuitarProBytes(score), "Notes", "Note", TrillSpeed, ticks);

        var opened = ScoreReader.Load(file);
        var saved = ScoreReader.Load(GuitarProWriter.ToBytes(opened));

        Assert.Equal(notes, Starts(opened).Count);
        Assert.Equal(notes, Starts(saved).Count);
    }
}
