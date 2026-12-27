using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A full disk, a locked file and a file open elsewhere during a run: the right sentence, no leftovers, the report stays.</summary>
public sealed class RunProblemsTests : IDisposable
{
    private const string Riff = ":8 0.6 0.6 3.6 0.6 5.6 0.6 3.6 0.6";
    private const int DiskFull = unchecked((int)0x80070070);

    private readonly TempFolder temp = new("runproblems");
    private readonly string input;
    private readonly string output;

    public RunProblemsTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    private void WriteThreeParts(string name, int firstFret = 0)
    {
        var frets = Enumerable.Range(0, 24).Select(bar => firstFret + bar % 6).ToArray();
        File.WriteAllBytes(Path.Combine(input, name), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(frets)));
    }

    private void WriteRiff(string name) =>
        File.WriteAllBytes(Path.Combine(input, name), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex($"\\track \"Guitar\" {Riff} |")));

    private WizardSettings Settings(string preset = "Every 8 bars")
    {
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Run.ParallelFiles = false;
        return settings;
    }

    private static Task<BatchResult> Run(WizardSettings settings, Action<string, byte[]>? writeFile = null,
        IProgress<BatchProgress>? progress = null, CancellationToken token = default) =>
        new BatchProcessor(writeFile: writeFile).RunAsync(settings, false, progress, token);

    [Fact]
    public async Task ASongWithOneFailedPart_IsCalledPartlyMade_AndItsSongPdfIsNamedAsNotMade()
    {
        var frets = Enumerable.Range(0, 24).Select(bar => bar % 6).ToArray();
        File.WriteAllBytes(Path.Combine(input, "Long.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(frets)));
        var settings = Settings();
        settings.Sheets.MakeSheets = true;
        settings.Sheets.OnePdfPerSong = true;
        int songFiles = 0;
        void FailTheSecondPart(string path, byte[] bytes)
        {
            if (path.EndsWith(".gp" + PartWriter.TemporarySuffix, StringComparison.OrdinalIgnoreCase) && ++songFiles == 2)
            {
                throw new IOException("This one file cannot be written.");
            }

            File.WriteAllBytes(path, bytes);
        }

        var result = await Run(settings, FailTheSecondPart);

        Assert.Contains("1 of 1 song was only partly made: some of its parts are saved, the others say why not.", result.Notices);
        Assert.Contains("The PDF for the whole song was not made, because not every part could be made.", result.Files.Single().Warnings);
    }

    [Fact]
    public void FailedNotice_TellsSongsWithSavedPartsFromSongsWithoutAnyFile()
    {
        var unread = new FileReport { RelativePath = "bad.gp", Status = FileStatus.Failed };
        var partly = new FileReport { RelativePath = "long.gp", Status = FileStatus.Failed };
        partly.Parts.Add(new PartReport { PartNumber = 1, Status = FileStatus.Success });
        partly.Parts.Add(new PartReport { PartNumber = 2, Status = FileStatus.Failed });
        const string NotMade = "1 of 2 songs could not be made. Your original songs were not changed.";

        Assert.Equal(NotMade, new BatchResult { Files = [unread, new FileReport { Status = FileStatus.Success }] }.FailedNotice());
        Assert.Equal(NotMade + " 1 of 2 songs was only partly made: some of its parts are saved, the others say why not.",
            new BatchResult { Files = [unread, partly] }.FailedNotice());
    }

    /// <summary>Writes like the disk, but it is full as soon as a file of this ending is written: half of it lands.</summary>
    private static Action<string, byte[]> FullDiskAt(string ending, List<string> tried) => (path, bytes) =>
    {
        if (!path.EndsWith(ending + PartWriter.TemporarySuffix, StringComparison.OrdinalIgnoreCase))
        {
            File.WriteAllBytes(path, bytes);
            return;
        }

        tried.Add(path);
        File.WriteAllBytes(path, [1]);
        throw new IOException("There is not enough space on the disk.", DiskFull);
    };

    private string[] LeftoverFiles() => Directory.GetFiles(output, "*" + PartWriter.TemporarySuffix, SearchOption.AllDirectories);

    [Theory]
    [InlineData(".gp")]
    [InlineData(".pdf")]
    public async Task FullDisk_StopsTheRunWithOneNotice_AndLeavesNoHalfFile(string ending)
    {
        WriteThreeParts("a.gp");
        WriteThreeParts("b.gp", firstFret: 7);
        var settings = Settings();
        settings.Sheets.MakeSheets = true;
        var tried = new List<string>();

        var result = await Run(settings, FullDiskAt(ending, tried));

        Assert.Single(tried);
        Assert.Contains("the disk is full", result.StoppedBecause, StringComparison.Ordinal);
        Assert.True(result.WasCancelled);
        string notice = Assert.Single(result.Notices, line => line.StartsWith("The run stopped", StringComparison.Ordinal));
        Assert.Contains("1 song was not started", notice, StringComparison.Ordinal);
        Assert.DoesNotContain(result.Notices, line => line.Contains("by you", StringComparison.Ordinal));
        // The bigger song starts first, whichever that is.
        var started = result.Files.Single(file => file.Parts.Count > 0);
        var parts = started.Parts;
        Assert.Equal([FileStatus.Failed, FileStatus.Cancelled, FileStatus.Cancelled], parts.Select(part => part.Status));
        Assert.Contains("the disk is full", parts[0].Reason, StringComparison.Ordinal);
        Assert.Equal(FileStatus.Cancelled, result.Files.Single(file => file != started).Status);
        Assert.Empty(LeftoverFiles());
        // The failed part keeps none of its files: they did not replace older ones.
        Assert.Empty(Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories));
        Assert.NotEqual("", result.ReportFolder);
    }

    [Fact]
    public async Task RunStoppedByTheUser_SaysSoAsBefore()
    {
        WriteThreeParts("a.gp");
        using var stop = new CancellationTokenSource();
        stop.Cancel();

        var result = await Run(Settings(), token: stop.Token);

        Assert.Equal("", result.StoppedBecause);
        Assert.Contains(result.Notices, line => line.StartsWith("Stopped by you", StringComparison.Ordinal));
    }

    /// <summary>A Guitar Pro and MIDI run, then the song changes, so a second run with Overwrite would write other bytes.</summary>
    private async Task<(WizardSettings Settings, string GuitarPro, string Midi)> SavedPairOfAChangedSong()
    {
        WriteThreeParts("a.gp");
        var settings = Settings();
        settings.Output.Format = OutputFormat.GuitarProAndMidi;
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        var first = await Run(settings);
        var outputs = first.Files.Single().Parts[0].Outputs;
        WriteThreeParts("a.gp", firstFret: 7);
        return (settings, outputs.Single(path => path.EndsWith(".gp", StringComparison.Ordinal)),
            outputs.Single(path => path.EndsWith(".mid", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task OldMidiHeldOpen_ThePartFails_AndBothOldFilesStayAsTheyWere()
    {
        var (settings, guitarPro, midi) = await SavedPairOfAChangedSong();
        byte[] oldGuitarPro = File.ReadAllBytes(guitarPro);
        byte[] oldMidi = File.ReadAllBytes(midi);

        BatchResult result;
        using (new FileStream(midi, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = await Run(settings);
        }

        var part = result.Files.Single().Parts[0];
        Assert.Equal(FileStatus.Failed, part.Status);
        Assert.Contains("read-only or open in another program", part.Reason, StringComparison.Ordinal);
        Assert.Equal(oldGuitarPro, File.ReadAllBytes(guitarPro));
        Assert.Equal(oldMidi, File.ReadAllBytes(midi));
        Assert.Empty(LeftoverFiles());
    }

    [Fact]
    public async Task MidiThatFailsItsCheck_LeavesTheOldFilesAsTheyWere()
    {
        var (settings, guitarPro, midi) = await SavedPairOfAChangedSong();
        byte[] oldGuitarPro = File.ReadAllBytes(guitarPro);
        byte[] oldMidi = File.ReadAllBytes(midi);

        var result = await Run(settings, (path, bytes) =>
            File.WriteAllBytes(path, path.EndsWith(".mid" + PartWriter.TemporarySuffix, StringComparison.Ordinal) ? [1, 2, 3] : bytes));

        Assert.Equal(FileStatus.Failed, result.Files.Single().Parts[0].Status);
        Assert.Equal(oldGuitarPro, File.ReadAllBytes(guitarPro));
        Assert.Equal(oldMidi, File.ReadAllBytes(midi));
        Assert.Empty(LeftoverFiles());
    }

    [Fact]
    public async Task LockedListOfRiffs_TheRunStillHasItsResultAndReport_AndTheListStays()
    {
        WriteRiff("a.gp");
        var settings = Settings(BuiltInPresets.OneBarRiffsPresetName);
        await Run(settings);
        string index = PartRegister.IndexPath(output);
        byte[] oldList = File.ReadAllBytes(index);
        WriteRiff("b.gp");

        BatchResult result;
        using (new FileStream(index, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            result = await Run(settings);
        }

        Assert.Equal(2, result.Files.Count);
        Assert.NotEqual("", result.ReportFolder);
        Assert.Contains(result.Notices, line => line.Contains(PartRegister.IndexFileName, StringComparison.Ordinal));
        Assert.Equal(oldList, File.ReadAllBytes(index));
    }

    [Fact]
    public async Task LeftOutRepeatThatIsHeldOpen_Stays_AndTheRowSaysSo()
    {
        WriteRiff("a.gp");
        WriteRiff("b.gp");
        var settings = Settings(BuiltInPresets.OneBarRiffsPresetName);
        settings.Duplicates.Keep = KeepWhichCopies.Last;
        using var holder = new HoldsTheFilesOf("a.gp");

        var result = await Run(settings, progress: holder);

        string held = Assert.Single(holder.Paths);
        var part = result.Files.Single(file => file.RelativePath == "a.gp").Parts.Single();
        Assert.True(File.Exists(held));
        Assert.Contains(part.Warnings, warning => warning.Contains(held, StringComparison.Ordinal));
        Assert.NotEqual("", result.ReportFolder);
    }

    /// <summary>Opens the files of one song the moment it is done, as a viewer would: they can be read but not deleted.</summary>
    private sealed class HoldsTheFilesOf(string song) : IProgress<BatchProgress>, IDisposable
    {
        private readonly List<FileStream> streams = [];

        public List<string> Paths { get; } = [];

        public void Report(BatchProgress value)
        {
            if (value.FinishedFile?.RelativePath != song)
            {
                return;
            }

            foreach (string path in value.FinishedFile.Parts.SelectMany(part => part.Outputs))
            {
                Paths.Add(path);
                streams.Add(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
            }
        }

        public void Dispose() => streams.ForEach(stream => stream.Dispose());
    }
}
