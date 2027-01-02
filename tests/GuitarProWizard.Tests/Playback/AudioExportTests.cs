using GuitarProWizard.App.Sound;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;
using MeltySynth;
using Xunit.Abstractions;

namespace GuitarProWizard.Tests.Playback;

/// <summary>
/// Export as audio, checked without a window or a sound device: a short song is rendered with the app's sampled sound (the bank is read once for the class) and
/// written as WAV. The header, the length, silence, the peak and the same bytes twice are checked on the file; Stop and failures are checked on the folder.
/// </summary>
public sealed class AudioExportTests(ITestOutputHelper output, SampledEngineTests.BankFixture fixture) : IClassFixture<SampledEngineTests.BankFixture>
{
    private const string TwoBars = "\\title \"Short\" . \\tempo 120 . :4 1.6 2.6 3.6 4.6 | 5.6 4.6 3.6 2.6 |";
    private const string TwoTracks = "\\title \"Two\" . \\track \"Lead\" :4 1.6 1.6 1.6 1.6 | 2.6 2.6 2.6 2.6 | " +
        "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 0.4 0.4 0.4 | 3.4 3.4 3.4 3.4 |";
    private const double SongMilliseconds = 4000;
    private const double TailMilliseconds = 2000;
    private const double BarMilliseconds = 2000;
    private const int SamplesPerSecond = 44100;

    private static readonly string[] TwoNames = ["one.wav", "two.wav"];

    private readonly SoundFont bank = fixture.Bank;

    private static EditorScreen OpenScreen(string alphaTex) =>
        new(new EditorSong(TestSongs.FromAlphaTex(alphaTex), "", SongPlace.New, [], []));

    private static PlayStart StartOf(EditorTransport transport, bool selectedBarsOnly = false)
    {
        var (start, problem) = transport.ExportStart(selectedBarsOnly);
        Assert.True(start is not null, problem);
        return start!;
    }

    private byte[] WavOf(PlayStart start)
    {
        var messages = AudioRender.MessagesOf(start);
        RenderedSound sound = AudioRender.Render(bank, messages, AudioRender.SongMillisecondsOf(start), null, CancellationToken.None);
        return BytesOf(sound);
    }

    private static byte[] BytesOf(RenderedSound sound)
    {
        using var stream = new MemoryStream();
        WavFile.Write(stream, sound);
        return stream.ToArray();
    }

    private static void AssertWithinOne(int expected, int actual) => Assert.InRange(actual, expected - 1, expected + 1);

    private static int Int(byte[] wav, int at) => BitConverter.ToInt32(wav, at);

    private static short Short(byte[] wav, int at) => BitConverter.ToInt16(wav, at);

    private static int SamplesOf(double milliseconds) => (int)Math.Ceiling(milliseconds * SamplesPerSecond / 1000.0);

    private static short LoudestSample(byte[] wav)
    {
        int loudest = 0;
        for (int at = WavFile.HeaderLength; at + 1 < wav.Length; at += 2)
        {
            loudest = Math.Max(loudest, Math.Abs((int)Short(wav, at)));
        }

        return (short)loudest;
    }

    [Fact]
    public void ABankWithALoopThatEndsBeforeItStarts_IsRefused_AndMakesNoFile()
    {
        using var screen = OpenScreen(TwoBars);
        using var transport = new EditorTransport(screen);
        using var folder = new TempFolder("audio-loop");
        string bankPath = Path.Combine(folder.Path, "reversed.sf2");
        TinyBank.Write(bankPath, startLoop: 80, endLoop: 20);
        string path = Path.Combine(folder.Path, "One.wav");

        var result = AudioExportJob.Run(bankPath, [new AudioExportItem(path, StartOf(transport))], null, CancellationToken.None);

        Assert.Equal(SoundBankFile.ExportSentence(bankPath, false), result.Problem);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void WholeSong_IsAValidWav_WithTheRightLength_NotSilent_AndNotAbove0dB()
    {
        using var screen = OpenScreen(TwoBars);
        using var transport = new EditorTransport(screen);
        PlayStart start = StartOf(transport);

        byte[] wav = WavOf(start);

        int frames = SamplesOf(SongMilliseconds + TailMilliseconds);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(wav, 0, 4));
        Assert.Equal("WAVE", System.Text.Encoding.ASCII.GetString(wav, 8, 4));
        Assert.Equal("fmt ", System.Text.Encoding.ASCII.GetString(wav, 12, 4));
        Assert.Equal(1, Short(wav, 20));
        Assert.Equal(2, Short(wav, 22));
        Assert.Equal(44100, Int(wav, 24));
        Assert.Equal(44100 * 4, Int(wav, 28));
        Assert.Equal(4, Short(wav, 32));
        Assert.Equal(16, Short(wav, 34));
        Assert.Equal("data", System.Text.Encoding.ASCII.GetString(wav, 36, 4));
        Assert.Equal(frames * 4, Int(wav, 40));
        Assert.Equal(wav.Length - 8, Int(wav, 4));
        Assert.Equal(WavFile.HeaderLength + (frames * 4), wav.Length);
        short loudest = LoudestSample(wav);
        Assert.InRange((int)loudest, 500, short.MaxValue);
        output.WriteLine($"{wav.Length} bytes, {frames} frames, loudest sample {loudest} of {short.MaxValue}");
    }

    [Fact]
    public void TheSameSongTwice_GivesTheSameBytes()
    {
        using var screen = OpenScreen(TwoBars);
        using var transport = new EditorTransport(screen) { HasMetronome = true, HasCountIn = true };

        byte[] first = WavOf(StartOf(transport));
        byte[] second = WavOf(StartOf(transport));

        Assert.Equal(first, second);
    }

    [Fact]
    public void ASoundAbove0dB_IsMadeQuieterAsAWhole_SoItNeverClips()
    {
        var sound = new RenderedSound([2f, 1f, 0f], [-2f, 0.5f, 0f], 44100);

        byte[] wav = BytesOf(sound);

        Assert.Equal(0.5f, WavFile.GainOf(sound));
        Assert.Equal(short.MaxValue, Short(wav, WavFile.HeaderLength));
        Assert.Equal(-short.MaxValue, Short(wav, WavFile.HeaderLength + 2));
        Assert.InRange((int)Short(wav, WavFile.HeaderLength + 4), 16383, 16384);
        Assert.Equal(1f, WavFile.GainOf(new RenderedSound([0.9f], [-0.2f], 44100)));
    }

    [Fact]
    public void CountIn_AddsItsLength_AndTheMetronomeAddsClicksToTheSound()
    {
        using var screen = OpenScreen(TwoBars);
        using var transport = new EditorTransport(screen);
        byte[] plain = WavOf(StartOf(transport));
        transport.HasCountIn = true;
        PlayStart withCountIn = StartOf(transport);
        byte[] counted = WavOf(withCountIn);
        transport.HasCountIn = false;
        transport.HasMetronome = true;
        byte[] clicked = WavOf(StartOf(transport));

        AssertWithinOne(SamplesOf(SongMilliseconds + BarMilliseconds + TailMilliseconds), (counted.Length - WavFile.HeaderLength) / 4);
        Assert.Equal(plain.Length, clicked.Length);
        Assert.NotEqual(plain, clicked);
        Assert.Contains(AudioRender.MessagesOf(withCountIn), message => message.Milliseconds < BarMilliseconds && (message.Packed & 0xFF) == (SoundEvent.NoteOnKind | ClickTrack.DrumChannel));
    }

    [Fact]
    public void SelectedBars_MakeAFileOfTheirLength_WithTheNotesBeforeThemLeftOut()
    {
        using var screen = OpenScreen(TwoBars);
        screen.Selection.SelectBars(screen.Score, 0, 0, 1, 1);
        using var transport = new EditorTransport(screen);
        PlayStart start = StartOf(transport, selectedBarsOnly: true);

        var messages = AudioRender.MessagesOf(start);
        byte[] wav = WavOf(start);

        var noteOns = messages.Where(message => (message.Packed & 0xF0) == SoundEvent.NoteOnKind).ToList();
        Assert.Equal(4, noteOns.Count);
        Assert.Equal(0, noteOns[0].Milliseconds, 1);
        Assert.Contains(messages, message => (message.Packed & 0xF0) == SoundEvent.ProgramKind && message.Milliseconds == 0);
        AssertWithinOne(SamplesOf(BarMilliseconds + TailMilliseconds), (wav.Length - WavFile.HeaderLength) / 4);
    }

    [Fact]
    public void EachTrack_IsItsOwnFile_WithOnlyThatTracksNotes_AndAMutedTrackHasNoFile()
    {
        using var screen = OpenScreen(TwoTracks);
        using var transport = new EditorTransport(screen);
        using var folder = new TempFolder("audio-tracks");
        PlayStart start = StartOf(transport);
        var tracks = EditorAudioExport.AudibleTracks(screen.Score, start.SilentChunks);
        var plan = EditorAudioExport.Plan(folder.Path, "Two", eachTrack: true, tracks);
        var items = plan.Select(file => new AudioExportItem(file.Path, start with { SilentChunks = EditorAudioExport.SilentExcept(2, file.Track!.Value) })).ToList();

        var result = AudioExportJob.Run(bank, items, null, CancellationToken.None);

        Assert.Equal("", result.Problem);
        Assert.Equal(["Two - Lead.wav", "Two - Bass.wav"], result.Files.Select(Path.GetFileName));
        Assert.Equal(["Two - Bass.wav", "Two - Lead.wav"], Directory.GetFiles(folder.Path).Select(Path.GetFileName).Order());
        Assert.NotEqual(File.ReadAllBytes(plan[0].Path), File.ReadAllBytes(plan[1].Path));
        Assert.Equal(File.ReadAllBytes(plan[0].Path).Length, File.ReadAllBytes(plan[1].Path).Length);

        screen.Mixer.SetMuted(0, true);
        PlayStart muted = StartOf(transport);
        Assert.Equal([(1, "Bass")], EditorAudioExport.AudibleTracks(screen.Score, muted.SilentChunks));
    }

    [Fact]
    public void Stop_LeavesNoFileBehind_NotEvenAfterTheFirstOfTwoFilesWasMade()
    {
        using var screen = OpenScreen(TwoTracks);
        using var transport = new EditorTransport(screen);
        using var folder = new TempFolder("audio-stop");
        PlayStart start = StartOf(transport);
        var items = TwoNames.Select(name => new AudioExportItem(Path.Combine(folder.Path, name), start)).ToList();
        using var stop = new CancellationTokenSource();
        int lines = 0;

        // Stop pressed in the second file, after the first one was written under its temporary name.
        var result = AudioExportJob.Run(bank, items, line =>
        {
            if (line.StartsWith("Making file 2 of 2", StringComparison.Ordinal) && lines++ == 3)
            {
                stop.Cancel();
            }
        }, stop.Token);

        Assert.True(result.WasStopped);
        Assert.Empty(result.Files);
        Assert.Equal(AudioExportJob.StoppedSentence, result.Problem);
        Assert.Empty(Directory.GetFileSystemEntries(folder.Path));
    }

    [Fact]
    public void Stop_BeforeTheFirstFile_AndAnOldFileWithTheName_StaysAsItWas()
    {
        using var screen = OpenScreen(TwoBars);
        using var transport = new EditorTransport(screen);
        using var folder = new TempFolder("audio-stop-old");
        string path = Path.Combine(folder.Path, "Short.wav");
        File.WriteAllText(path, "old file");
        using var stop = new CancellationTokenSource();
        stop.Cancel();

        var result = AudioExportJob.Run(bank, [new AudioExportItem(path, StartOf(transport))], null, stop.Token);

        Assert.True(result.WasStopped);
        Assert.Equal("old file", File.ReadAllText(path));
        Assert.Equal([path], Directory.GetFileSystemEntries(folder.Path));
    }

    [Fact]
    public void Replace_PutsTheNewFileOverTheOldOne_AndLeavesNoTemporaryFile()
    {
        using var screen = OpenScreen(TwoBars);
        using var transport = new EditorTransport(screen);
        using var folder = new TempFolder("audio-replace");
        string path = Path.Combine(folder.Path, "Short.wav");
        File.WriteAllText(path, "old file");
        var percents = new List<string>();

        var result = AudioExportJob.Run(bank, [new AudioExportItem(path, StartOf(transport))], percents.Add, CancellationToken.None);

        Assert.Equal("", result.Problem);
        Assert.Equal([path], result.Files);
        Assert.Equal("RIFF", System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 4));
        Assert.Equal([path], Directory.GetFileSystemEntries(folder.Path));
        Assert.StartsWith("Making the sound… ", percents[0], StringComparison.Ordinal);
        Assert.Equal("Making the sound… 100%", percents[^1]);
    }

    [Fact]
    public void ASongWithNothingToHear_AFolderThatIsNotThere_AndABankThatIsMissing_AreRefusedWithASentence_AndMakeNoFile()
    {
        using var screen = OpenScreen(TwoTracks);
        using var transport = new EditorTransport(screen);
        using var folder = new TempFolder("audio-refuse");
        screen.Mixer.SetMuted(0, true);
        screen.Mixer.SetMuted(1, true);
        PlayStart allMuted = StartOf(transport);
        string path = Path.Combine(folder.Path, "Two.wav");

        var nothing = AudioExportJob.Run(bank, [new AudioExportItem(path, allMuted)], null, CancellationToken.None);
        screen.Mixer.SetMuted(0, false);
        var noFolder = AudioExportJob.Run(bank, [new AudioExportItem(Path.Combine(folder.Path, "gone", "Two.wav"), StartOf(transport))], null, CancellationToken.None);
        var noBank = AudioExportJob.Run(Path.Combine(folder.Path, "gone.sf2"), [new AudioExportItem(path, StartOf(transport))], null, CancellationToken.None);

        Assert.Equal(AudioExportJob.NothingToHearSentence, nothing.Problem);
        Assert.True(noFolder.Problem.Length > 0 && noFolder.Files.Count == 0 && !noFolder.WasStopped);
        Assert.Equal(SoundBankFile.ExportSentence(Path.Combine(folder.Path, "gone.sf2"), false), noBank.Problem);
        Assert.Empty(Directory.GetFileSystemEntries(folder.Path));
    }

    [Fact]
    public void BankProblem_NamesAMissingBankInAPlainSentence_AndIsNoneForTheBuiltInBank()
    {
        string builtIn = RepositoryFile.Path("release", "Sounds", "GeneralUser-GS.sf2");
        using var folder = new TempFolder("audio-bank");
        string gone = Path.Combine(folder.Path, "gone.sf2");

        Assert.Equal("", AudioExportJob.BankProblem(new SoundSettings(), builtIn));
        Assert.Equal(SoundBankFile.BuiltInUnusableSentence, AudioExportJob.BankProblem(new SoundSettings(), gone));
        Assert.Equal(SoundBankFile.ExportSentence(gone, false), AudioExportJob.BankProblem(new SoundSettings { BankPath = gone }, builtIn));
        string damaged = Path.Combine(folder.Path, "damaged.sf2");
        File.WriteAllBytes(damaged, [1, 2, 3]);
        Assert.Equal(SoundBankFile.BuiltInUnusableSentence, AudioExportJob.BankProblem(new SoundSettings(), damaged));
        Assert.Equal(gone, AudioExportJob.BankPathOf(new SoundSettings { BankPath = gone }, builtIn));
        Assert.Equal("Making file 2 of 3… 40%", AudioExportJob.ProgressLine(2, 3, 40));
    }

    [Theory]
    [InlineData(61)]
    [InlineData(87)]
    [InlineData(120)]
    [InlineData(126)]
    public void SelectedBars_HaveEveryNoteFromTheirFirstLine_AndNoneFromTheEndLine(int tempo)
    {
        const string bar = "1.6 2.6 3.6 4.6 |";
        for (int selected = 1; selected <= 6; selected++)
        {
            using var screen = OpenScreen($"\\tempo {tempo} . :4 {string.Join(" ", Enumerable.Repeat(bar, 8))}");
            screen.Selection.SelectBars(screen.Score, 0, 0, selected, selected);
            using var transport = new EditorTransport(screen);
            PlayStart start = StartOf(transport, selectedBarsOnly: true);

            var messages = AudioRender.MessagesOf(start);

            var noteOns = messages.Where(message => (message.Packed & 0xF0) == SoundEvent.NoteOnKind && (message.Packed >> 16) > 0).ToList();
            Assert.Equal(4, noteOns.Count);
            Assert.InRange(noteOns[0].Milliseconds, 0, 1);
            Assert.All(noteOns, message => Assert.True(message.Milliseconds < start.Until!.Value - start.Milliseconds - 1));
            Assert.All(messages, message => Assert.True(message.Milliseconds >= 0));
        }
    }

    private const string LeadAndEmpty = "\\title \"Two\" . \\track \"Lead\" :4 1.6 1.6 1.6 1.6 | \\track \"Empty\" r.1 |";
    private const int CrashKey = 49;
    private const double FadeMilliseconds = 500;

    private RenderedSound SoundOf(PlayStart start) =>
        AudioRender.Render(bank, AudioRender.MessagesOf(start), AudioRender.SongMillisecondsOf(start), null, CancellationToken.None);

    [Fact]
    public void RunningOutOfMemory_SaysTheSongIsTooLong_AndLeavesNoFile()
    {
        using var screen = OpenScreen(TwoTracks);
        using var transport = new EditorTransport(screen);
        using var folder = new TempFolder("audio-memory");
        PlayStart start = StartOf(transport);
        var items = TwoNames.Select(name => new AudioExportItem(Path.Combine(folder.Path, name), start)).ToList();

        // The second file runs out of memory, after the first one was written under its temporary name.
        var result = AudioExportJob.Run(bank, items, line =>
        {
            if (line.StartsWith("Making file 2 of 2", StringComparison.Ordinal))
            {
                throw Activator.CreateInstance<OutOfMemoryException>();
            }
        }, CancellationToken.None);

        Assert.Equal("This song is too long to make in one go. Export selected bars instead.", result.Problem);
        Assert.Empty(result.Files);
        Assert.False(result.WasStopped);
        Assert.Empty(Directory.GetFileSystemEntries(folder.Path));
    }

    [Fact]
    public void ASecondFileThatCannotBeReplaced_SaysThatOneOfTwoWasMade_AndNamesIt()
    {
        using var screen = OpenScreen(TwoBars);
        using var transport = new EditorTransport(screen);
        using var folder = new TempFolder("audio-locked");
        PlayStart start = StartOf(transport);
        var items = TwoNames.Select(name => new AudioExportItem(Path.Combine(folder.Path, name), start)).ToList();
        File.WriteAllText(items[1].Path, "old file");
        AudioExportResult result;

        using (new FileStream(items[1].Path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            result = AudioExportJob.Run(bank, items, null, CancellationToken.None);
        }

        Assert.Equal([items[0].Path], result.Files);
        Assert.EndsWith(" 1 of 2 files was made.", result.Problem, StringComparison.Ordinal);
        Assert.DoesNotContain("No file was made", result.Problem, StringComparison.Ordinal);
        Assert.Equal("old file", File.ReadAllText(items[1].Path));
        Assert.Equal(["one.wav", "two.wav"], Directory.GetFiles(folder.Path).Select(Path.GetFileName).Order());
    }

    [Fact]
    public void TheWindow_ClearsItsRunningState_AlsoWhenTheWorkThrows()
    {
        string code = Editing.AppSource.File("AudioExportWindow.xaml.cs").ReplaceLineEndings("\n");

        Assert.Matches(@"finally\s*\{[^}]*stopExport = null;\s*ShowRunning\(false\);", code);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithTheMetronomeOn_ATrackWithoutNotes_GetsNoFileOfItsOwn(bool hasCountIn)
    {
        using var screen = OpenScreen(LeadAndEmpty);
        using var transport = new EditorTransport(screen) { HasMetronome = true, HasCountIn = hasCountIn };
        using var folder = new TempFolder("audio-empty-track");
        PlayStart start = StartOf(transport);
        var items = TwoNames.Select((name, track) => new AudioExportItem(Path.Combine(folder.Path, name), start with { SilentChunks = EditorAudioExport.SilentExcept(2, track) }, IsOneTrack: true)).ToList();

        var result = AudioExportJob.Run(bank, items, null, CancellationToken.None);

        Assert.Equal("", result.Problem);
        Assert.Equal([items[0].Path], result.Files);
    }

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(false, true, false)]
    public void AMutedSong_HasAWholeFileForTheMetronomeAlone_ButNotForTheCountInAlone(bool hasMetronome, bool hasCountIn, bool isMade)
    {
        using var screen = OpenScreen(TwoBars);
        screen.Mixer.SetMuted(0, true);
        using var transport = new EditorTransport(screen) { HasMetronome = hasMetronome, HasCountIn = hasCountIn };
        using var folder = new TempFolder("audio-clicks");
        string path = Path.Combine(folder.Path, "Short.wav");

        var result = AudioExportJob.Run(bank, [new AudioExportItem(path, StartOf(transport))], null, CancellationToken.None);

        Assert.Equal(isMade ? "" : AudioExportJob.NothingToHearSentence, result.Problem);
        Assert.Equal(isMade, File.Exists(path));
    }

    [Fact]
    public void TheEditor_TellsTheJobWhichFilesHoldOneTrack()
    {
        Assert.Contains("file.Track is not null", Editing.AppSource.File("ViewModels", "EditorViewModel.Export.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void TracksInTheirOwnFiles_AreAllMadeQuieterByTheSameAmount()
    {
        using var screen = OpenScreen(TwoBars);
        using var transport = new EditorTransport(screen);
        using var folder = new TempFolder("audio-gain");
        PlayStart quiet = StartOf(transport);
        // The same chord on eight channels at once, as loud as it goes: the voices add up to more than a file can hold.
        int[] chord = [48, 52, 55, 60, 64, 67, 72, 76];
        var crowd = Enumerable.Range(0, 8).SelectMany(channel => chord.Select(key => SoundEvent.Of(0, 1, SoundEvent.NoteOnKind, channel, key, 127)));
        PlayStart loud = quiet with { Sound = quiet.Sound.With(crowd) };
        float loudPeak = SoundOf(loud).Peak;
        Assert.True(loudPeak > 1.2f, $"The loud track's peak is only {loudPeak}.");
        short quietAlone = LoudestSample(WavOf(quiet));
        AudioExportItem[] items = [new(Path.Combine(folder.Path, "quiet.wav"), quiet), new(Path.Combine(folder.Path, "loud.wav"), loud)];

        var result = AudioExportJob.Run(bank, items, null, CancellationToken.None);

        Assert.Equal("", result.Problem);
        AssertWithinOne((int)Math.Round(quietAlone / loudPeak), LoudestSample(File.ReadAllBytes(items[0].Path)));
        Assert.Equal(short.MaxValue, LoudestSample(File.ReadAllBytes(items[1].Path)));
    }

    [Fact]
    public void ACrashOnTheLastBeat_FadesToSilenceOverTheLastHalfSecond_AndNothingBeforeItChanges()
    {
        using var screen = OpenScreen(TwoBars);
        using var transport = new EditorTransport(screen);
        PlayStart plain = StartOf(transport);
        // A crash cymbal on the last beat.
        SoundEvent[] crash =
        [
            SoundEvent.Of(SongMilliseconds - 500, 1, SoundEvent.NoteOnKind, ClickTrack.DrumChannel, CrashKey, 127),
            SoundEvent.Of(SongMilliseconds, 1, SoundEvent.NoteOffKind, ClickTrack.DrumChannel, CrashKey, 0),
        ];
        PlayStart start = plain with { Sound = plain.Sound.With(crash) };
        var messages = AudioRender.MessagesOf(start);
        double song = AudioRender.SongMillisecondsOf(start);

        RenderedSound sound = SoundOf(start);
        // The same sound with a later end, so its fade comes later: this is how the first file sounds without one.
        RenderedSound longer = AudioRender.Render(bank, messages, song + FadeMilliseconds, null, CancellationToken.None);

        int end = sound.Left.Length;
        int beforeTheFade = end - SamplesOf(FadeMilliseconds);
        int justBeforeTheEnd = end - SamplesOf(10);
        Assert.Equal(longer.Left[..beforeTheFade], sound.Left[..beforeTheFade]);
        Assert.Equal(longer.Right[..beforeTheFade], sound.Right[..beforeTheFade]);
        float ringing = longer.Left[justBeforeTheEnd..end].Max(sample => Math.Abs(sample));
        Assert.True(ringing > 0, "The crash should still sound at the end of the file.");
        Assert.True(sound.Left[justBeforeTheEnd..].Max(sample => Math.Abs(sample)) <= ringing * 0.03f);
        Assert.Equal((0f, 0f), (sound.Left[^1], sound.Right[^1]));
    }
}
