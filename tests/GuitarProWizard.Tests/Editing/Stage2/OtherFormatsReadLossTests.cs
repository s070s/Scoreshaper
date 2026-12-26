using System.Text;
using AlphaTab.Model;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>
/// SS-ED2-READ-LOSS: songs made by the test in other formats (MIDI, Guitar Pro 3 and 4, MusicXML) are opened the way the Editor opens them and saved as Guitar Pro;
/// every mark that alphaTab read on opening is still there in the saved file (the save also refuses a song that loses one). Stage 2 adds no reader: MIDI has no
/// marks, and what alphaTab reads of the other formats is what is checked. Guitar Pro 5 is not made here: nothing in the app or alphaTab writes it.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class OtherFormatsReadLossTests : IDisposable
{
    private const string Plain = "\\title \"T\" . \\track \"G\" :4 5.6 6.6 7.6 8.6 | 5.6 6.6 7.6 8.6 |";

    private const string MusicXml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><score-partwise version=\"3.1\"><part-list><score-part id=\"P1\"><part-name>Guitar</part-name></score-part></part-list>" +
        "<part id=\"P1\"><measure number=\"1\"><attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>" +
        "<direction placement=\"above\"><direction-type><words>riff</words></direction-type></direction>" +
        "<harmony><root><root-step>A</root-step></root><kind text=\"m\">minor</kind></harmony>" +
        "<note><pitch><step>A</step><octave>3</octave></pitch><duration>1</duration><type>quarter</type><lyric><syllabic>single</syllabic><text>la</text></lyric>" +
        "<notations><articulations><accent/></articulations><technical><hammer-on type=\"start\">1</hammer-on><bend><bend-alter>2</bend-alter></bend></technical></notations></note>" +
        "<note><pitch><step>B</step><octave>3</octave></pitch><duration>1</duration><type>quarter</type><notations><technical><hammer-on type=\"stop\"/><harmonic/></technical></notations></note>" +
        "<note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type><notations><articulations><staccato/></articulations></notations></note>" +
        "<note><pitch><step>D</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note></measure></part></score-partwise>";

    private readonly TempFolder folder = new("readloss");

    public void Dispose() => folder.Dispose();

    /// <summary>Every mark of the song that stage 2 checks and that these files can hold, as lines of "bar.beat what".</summary>
    private static List<string> Marks(Score score)
    {
        var marks = new List<string>();
        foreach (var beat in score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats))
        {
            string at = $"{beat.Voice.Bar.Index + 1}.{beat.Index + 1}";
            AddIf(marks, !string.IsNullOrEmpty(beat.Text), $"{at} text {beat.Text}");
            AddIf(marks, !string.IsNullOrEmpty(beat.Chord?.Name), $"{at} chord {beat.Chord?.Name}");
            AddIf(marks, beat.Lyrics is { Count: > 0 } && beat.Lyrics.Any(line => line.Length > 0), $"{at} lyrics {string.Join("|", beat.Lyrics ?? [])}");
            AddIf(marks, beat.Vibrato != VibratoType.None, $"{at} beat vibrato {beat.Vibrato}");
            foreach (var note in beat.Notes)
            {
                AddIf(marks, note.IsPalmMute, $"{at} palm mute");
                AddIf(marks, note.IsLetRing, $"{at} let ring");
                AddIf(marks, note.IsHammerPullOrigin, $"{at} hammer-on or pull-off");
                AddIf(marks, note.IsStaccato, $"{at} staccato");
                AddIf(marks, note.Accentuated != AccentuationType.None, $"{at} accent {note.Accentuated}");
                AddIf(marks, note.SlideOutType != SlideOutType.None || note.SlideInType != SlideInType.None, $"{at} slide {note.SlideInType} {note.SlideOutType}");
                AddIf(marks, note.HarmonicType != HarmonicType.None, $"{at} harmonic {note.HarmonicType}");
                AddIf(marks, note.HasBend, $"{at} bend {string.Join(",", note.BendPoints?.Select(point => $"{point.Offset}:{point.Value}") ?? [])}");
                AddIf(marks, note.Vibrato != VibratoType.None, $"{at} note vibrato {note.Vibrato}");
            }
        }

        return marks;
    }

    private static void AddIf(List<string> marks, bool condition, string mark)
    {
        if (condition)
        {
            marks.Add(mark.Trim());
        }
    }

    /// <summary>Opens the file as the Editor does, saves it as Guitar Pro and returns the marks read on opening and in the saved file.</summary>
    private (List<string> Opened, List<string> Saved) OpenAndSave(string name, byte[] bytes)
    {
        string path = Path.Combine(folder.Path, name);
        File.WriteAllBytes(path, bytes);
        var opened = EditorSongs.Open(path, "", folder.Path);
        Assert.True(opened.Song is not null, opened.Message);

        string target = Path.Combine(folder.Path, name + ".gp");
        string problem = new SongSaver(null, null, null, false).Save(opened.Song!.Score, target, null, out _);
        Assert.Equal("", problem);

        return (Marks(opened.Song.Score), Marks(ScoreReader.LoadFile(target)));
    }

    private static string Quarter(string step) => $"<note><pitch><step>{step}</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note>";

    /// <summary>One bar of four quarters for each mark, which stands before the first of them.</summary>
    private static byte[] LoudnessSong(params string[] marks)
    {
        const string Start = "<attributes><divisions>1</divisions><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>";
        var measures = marks.Select((mark, index) => $"<measure number=\"{index + 1}\">{(index == 0 ? Start : "")}<direction><direction-type><dynamics><{mark}/></dynamics></direction-type></direction>" +
            Quarter("C") + Quarter("D") + Quarter("E") + Quarter("F") + "</measure>");
        return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><score-partwise version=\"3.1\"><part-list><score-part id=\"P1\"><part-name>Guitar</part-name></score-part></part-list>" +
            $"<part id=\"P1\">{string.Concat(measures)}</part></score-partwise>");
    }

    private static List<DynamicValue> LoudnessOf(Score score) =>
        [.. score.Tracks[0].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats).Select(beat => beat.Dynamics)];

    private static readonly List<DynamicValue> Rounded =
    [
        DynamicValue.P, DynamicValue.P, DynamicValue.P, DynamicValue.P,
        DynamicValue.F, DynamicValue.P, DynamicValue.P, DynamicValue.P,
        DynamicValue.F, DynamicValue.P, DynamicValue.P, DynamicValue.P,
        DynamicValue.FFF, DynamicValue.FFF, DynamicValue.FFF, DynamicValue.FFF,
    ];

    private const string LoudnessSentence = "3 loudness marks became the nearest one Guitar Pro has";

    [Fact]
    public void LoudnessMarksGuitarProHasNot_BecomeTheNearestOnASave_WithOneWarning()
    {
        string path = Path.Combine(folder.Path, "loud.musicxml");
        File.WriteAllBytes(path, LoudnessSong("p", "sfz", "fp", "ffff"));
        var score = EditorSongs.Open(path, "", folder.Path).Song!.Score;
        var opened = LoudnessOf(score);
        string target = Path.Combine(folder.Path, "loud.gp");

        string problem = new SongSaver(null, null, null, false).Save(score, target, null, out string warning);

        Assert.Equal("", problem);
        Assert.Contains(LoudnessSentence, warning);
        Assert.Equal(Rounded, LoudnessOf(ScoreReader.LoadFile(target)));
        Assert.Equal(opened, LoudnessOf(score));
    }

    [Fact]
    public void ARunThatConvertsToGuitarPro_RoundsTheSameWay_AndSaysSo()
    {
        string input = Path.Combine(folder.Path, "in");
        Directory.CreateDirectory(input);
        string path = Path.Combine(input, "loud.musicxml");
        File.WriteAllBytes(path, LoudnessSong("p", "sfz", "fp", "ffff"));
        var settings = BuiltInPresets.Create(BuiltInPresets.ConvertOnlyPresetName);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(folder.Path, "out");
        settings.Output.Format = OutputFormat.GuitarPro;

        var report = new SongProcessor(settings, false, new HashSet<string>()).Process(path, "loud.musicxml", _ => { }, CancellationToken.None);

        Assert.True(report.Status == FileStatus.Success, report.Reason);
        string output = report.Parts.SelectMany(part => part.Outputs).Single(file => file.EndsWith(".gp", StringComparison.Ordinal));
        Assert.Equal(Rounded, LoudnessOf(ScoreReader.LoadFile(output)));
        Assert.Contains(report.Warnings, warning => warning.Contains(LoudnessSentence, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(4)]
    [InlineData(0)]
    public void ATremoloWithStrokesGuitarProHasNot_GetsThree(int strokes)
    {
        var score = TestSongs.FromAlphaTex(Plain);
        var picking = new TremoloPickingEffect { Marks = strokes };
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].TremoloPicking = picking;
        string target = Path.Combine(folder.Path, "tremolo.gp");

        string problem = new SongSaver(null, null, null, false).Save(score, target, null, out string warning);

        Assert.Equal("", problem);
        Assert.Contains("1 tremolo or roll got 3 strokes", warning);
        Assert.Equal(3, ScoreReader.LoadFile(target).Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].TremoloPicking!.Marks);
        Assert.Equal(strokes, picking.Marks);
    }

    [Fact]
    public void AMidiFile_HasNoMarksOfTheSong_AndIsSaved()
    {
        var score = TestSongs.FromAlphaTex(Plain);
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Text = "riff";
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[1].Lyrics = ["la"];
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[2].Notes[0].IsPalmMute = true;

        var (opened, _) = OpenAndSave("song.mid", MidiWriter.ToBytes(score));

        // Nothing of the song comes back from MIDI. The Guitar Pro save may add a let ring where MIDI note lengths overlap (its rounding of MIDI-only values): that is a gain, not a loss.
        Assert.Empty(opened);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGuitarPro3Or4File_KeepsEveryMarkAlphaTabReadsOnASave(bool isVersion4)
    {
        var (opened, saved) = OpenAndSave(isVersion4 ? "song.gp4" : "song.gp3", OldGuitarProFile.Make(isVersion4));

        Assert.Contains("1.1 text riff", opened);
        Assert.Contains("1.2 hammer-on or pull-off", opened);
        Assert.Contains("1.3 let ring", opened);
        Assert.Contains(opened, mark => mark.StartsWith(isVersion4 ? "1.4 palm mute" : "1.4 slide", StringComparison.Ordinal));
        Assert.Equal(opened, saved);
    }

    [Fact]
    public void AMusicXmlFile_KeepsEveryMarkAlphaTabReadsOnASave()
    {
        var (opened, saved) = OpenAndSave("song.musicxml", Encoding.UTF8.GetBytes(MusicXml));

        Assert.NotEmpty(opened);
        Assert.Equal(opened, saved);
    }
}

/// <summary>
/// One track of a small old song: its MIDI channel and effect channel as the file counts them (1 to 16; 10 is the drum channel), the sound of that channel and
/// the frets on the lowest string, one quarter note each. A drum channel track has no tuning, so a fret is its drum number.
/// </summary>
internal sealed record OldTrack(string Name, int Channel, int EffectChannel, int Program, params int[] Frets)
{
    /// <summary>The track's drum mark.</summary>
    public bool IsMarked { get; init; }

    /// <summary>More bits of the first byte of every note (0x02 is a dotted length in these versions, 0x40 an accent).</summary>
    public byte NoteBits { get; init; }

    /// <summary>Every beat is dotted.</summary>
    public bool IsDotted { get; init; }

    /// <summary>The track's own mark "show the tuning" (songs without it hid their tuning).</summary>
    public bool ShowsTuning { get; init; }

    /// <summary>The pitch of the lowest string; 38 is drop D.</summary>
    public int LowestString { get; init; } = 40;

    public bool IsOnDrumChannel => Channel == 10 || EffectChannel == 10;
}

/// <summary>A small Guitar Pro 3 or 4 file written by the test (nothing in the app writes these): one guitar track, two bars of four quarter notes with a text, a hammer-on, let ring and a palm mute or slide. With <see cref="OldTrack"/>s it has those tracks instead, without marks.</summary>
internal static class OldGuitarProFile
{
    private const int BarCount = 2;
    private const int NotesInBar = 4;
    private const int ChannelCount = 64;
    private const int GuitarStrings = 6;
    private const int StringNameBytes = 40;
    private const int VersionBytes = 30;
    private const byte NormalNote = 1;
    private static readonly int[] Tuning = [64, 59, 55, 50, 45, 40, 0];

    public static byte[] Make(bool isVersion4, params OldTrack[] tracks)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1);
        WriteByteSized(writer, isVersion4 ? "FICHIER GUITAR PRO v4.00" : "FICHIER GUITAR PRO v3.00", VersionBytes);
        foreach (string info in new[] { "Test", "", "", "", "", "", "", "" })
        {
            WriteIntSized(writer, info);
        }

        writer.Write(0); // no notice lines
        writer.Write((byte)0); // triplet feel
        if (isVersion4)
        {
            writer.Write(0); // lyrics: track, then five empty lines
            for (int line = 0; line < 5; line++)
            {
                writer.Write(1);
                writer.Write(0);
            }
        }

        writer.Write(120); // tempo
        writer.Write(0); // key signature
        if (isVersion4)
        {
            writer.Write((byte)0); // octave
        }

        for (int channel = 0; channel < ChannelCount; channel++)
        {
            writer.Write(tracks.FirstOrDefault(track => track.Channel == channel + 1)?.Program ?? 25); // instrument
            writer.Write(new byte[] { 104, 64, 0, 0, 0, 0, 0, 0 }); // volume, balance, chorus, reverb, phaser, tremolo and two unused
        }

        writer.Write(BarCount);
        writer.Write(Math.Max(1, tracks.Length));
        for (int bar = 0; bar < BarCount; bar++)
        {
            if (bar == 0)
            {
                writer.Write((byte)0x03); // new time signature
                writer.Write((byte)4);
                writer.Write((byte)4);
            }
            else
            {
                writer.Write((byte)0);
            }
        }

        if (tracks.Length == 0)
        {
            WriteTrack(writer, new OldTrack("Guitar", 1, 2, 25));
        }

        foreach (var track in tracks)
        {
            WriteTrack(writer, track);
        }

        for (int bar = 0; bar < BarCount; bar++)
        {
            if (tracks.Length == 0)
            {
                WriteMarkedBar(writer, isVersion4, bar);
            }

            foreach (var track in tracks)
            {
                WritePlainBar(writer, track, bar);
            }
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteMarkedBar(BinaryWriter writer, bool isVersion4, int bar)
    {
        writer.Write(NotesInBar);
        for (int beat = 0; beat < NotesInBar; beat++)
        {
            WriteBeat(writer, isVersion4, bar, beat);
        }
    }

    private static void WritePlainBar(BinaryWriter writer, OldTrack track, int bar)
    {
        writer.Write(NotesInBar);
        for (int beat = 0; beat < NotesInBar; beat++)
        {
            int index = (bar * NotesInBar) + beat;
            writer.Write((byte)(track.IsDotted ? 0x01 : 0)); // no beat extras but the dot
            writer.Write((sbyte)0); // a quarter
            writer.Write((byte)0x02); // the bit of string 6
            writer.Write((byte)(0x20 | track.NoteBits)); // the note has a type and a fret
            writer.Write(NormalNote);
            writer.Write((byte)(index < track.Frets.Length ? track.Frets[index] : 5));
        }
    }

    private static void WriteTrack(BinaryWriter writer, OldTrack track)
    {
        writer.Write((byte)((track.IsMarked ? 0x01 : 0) | (track.ShowsTuning ? 0x80 : 0))); // the drum mark and the tuning mark
        WriteByteSized(writer, track.Name, StringNameBytes);
        writer.Write(GuitarStrings);
        foreach (int pitch in Tuning.Select((pitch, index) => index == GuitarStrings - 1 ? track.LowestString : pitch))
        {
            writer.Write(track.IsOnDrumChannel ? 0 : pitch);
        }

        writer.Write(1); // port
        writer.Write(track.Channel);
        writer.Write(track.EffectChannel);
        writer.Write(24); // frets
        writer.Write(0); // capo
        writer.Write(0); // colour
    }

    private static void WriteBeat(BinaryWriter writer, bool isVersion4, int bar, int beat)
    {
        bool hasText = bar == 0 && beat == 0;
        bool hasEffects = bar == 0 && beat == 0;
        writer.Write((byte)((hasText ? 0x04 : 0) | (hasEffects ? 0x08 : 0)));
        writer.Write((sbyte)0); // a quarter
        if (hasText)
        {
            WriteIntSized(writer, "riff");
        }

        if (hasEffects)
        {
            writer.Write((byte)0x01); // vibrato
            if (isVersion4)
            {
                writer.Write((byte)0);
            }
        }

        const byte lowestString = 0x02; // the bit of string 6
        writer.Write(lowestString);
        bool hasNoteEffect = bar == 0 && beat is 1 or 2 or 3;
        writer.Write((byte)(0x20 | (hasNoteEffect ? 0x08 : 0)));
        writer.Write(NormalNote);
        writer.Write((byte)(5 + beat));
        if (hasNoteEffect)
        {
            WriteNoteEffect(writer, isVersion4, beat);
        }
    }

    private static void WriteNoteEffect(BinaryWriter writer, bool isVersion4, int beat)
    {
        const byte hammerOn = 0x02;
        const byte letRing = 0x08;
        const byte slide = 0x04;
        const byte palmMute = 0x02;
        byte first = beat switch { 1 => hammerOn, 2 => letRing, _ => isVersion4 ? (byte)0 : slide };
        writer.Write(first);
        if (isVersion4)
        {
            writer.Write(beat == 3 ? palmMute : (byte)0);
        }
    }

    private static void WriteByteSized(BinaryWriter writer, string text, int space)
    {
        writer.Write((byte)text.Length);
        writer.Write(Encoding.Latin1.GetBytes(text.PadRight(space, '\0')));
    }

    private static void WriteIntSized(BinaryWriter writer, string text)
    {
        writer.Write(text.Length + 1);
        writer.Write((byte)text.Length);
        writer.Write(Encoding.Latin1.GetBytes(text));
    }
}
