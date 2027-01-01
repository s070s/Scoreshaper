using System.Diagnostics;
using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using Melanchall.DryWetMidi.Common;
using MeltySynth;
using Xunit.Abstractions;
using Dry = Melanchall.DryWetMidi.Core;

namespace GuitarProWizard.Tests.Playback;

/// <summary>
/// The sampled sound, checked without a sound device: a short song is rendered to arrays with the bank that comes with the app (about 30 MB, loaded once for
/// the whole class). What reaches the speakers is the same synth, so length, silence, clipping, Stop all sound and memory are all visible here.
/// </summary>
public sealed class SampledEngineTests(ITestOutputHelper output, SampledEngineTests.BankFixture fixture) : IClassFixture<SampledEngineTests.BankFixture>
{
    private const int TicksPerQuarter = 480;
    private const int TailMilliseconds = 500;
    private const long MostExtraBytes = 150L * 1024 * 1024;

    /// <summary>The bank is read once and shared by the tests of this class.</summary>
    public sealed class BankFixture
    {
        public BankFixture()
        {
            Bank = SampledSynth.LoadBank(RepositoryFile.Path("release", "Sounds", "GeneralUser-GS.sf2"));
        }

        public SoundFont Bank { get; }
    }

    private readonly SoundFont bank = fixture.Bank;

    private static Dry.NoteOnEvent On(int key, int velocity, int channel) => new((SevenBitNumber)key, (SevenBitNumber)velocity) { Channel = (FourBitNumber)channel };

    [Fact]
    public void AFullBand_KeepsAHundredNotesSounding()
    {
        var synth = new SampledSynth(bank, 44100);
        foreach (int channel in Enumerable.Range(0, 4))
        {
            foreach (int key in Enumerable.Range(40, 25))
            {
                synth.Send(SoundEvent.Of(0, 0, SoundEvent.NoteOnKind, channel, key, 100).Packed);
            }
        }

        synth.Render(new float[512], new float[512]);

        Assert.True(synth.ActiveVoiceCount >= 100, $"{synth.ActiveVoiceCount} voices");
    }

    private static Dry.NoteOffEvent Off(int key, int channel) => new((SevenBitNumber)key, (SevenBitNumber)0) { Channel = (FourBitNumber)channel };

    /// <summary>Two seconds at 120 beats a minute: a piano chord, then a bass note, with drums on channel 10 (index 9) beside them.</summary>
    private static SoundTimeline ShortSong()
    {
        var events = new List<(long Tick, Dry.MidiEvent Event)>
        {
            (0, new Dry.ProgramChangeEvent((SevenBitNumber)0) { Channel = (FourBitNumber)0 }),
            (0, new Dry.ProgramChangeEvent((SevenBitNumber)33) { Channel = (FourBitNumber)1 }),
            (0, On(60, 100, 0)), (0, On(64, 100, 0)), (0, On(67, 100, 0)), (0, On(36, 110, 9)),
            (480, Off(60, 0)), (480, Off(64, 0)), (480, Off(67, 0)), (480, Off(36, 9)),
            (480, On(40, 100, 1)), (480, On(38, 100, 9)),
            (960, Off(40, 1)), (960, Off(38, 9)),
        };
        var music = new Dry.TrackChunk();
        long previous = 0;
        foreach ((long tick, Dry.MidiEvent midiEvent) in events)
        {
            midiEvent.DeltaTime = tick - previous;
            previous = tick;
            music.Events.Add(midiEvent);
        }

        var tempo = new Dry.TrackChunk(new Dry.SetTempoEvent(500_000));
        using var stream = new MemoryStream();
        new Dry.MidiFile(tempo, music) { TimeDivision = new Dry.TicksPerQuarterNoteTimeDivision(TicksPerQuarter) }.Write(stream);
        return SoundTimeline.From(stream.ToArray());
    }

    [Fact]
    public void RenderSong_ShortSong_HasTheRightLength_IsNotSilent_AndDoesNotClip()
    {
        var synth = new SampledSynth(bank);
        SoundTimeline timeline = ShortSong();

        RenderedSound sound = synth.RenderSong(timeline, TailMilliseconds);

        int expected = (int)Math.Ceiling((timeline.LengthMilliseconds + TailMilliseconds) * synth.SampleRate / 1000.0);
        Assert.Equal(expected, sound.Left.Length);
        Assert.Equal(expected, sound.Right.Length);
        Assert.Equal(1000, timeline.LengthMilliseconds, 0.5);
        Assert.True(Rms(sound.Left) > 0.001, "left channel is silent");
        Assert.True(Rms(sound.Right) > 0.001, "right channel is silent");
        Assert.True(sound.Peak < 1.0f, $"the sound clips (peak {sound.Peak})");
        output.WriteLine($"peak {sound.Peak:0.000}, length {sound.Left.Length} samples at {sound.SampleRate} Hz");
    }

    [Fact]
    public void RenderSong_TheNotesComeAtTheirTimes_SoTheTailAfterTheLastNoteIsQuieter()
    {
        var synth = new SampledSynth(bank);

        RenderedSound sound = synth.RenderSong(ShortSong(), 3000);

        int firstSecond = sound.SampleRate;
        float[] playing = sound.Left[..firstSecond];
        float[] ringOut = sound.Left[^firstSecond..];
        Assert.True(Rms(playing) > Rms(ringOut) * 3, "the end of the tail should be much quieter than the first second");
    }

    [Fact]
    public void StopAll_SilencesEveryChannel_AndTheStopAllSoundMessagesDoToo()
    {
        var synth = new SampledSynth(bank);
        foreach (int channel in new[] { 0, 1, 9 })
        {
            synth.Send(SoundEvent.Of(0, 0, SoundEvent.NoteOnKind, channel, 48 + channel, 100).Packed);
        }

        Render(synth, 1000);
        Assert.True(synth.ActiveVoiceCount > 0);

        synth.StopAll();
        Render(synth, 1000);
        Assert.Equal(0, synth.ActiveVoiceCount);

        // The messages the app sends for Stop all sound release the notes of every channel: after a moment nothing sounds.
        foreach (int channel in new[] { 0, 1, 9 })
        {
            synth.Send(SoundEvent.Of(0, 0, SoundEvent.NoteOnKind, channel, 48 + channel, 100).Packed);
        }

        Render(synth, 200);
        Assert.True(synth.ActiveVoiceCount > 0);
        foreach (int message in MidiLiveSound.StopEverything())
        {
            synth.Send(message);
        }

        Render(synth, 8000);
        Assert.Equal(0, synth.ActiveVoiceCount);
    }

    [Fact]
    public void Send_AMessageTheSynthIgnores_DoesNotThrow()
    {
        var synth = new SampledSynth(bank);

        synth.Send(SoundEvent.Of(0, 0, SoundEvent.ChannelPressureKind, 0, 50, 0).Packed);
        synth.Send(SoundEvent.Of(0, 0, SoundEvent.NotePressureKind, 0, 60, 50).Packed);

        Assert.Equal(0, synth.ActiveVoiceCount);
    }

    [Fact]
    public void LoadingTheBankAndRendering_UseUnder150MegabytesMore()
    {
        string path = RepositoryFile.Path("release", "Sounds", "GeneralUser-GS.sf2");
        long managedBefore = Settle();
        long workingBefore = Process.GetCurrentProcess().WorkingSet64;

        SoundFont loaded = SampledSynth.LoadBank(path);
        var synth = new SampledSynth(loaded);
        RenderedSound sound = synth.RenderSong(ShortSong(), TailMilliseconds);

        long managedAfter = Settle();
        long workingAfter = Process.GetCurrentProcess().WorkingSet64;
        GC.KeepAlive(loaded);
        GC.KeepAlive(synth);
        GC.KeepAlive(sound);
        long managedExtra = managedAfter - managedBefore;
        long workingExtra = workingAfter - workingBefore;
        output.WriteLine($"extra managed memory {managedExtra / 1048576.0:0.0} MB, extra working set {workingExtra / 1048576.0:0.0} MB (bank file {new FileInfo(path).Length / 1048576.0:0.0} MB)");
        Assert.True(managedExtra < MostExtraBytes, $"managed memory grew {managedExtra} bytes");
        Assert.True(workingExtra < MostExtraBytes, $"working set grew {workingExtra} bytes");
    }

    [Fact]
    public void ProblemOf_TheBuiltInBank_IsNone()
    {
        Assert.Equal("", SampledSynth.ProblemOf(RepositoryFile.Path("release", "Sounds", "GeneralUser-GS.sf2")));
    }

    [Fact]
    public void ProblemOf_ARefusedFile_SaysWhyInAPlainSentence()
    {
        using var temp = new TempFolder("bank");
        string noise = Path.Combine(temp.Path, "noise.sf2");
        File.WriteAllBytes(noise, new byte[5000]);
        string cutShort = Path.Combine(temp.Path, "cut.sf2");
        File.WriteAllBytes(cutShort, File.ReadAllBytes(RepositoryFile.Path("release", "Sounds", "GeneralUser-GS.sf2")).AsSpan(0, 3000).ToArray());
        string notABank = Path.Combine(temp.Path, "song.mid");
        File.WriteAllBytes(notABank, [1, 2, 3]);

        Assert.Equal(SoundBankFile.NotABankSentence, SampledSynth.ProblemOf(noise));
        Assert.Equal(SoundBankFile.NotABankSentence, SampledSynth.ProblemOf(cutShort));
        Assert.Equal(SoundBankFile.NotABankSentence, SampledSynth.ProblemOf(notABank));
        Assert.Equal(SoundBankFile.MissingSentence, SampledSynth.ProblemOf(Path.Combine(temp.Path, "gone.sf2")));
        Assert.Equal(SoundBankFile.NotABankSentence, SampledSynth.ProblemOf(""));
    }

    [Theory]
    [InlineData(80, 20, 1, false)]
    [InlineData(80, 20, 3, false)]
    [InlineData(50, 50, 1, true)]
    [InlineData(20, 80, 1, true)]
    [InlineData(80, 20, 0, true)]
    public void ProblemOf_ALoopThatEndsBeforeItStarts_RefusesTheBank(int startLoop, int endLoop, int loopMode, bool isAccepted)
    {
        using var temp = new TempFolder("bank-loop");
        string path = Path.Combine(temp.Path, "loop.sf2");
        TinyBank.Write(path, startLoop, endLoop, loopMode);

        Assert.Equal(isAccepted ? "" : SoundBankFile.NotABankSentence, SampledSynth.ProblemOf(path));
    }

    [Fact]
    public void StreamFailureSentence_BlamesTheChosenBankForAnErrorThatIsNotTheDevices()
    {
        Exception index = Record.Exception(() => Array.Empty<float>()[0])!;
        // AUDCLNT_E_DEVICE_INVALIDATED: the headphones were unplugged.
        Exception device = System.Runtime.InteropServices.Marshal.GetExceptionForHR(unchecked((int)0x88890004))!;

        string indexError = SampledSynth.StreamFailureSentence(index, usesChosenBank: true);
        string deviceError = SampledSynth.StreamFailureSentence(device, usesChosenBank: true);
        string builtInError = SampledSynth.StreamFailureSentence(index, usesChosenBank: false);

        Assert.StartsWith("The sound bank you chose could not be read", indexError);
        Assert.StartsWith("ScoreShaper's sound could not reach your speakers", deviceError);
        Assert.Equal(deviceError, builtInError);
    }

    [Fact]
    public void SoundBankFile_AcceptsTheHeaderOfASoundBank_InAnyLetterCase()
    {
        using var temp = new TempFolder("bank");
        string upper = Path.Combine(temp.Path, "BANK.SF2");
        byte[] header = [.. "RIFF"u8, 0, 0, 0, 0, .. "sfbk"u8];
        File.WriteAllBytes(upper, header);
        string wrongKind = Path.Combine(temp.Path, "wave.sf2");
        File.WriteAllBytes(wrongKind, [.. "RIFF"u8, 0, 0, 0, 0, .. "WAVE"u8]);

        Assert.Equal("", SoundBankFile.Problem(upper));
        Assert.Equal(SoundBankFile.NotABankSentence, SoundBankFile.Problem(wrongKind));
    }

    private static void Render(SampledSynth synth, int milliseconds)
    {
        int samples = synth.SampleRate * milliseconds / 1000;
        synth.Render(new float[samples], new float[samples]);
    }

    private static double Rms(float[] samples) => Math.Sqrt(samples.Sum(sample => (double)sample * sample) / samples.Length);

    private static long Settle()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        return GC.GetTotalMemory(forceFullCollection: true);
    }
}

/// <summary>Writes the smallest sound bank MeltySynth reads: one preset with one instrument that plays one sample, looped as the test says.</summary>
internal static class TinyBank
{
    private const int SampleCount = 200;
    private const int SampleEnd = 100;
    private const short SampleModesGenerator = 54;
    private const short SampleIdGenerator = 53;
    private const short InstrumentGenerator = 41;

    public static void Write(string path, int startLoop, int endLoop, int loopMode = 1)
    {
        byte[] info = List("INFO", Chunk("ifil", Words(2, 1)));
        byte[] samples = List("sdta", Chunk("smpl", new byte[SampleCount * sizeof(short)]));
        byte[] parameters = List(
            "pdta",
            Chunk("phdr", [.. PresetHeader("One", 0), .. PresetHeader("EOP", 1)]),
            Chunk("pbag", Words(0, 0, 1, 0)),
            Chunk("pmod", new byte[10]),
            Chunk("pgen", Words(InstrumentGenerator, 0, 0, 0)),
            Chunk("inst", [.. Name("One"), .. Words(0), .. Name("EOI"), .. Words(1)]),
            Chunk("ibag", Words(0, 0, 2, 0)),
            Chunk("imod", new byte[10]),
            Chunk("igen", Words(SampleModesGenerator, (short)loopMode, SampleIdGenerator, 0, 0, 0)),
            Chunk("shdr", [.. SampleHeader("One", startLoop, endLoop), .. new byte[46]]));
        File.WriteAllBytes(path, Chunk("RIFF", [.. "sfbk"u8, .. info, .. samples, .. parameters]));
    }

    private static byte[] Chunk(string id, byte[] content) =>
        [.. System.Text.Encoding.ASCII.GetBytes(id), .. BitConverter.GetBytes(content.Length), .. content];

    private static byte[] List(string kind, params byte[][] chunks) =>
        Chunk("LIST", [.. System.Text.Encoding.ASCII.GetBytes(kind), .. chunks.SelectMany(chunk => chunk)]);

    private static byte[] Words(params short[] values) => [.. values.SelectMany(value => BitConverter.GetBytes(value))];

    private static byte[] Name(string text) => System.Text.Encoding.ASCII.GetBytes(text.PadRight(20, '\0'));

    // Name, preset number, bank, first zone, then library, genre and morphology (all 0).
    private static byte[] PresetHeader(string name, short firstZone) => [.. Name(name), .. Words(0, 0, firstZone), .. new byte[12]];

    private static byte[] SampleHeader(string name, int startLoop, int endLoop) =>
    [
        .. Name(name),
        .. BitConverter.GetBytes(0), .. BitConverter.GetBytes(SampleEnd), .. BitConverter.GetBytes(startLoop), .. BitConverter.GetBytes(endLoop),
        .. BitConverter.GetBytes(SampledSynth.DefaultSampleRate), 60, 0, .. Words(0, 1),
    ];
}

/// <summary>Finds a file of the repository from the test's folder (the folder with GuitarProWizard.sln is the root).</summary>
internal static class RepositoryFile
{
    public static string Path(params string[] parts)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(System.IO.Path.Combine(folder.FullName, "GuitarProWizard.sln")))
        {
            folder = folder.Parent;
        }

        Assert.NotNull(folder);
        return System.IO.Path.Combine([folder.FullName, .. parts]);
    }
}
