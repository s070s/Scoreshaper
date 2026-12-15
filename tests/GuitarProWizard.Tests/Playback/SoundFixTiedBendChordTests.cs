using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Tests.Editing;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Playback;

/// <summary>
/// SS-REL-260-SOUND-A: the tied-note, bend-range and keyboard-piano chord fixes, measured on the messages the real tools and the real playback engine send
/// to the sound output (the <see cref="SoundProbe"/>), on generated songs. Each test prints its measured value as "SOUND-FIX id: value".
/// </summary>
public sealed class SoundFixTiedBendChordTests(ITestOutputHelper output)
{
    // A half note tied to a whole note across the bar line, after a half rest: 1920 + 3840 = 5760 ticks (6 quarters = 3000 ms at 120).
    private const string TiedHalfToWhole = "\\title \"T\" \\tempo 120 . :2 r :2 3.6 | :1 -.6 |";
    private const int TiedKey = 43;
    private const int WrittenTicks = 5760;
    private const int FirstPieceTicks = 1920;
    private const int Quarter = 960;
    private const double WithinMilliseconds = 10;
    private const double MillisecondsPerTick = 500.0 / Quarter;

    private static Score TiedScore() => TestSongs.FromAlphaTex(TiedHalfToWhole);

    private static List<SelectedItem> TiedNote() => [new(NoteCommandTests.Beat(0, 1), null)];

    /// <summary>The saved MIDI's note of the tied sound, and the length the playback engine really sounded it for, in ticks.</summary>
    private static (FileNote InFile, double SoundedMilliseconds) Measure(Score score)
    {
        byte[] midi = MidiWriter.ToBytes(score);
        var inFile = SoundProbe.NotesOfFile(midi).Where(note => note.Key == TiedKey).ToList();
        Assert.Single(inFile);

        var probe = new SoundProbe();
        var engine = new PlaybackEngine(probe, probe);
        probe.PlayToEnd(engine, SoundTimeline.From(midi));
        var played = probe.Notes().Where(note => note.Key == TiedKey).ToList();
        Assert.Single(played);
        return (inFile[0], played[0].LengthMilliseconds!.Value);
    }

    [Fact]
    public void Randomize_KeepsTheWholeTiedSound_InTheSavedMidiAndInTheSoundSent()
    {
        var lengths = new List<long>();
        var settingsList = new[]
        {
            (Name: "starts 30 ticks", Settings: new RandomizeSettings(StartTicks: 30), Low: WrittenTicks - 30, High: WrittenTicks + 30),
            (Name: "ends 30 ticks", Settings: new RandomizeSettings(EndTicks: 30), Low: WrittenTicks - 30, High: WrittenTicks + 30),
            (Name: "length 20 percent", Settings: new RandomizeSettings(LengthPercent: 20), Low: (int)(WrittenTicks * 0.8), High: (int)(WrittenTicks * 1.2)),
        };

        foreach (var (name, settings, low, high) in settingsList)
        {
            for (int seed = 1; seed <= 10; seed++)
            {
                var score = TiedScore();
                Assert.True(new RandomizeCommand(TiedNote(), settings, seed).Apply(score).Success);

                var (inFile, sounded) = Measure(score);

                Assert.InRange(inFile.LengthTicks, low, high);
                Assert.Equal(inFile.LengthTicks * MillisecondsPerTick, sounded, WithinMilliseconds);
                lengths.Add(inFile.LengthTicks);
            }
        }

        // A tied sound cut after its first piece would be 1920 ticks.
        Assert.True(lengths.Min() > FirstPieceTicks * 2);
        output.WriteLine($"SOUND-FIX L10-001 Randomize: tied half+whole written {WrittenTicks} ticks; after 30 runs the saved MIDI length is {lengths.Min()} to {lengths.Max()} ticks (first piece alone would be {FirstPieceTicks})");
    }

    [Fact]
    public void Quantize_WithEnds_KeepsTheWholeTiedSound_InTheSavedMidiAndInTheSoundSent()
    {
        // On the grid already: Quantize changes nothing (it says so), and the tied sound is still the whole 5760 ticks.
        var onGrid = TiedScore();
        new QuantizeCommand(TiedNote(), new QuantizeSettings(Quarter, 100, IncludeEnds: true)).Apply(onGrid);
        var (gridFile, gridSounded) = Measure(onGrid);

        // The start is 130 ticks late and the sound length is the written one: Quantize moves the sound back and its end onto the grid.
        var late = TiedScore();
        NotePerformances.Set(ScoreFacts.AllNotes(late).First(), new NotePerformance(OffsetTicks: 130));
        Assert.True(new QuantizeCommand(TiedNote(), new QuantizeSettings(Quarter, 100, IncludeEnds: true)).Apply(late).Success);
        var (lateFile, lateSounded) = Measure(late);

        // The start is 130 ticks late and the end 30 ticks early.
        var off = TiedScore();
        NotePerformances.Set(ScoreFacts.AllNotes(off).First(), new NotePerformance(OffsetTicks: 130, LengthTicks: WrittenTicks - 160));
        var (beforeFile, _) = Measure(off);
        Assert.True(new QuantizeCommand(TiedNote(), new QuantizeSettings(Quarter, 100, IncludeEnds: true)).Apply(off).Success);
        var (offFile, offSounded) = Measure(off);

        foreach (var (file, sounded) in new[] { (gridFile, gridSounded), (lateFile, lateSounded), (offFile, offSounded) })
        {
            Assert.Equal(WrittenTicks, file.LengthTicks);
            Assert.Equal(WrittenTicks * MillisecondsPerTick, sounded, WithinMilliseconds);
            Assert.Equal(0, file.StartTicks % Quarter);
        }

        Assert.Equal(WrittenTicks - 160, beforeFile.LengthTicks);
        output.WriteLine($"SOUND-FIX L10-001 Quantize: tied half+whole written {WrittenTicks} ticks; saved MIDI length {gridFile.LengthTicks} ticks on the grid, {lateFile.LengthTicks} from a late start, {offFile.LengthTicks} from a late start and early end ({beforeFile.LengthTicks} before); sounded {gridSounded:0}, {lateSounded:0}, {offSounded:0} ms for 3000 ms written");
    }

    private static EditorScreen BendScreen()
    {
        var screen = new EditorScreen(new EditorSong(TestSongs.FromAlphaTex("\\title \"T\" \\tempo 120 . :4 5.6 7.6 5.6 7.6 |"), "", SongPlace.New, [], []));
        screen.Selection.SelectBars(screen.Score, 0, 0, 0, 0);
        return screen;
    }

    private static (SoundProbe Probe, int Channel) PlayBend(int depthCents, double from)
    {
        var screen = BendScreen();
        var tool = EditorTools.Registry.ForAction(EditorAction.Bend)!;
        Assert.True(tool.Run(screen, ToolValues.Defaults(tool.Fields).With("depth", depthCents.ToString(System.Globalization.CultureInfo.InvariantCulture))).Success);

        var probe = new SoundProbe();
        var engine = new PlaybackEngine(probe, probe);
        probe.PlayToEnd(engine, SoundTimeline.From(MidiWriter.ToBytes(screen.Score)), from);
        int channel = probe.Notes()[0].Channel;
        return (probe, channel);
    }

    [Fact]
    public void Bend_SendsTheRangeMessageBeforeTheFirstBend_AndTheWheelValuesOfTheDepth()
    {
        var (probe, channel) = PlayBend(depthCents: 300, from: 0);

        var onChannel = probe.Messages.Where(message => message.Channel == channel).ToList();
        int firstBend = onChannel.FindIndex(message => message.Kind == 0xE0 && message.PitchBendValue != 8192);
        Assert.True(firstBend > 0);
        var before = onChannel.Take(firstBend).ToList();
        int rangeSelect = before.FindLastIndex(message => message.IsController(101));
        int rangeSelectLow = before.FindLastIndex(message => message.IsController(100));
        int rangeValue = before.FindLastIndex(message => message.IsController(6));
        Assert.True(rangeSelect >= 0 && rangeSelectLow >= 0 && rangeValue >= 0);
        Assert.Equal(0, before[rangeSelect].Data2);
        Assert.Equal(0, before[rangeSelectLow].Data2);
        int rangeSemitones = before[rangeValue].Data2;

        int highest = onChannel.Where(message => message.Kind == 0xE0).Max(message => message.PitchBendValue);
        int lowest = onChannel.Where(message => message.Kind == 0xE0).Min(message => message.PitchBendValue);
        double peakSemitones = (highest - 8192) / 8192.0 * rangeSemitones;
        Assert.Equal(16, rangeSemitones);
        Assert.Equal(3.0, peakSemitones, 0.05);
        Assert.Equal(8192, onChannel.Last(message => message.Kind == 0xE0).PitchBendValue);
        output.WriteLine($"SOUND-FIX L10-005 Bend range: depth 300 cents sends range message RPN 0 = {rangeSemitones} semitones before the first bend, wheel peak {highest} (lowest {lowest}) = {peakSemitones:0.00} semitones, wheel back at 8192 after the note");
    }

    [Fact]
    public void Bend_PlayedFromTheMiddleOfTheSong_StillHasTheRangeMessageOnItsChannel()
    {
        // Playing from the second note: the chase must give the channel its bend range, or the next bend would swing by the synth's own 2 semitones.
        var (probe, channel) = PlayBend(depthCents: 300, from: 600);

        var onChannel = probe.Messages.Where(message => message.Channel == channel).ToList();
        int rangeValue = onChannel.FindLastIndex(message => message.IsController(6));
        Assert.True(rangeValue >= 0, "no bend range message was sent when playing from the middle");
        Assert.Equal(16, onChannel[rangeValue].Data2);
        output.WriteLine("SOUND-FIX L10-005 Bend range from the middle: range message RPN 0 = 16 semitones sent when playing from 600 ms");
    }

    private static readonly LiveVoice Piano = new(Channel: 3, Program: 0, IsDrums: false);

    /// <summary>The app's computer-keyboard piano glue (PianoRollViewModel.PianoKeyDown and PianoKeyUp): the key's pitch goes to the live voice of the MIDI keyboard.</summary>
    private sealed class PianoKeys(SoundProbe probe, LiveKeyPlayer live)
    {
        private readonly RollComputerKeyboard keyboard = new();

        public void Down(string keyName)
        {
            if (keyboard.KeyDown(keyName) is { } pitch)
            {
                live.Play(MidiInputEvent.NoteOn(pitch, keyboard.Velocity, probe.Milliseconds), Piano);
            }
        }

        public void Up(string keyName)
        {
            if (keyboard.HeldPitchOf(keyName) is { } pitch)
            {
                live.Play(MidiInputEvent.NoteOff(pitch, probe.Milliseconds), Piano);
            }

            keyboard.KeyUp(keyName);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoPianoKeysHeldTogether_SendTwoOverlappingNoteOns_AlsoWhileTheSongPlays(bool songPlays)
    {
        var probe = new SoundProbe();
        var engine = new PlaybackEngine(probe, probe);
        var live = new LiveKeyPlayer(probe, () => engine.IsPlaying);
        var piano = new PianoKeys(probe, live);
        if (songPlays)
        {
            engine.Play(SoundTimeline.From(MidiWriter.ToBytes(TestSongs.FromAlphaTex("\\title \"T\" \\tempo 120 . :4 5.6 7.6 5.6 7.6 |"))), 0);
            probe.Advance(50, engine);
        }

        piano.Down("Z");
        probe.Advance(200, engine);
        piano.Down("X");
        probe.Advance(600, engine);
        piano.Up("Z");
        probe.Advance(200, engine);
        piano.Up("X");
        probe.Advance(100, engine);

        var chord = probe.Messages.Where(message => message.Channel == Piano.Channel && (message.IsNoteOn || message.IsNoteOff)).ToList();
        Assert.Equal(2, chord.Count(message => message.IsNoteOn));
        int secondOn = chord.FindLastIndex(message => message.IsNoteOn);
        Assert.DoesNotContain(chord.Take(secondOn), message => message.IsNoteOff);
        var notes = probe.Notes().Where(note => note.Channel == Piano.Channel).ToList();
        Assert.Equal(2, probe.MostNotesAtOnce(message => message.Channel == Piano.Channel));
        Assert.Equal(800, notes[0].LengthMilliseconds!.Value, WithinMilliseconds);
        Assert.Equal(800, notes[1].LengthMilliseconds!.Value, WithinMilliseconds);
        bool hasInstrument = probe.Messages.Any(message => message.Kind == 0xC0 && message.Channel == Piano.Channel);
        Assert.Equal(!songPlays, hasInstrument);
        output.WriteLine($"SOUND-FIX L12-004/L14-004 Keyboard piano chord (song playing: {songPlays}): 2 note-ons overlapping, {probe.MostNotesAtOnce(message => message.Channel == Piano.Channel)} notes at once, held lengths {notes[0].LengthMilliseconds:0} and {notes[1].LengthMilliseconds:0} ms for keys held 800 and 800 ms, no note-off before the second note-on");
    }
}
