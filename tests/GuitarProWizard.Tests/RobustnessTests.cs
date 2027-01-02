using System.IO.Compression;
using System.Text;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests;

/// <summary>Safety nets: safe saving, crash logs, file size and disk space limits.</summary>
public class RobustnessTests
{
    [Fact]
    public void SafeFile_ReplacesTheOldFileAndLeavesNoTemporaryFile()
    {
        using var temp = new TempFolder("safe");
        string path = Path.Combine(temp.Path, "a.txt");
        File.WriteAllText(path, "old");

        SafeFile.WriteAllText(path, "new", new UTF8Encoding(false));

        Assert.Equal("new", File.ReadAllText(path));
        Assert.Equal(["a.txt"], Directory.GetFiles(temp.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void SafeFile_KeepsTheOldFileWhenSavingFails()
    {
        using var temp = new TempFolder("safe");
        string path = Path.Combine(temp.Path, "a.txt");
        File.WriteAllText(path, "old");

        // A locked file cannot be replaced, so the save fails after the temporary file was written.
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsAny<Exception>(() => SafeFile.WriteAllText(path, "new", new UTF8Encoding(false)));
        }

        Assert.Equal("old", File.ReadAllText(path));
        Assert.Equal(["a.txt"], Directory.GetFiles(temp.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void CrashLog_SavesTheDetailsAndKeepsOnlyTheNewestLogs()
    {
        using var temp = new TempFolder("crash");
        string oldFolder = CrashLog.Folder;
        CrashLog.Folder = temp.Path;
        try
        {
            for (int count = 0; count < CrashLog.LogsToKeep + 3; count++)
            {
                File.WriteAllText(Path.Combine(temp.Path, $"problem-2000-01-01_00-00-{count:00}-000.txt"), "old");
            }

            string path = CrashLog.Write(new InvalidOperationException("Test problem"), "test");

            Assert.Contains("Test problem", File.ReadAllText(path), StringComparison.Ordinal);
            Assert.Equal(CrashLog.LogsToKeep, Directory.GetFiles(temp.Path).Length);
            Assert.True(File.Exists(path));
        }
        finally
        {
            CrashLog.Folder = oldFolder;
        }
    }

    [Fact]
    public void CrashLog_WithLogsFromATimeAhead_KeepsTheNewOne()
    {
        using var temp = new TempFolder("crash");
        string oldFolder = CrashLog.Folder;
        CrashLog.Folder = temp.Path;
        try
        {
            for (int count = 0; count < CrashLog.LogsToKeep; count++)
            {
                File.WriteAllText(Path.Combine(temp.Path, $"problem-2999-01-01_00-00-{count:00}-000.txt"), "old");
            }

            string path = CrashLog.Write(new InvalidOperationException("Test problem"), "test");

            Assert.True(File.Exists(path));
            Assert.Equal(CrashLog.LogsToKeep, Directory.GetFiles(temp.Path).Length);
        }
        finally
        {
            CrashLog.Folder = oldFolder;
        }
    }

    [Fact]
    public void CrashLog_AnOldLogThatCannotBeRemoved_StillGivesTheNewLogsPath()
    {
        using var temp = new TempFolder("crash");
        string oldFolder = CrashLog.Folder;
        CrashLog.Folder = temp.Path;
        string locked = Path.Combine(temp.Path, "problem-2000-01-01_00-00-00-000.txt");
        try
        {
            for (int count = 0; count < CrashLog.LogsToKeep + 3; count++)
            {
                File.WriteAllText(Path.Combine(temp.Path, $"problem-2000-01-01_00-00-{count:00}-000.txt"), "old");
            }

            File.SetAttributes(locked, FileAttributes.ReadOnly);

            string path = CrashLog.Write(new InvalidOperationException("Test problem"), "test");

            Assert.True(File.Exists(path));
            Assert.True(File.Exists(locked));
            Assert.Equal(CrashLog.LogsToKeep + 1, Directory.GetFiles(temp.Path).Length);
        }
        finally
        {
            File.SetAttributes(locked, FileAttributes.Normal);
            CrashLog.Folder = oldFolder;
        }
    }

    [Fact]
    public async Task FileTooBigToBeASong_FailsWithAClearReason()
    {
        using var temp = new TempFolder("big");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        using (var big = File.Create(Path.Combine(input, "huge.gp")))
        {
            // Only the length is set; no 200 MB of data are written.
            big.SetLength(ScoreReader.LargestSongFileBytes + 1);
        }

        var settings = BuiltInPresets.Create("Whole song → MIDI");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, previewOnly: true, null, CancellationToken.None);

        var file = Assert.Single(result.Files);
        Assert.Equal(FileStatus.Failed, file.Status);
        Assert.Contains("too big to be a song", file.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DamagedFiles_EachGetAPlainSentenceWithoutStackTraces()
    {
        using var temp = new TempFolder("damaged");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        byte[] guitarPro = GuitarProWriter.ToBytes(TestSongs.FromBarFrets(3, 5, 7, 9));
        byte[] midi = MidiWriter.ToBytes(TrackSongs.GuitarBassDrums());
        var randomBytes = new byte[600];
        new Random(7).NextBytes(randomBytes);
        randomBytes[0] = 0x01;
        var files = new Dictionary<string, (byte[] Content, string Sentence)>
        {
            ["empty.gp"] = ([], "This file is empty (0 bytes)."),
            ["cut.gp"] = (guitarPro[..(guitarPro.Length * 6 / 10)], "This file ends too early"),
            ["cut.mid"] = (midi[..10], "This file ends too early"),
            ["random.gp5"] = (randomBytes, "This is not a Guitar Pro, MIDI or MusicXML file."),
            ["text.mid"] = ("These are my song notes, not music."u8.ToArray(), "(it looks like plain text)"),
            ["page.gp5"] = ("<html><body>Not found</body></html>"u8.ToArray(), "(it looks like a web page)"),
            ["secret.gp"] = (PasswordProtectedZip(), "protected with a password"),
            // The zip library's own sentence ("A block length does not match...") must not reach the buyer.
            ["scrambled.gp"] = (ZipWithScrambledScore(), "The file is damaged and cannot be read."),
        };
        foreach (var (name, (content, _)) in files)
        {
            File.WriteAllBytes(Path.Combine(input, name), content);
        }

        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, previewOnly: false, null, CancellationToken.None);

        Assert.Equal(files.Count, result.Failed);
        foreach (var (name, (_, sentence)) in files)
        {
            string reason = result.Files.Single(file => file.RelativePath == name).Reason;
            Assert.Contains(sentence, reason, StringComparison.Ordinal);
            Assert.True(char.IsUpper(reason[0]) && reason.EndsWith('.'), $"{name}: {reason}");
            Assert.DoesNotContain("Could not read this file", reason, StringComparison.Ordinal);
        }

        string log = File.ReadAllText(Path.Combine(result.ReportFolder, ReportWriter.LogFileName));
        Assert.DoesNotContain("   at ", log, StringComparison.Ordinal);
        Assert.DoesNotContain("Exception", log, StringComparison.Ordinal);
        Assert.DoesNotContain("Details for", log, StringComparison.Ordinal);
        string csv = File.ReadAllText(Path.Combine(result.ReportFolder, ReportWriter.ReportFileName));
        Assert.Contains("\"Details\"", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task FilesThatAreNotRead_AreCountedInTheNotice()
    {
        using var temp = new TempFolder("notread");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "song.gp"), GuitarProWriter.ToBytes(TestSongs.FromBarFrets(3)));
        File.WriteAllText(Path.Combine(input, "one.xml"), "<score-partwise />");
        File.WriteAllText(Path.Combine(input, "two.xml"), "<score-partwise />");
        string hidden = Path.Combine(input, "hidden.gp");
        File.WriteAllBytes(hidden, GuitarProWriter.ToBytes(TestSongs.FromBarFrets(5)));
        File.SetAttributes(hidden, FileAttributes.Hidden);
        File.WriteAllText(Path.Combine(input, "~$song.gp"), "lock");
        File.WriteAllText(Path.Combine(input, "notes.txt"), "text");
        File.WriteAllText(Path.Combine(input, "cover.jpg"), "picture");
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, previewOnly: true, null, CancellationToken.None);

        Assert.Contains(
            "Not read: 2 .xml files (tick MusicXML as .xml under File types to read them), 1 hidden file, 1 Office temp file, 2 files of other types.",
            result.Notices);
    }

    [Theory]
    [InlineData("song.gp", false, "Not read: 1 hidden folder.")]
    [InlineData("album/song.gp", false, "Not read: 1 hidden folder.")]
    [InlineData("cover.jpg", false, "")]
    [InlineData("song.gp", true, "")]
    public void AHiddenFolderWithASong_IsCounted_ButNotRead(string fileInFolder, bool isSystemToo, string expected)
    {
        using var temp = new TempFolder("hiddenfolder");
        string input = Path.Combine(temp.Path, "in");
        string hidden = Path.Combine(input, "hidden");
        string file = Path.Combine(hidden, fileInFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "x");
        File.WriteAllText(Path.Combine(input, "seen.gp"), "x");
        File.SetAttributes(hidden, isSystemToo ? FileAttributes.Hidden | FileAttributes.System : FileAttributes.Hidden);
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        var skipped = new SkippedFiles();

        var files = SourceScanner.Scan(settings.Input, Path.Combine(temp.Path, "out"), skipped: skipped);

        Assert.Equal("seen.gp", Path.GetFileName(Assert.Single(files)));
        Assert.Equal(expected, skipped.Describe());
    }

    [Fact]
    public async Task NoSongFilesFound_NamesTheKindsThatCanBeRead()
    {
        using var temp = new TempFolder("nofiles");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllText(Path.Combine(input, "old.cap"), "capella");
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, previewOnly: true, null, CancellationToken.None);

        string notice = Assert.Single(result.Notices, text => text.StartsWith("No songs found in this folder", StringComparison.Ordinal));
        Assert.Contains("Guitar Pro, MIDI, MusicXML and alphaTex files (.gp, .gpx, .gp5, .gp4, .gp3, .mid, .midi, .rmi, .kar,", notice, StringComparison.Ordinal);
        Assert.Contains(".mscz", notice, StringComparison.Ordinal);
        Assert.Contains(".alphatex", notice, StringComparison.Ordinal);
    }

    /// <summary>A Guitar Pro style zip whose packed score is overwritten, so unpacking it fails.</summary>
    private static byte[] ZipWithScrambledScore()
    {
        const string EntryName = "Content/score.gpif";
        const int LocalHeaderLength = 30;
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(archive.CreateEntry(EntryName, CompressionLevel.Optimal).Open());
            writer.Write(string.Concat(Enumerable.Repeat("<GPIF><Score>some music</Score></GPIF>", 200)));
        }

        byte[] bytes = stream.ToArray();
        // The first bits of a deflate block say how it is packed; all ones is not a valid way.
        Array.Fill(bytes, (byte)0xFF, LocalHeaderLength + EntryName.Length, 12);
        return bytes;
    }

    [Fact]
    public void ErrorsFromScoreShaperCode_AreToldApartFromTheLibrariesErrors()
    {
        var ours = Assert.Throws<ArgumentException>(() => BuiltInPresets.Create("No such preset"));
        var libraries = Assert.ThrowsAny<Exception>(() => new ZipArchive(new MemoryStream("not a zip file at all, just text"u8.ToArray()), ZipArchiveMode.Read));

        Assert.True(ReadFailures.IsFromScoreShaper(ours));
        Assert.False(ReadFailures.IsFromScoreShaper(libraries));
    }

    /// <summary>A zip that marks its one file as encrypted, like a zip made with a password.</summary>
    private static byte[] PasswordProtectedZip()
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var writer = new StreamWriter(archive.CreateEntry("Content/score.gpif").Open());
            writer.Write("<GPIF />");
        }

        byte[] bytes = stream.ToArray();
        const byte EncryptedFlag = 1;
        const int LocalFlagsOffset = 6;
        const int CentralFlagsOffset = 8;
        bytes[LocalFlagsOffset] |= EncryptedFlag;
        int central = bytes.AsSpan().IndexOf("PK\u0001\u0002"u8);
        bytes[central + CentralFlagsOffset] |= EncryptedFlag;
        return bytes;
    }

    [Theory]
    [InlineData(200, DiskSpaceAnswer.Fine)]
    [InlineData(100, DiskSpaceAnswer.Fine)]
    [InlineData(60, DiskSpaceAnswer.Ask)]
    [InlineData(10, DiskSpaceAnswer.Ask)]
    [InlineData(5, DiskSpaceAnswer.Refuse)]
    public void DiskSpace_AsksBelow100MegabytesAndRefusesBelow10(long freeMegabytes, DiskSpaceAnswer expected)
    {
        Assert.Equal(expected, DiskSpace.Of(freeMegabytes * 1024 * 1024).Answer);
    }

    [Fact]
    public void DiskSpace_UnknownFreeSpaceIsFine_AndTheSentencesSayTheNumber()
    {
        Assert.Equal(DiskSpaceAnswer.Fine, DiskSpace.Of(null).Answer);
        Assert.Equal("The drive of the save folder is nearly full (60 MB free). A run over many songs may not fit.", DiskSpace.Of(60 * 1024 * 1024).Sentence);
        Assert.StartsWith("The drive of the save folder is nearly full (5 MB free). Free up at least 10 MB", DiskSpace.Of(5 * 1024 * 1024).Sentence, StringComparison.Ordinal);
    }

    [Fact]
    public void DiskSpace_WithNobodyAtThePc_GoesOnAndWritesALine()
    {
        var lines = new List<string>();

        bool mayGoOn = DiskSpace.MayGoOn(DiskSpace.Of(60 * 1024 * 1024), null, lines.Add);

        Assert.True(mayGoOn);
        Assert.Contains("60 MB free", Assert.Single(lines), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DiskSpace_InTheWindow_TheAnswerDecides(bool isYes)
    {
        var lines = new List<string>();

        bool mayGoOn = DiskSpace.MayGoOn(DiskSpace.Of(60 * 1024 * 1024), _ => isYes, lines.Add);

        Assert.Equal(isYes, mayGoOn);
        Assert.Empty(lines);
    }

    [Fact]
    public void App_Process_AsksOnLowSpace_ButNotForTheWatchFolder()
    {
        string code = Editing.AppSource.File("ViewModels", "MainViewModel.Run.cs");

        Assert.Contains("DiskSpace.MayGoOn(FolderPaths.Clean(Settings.OutputFolder), isWatchBatch ? null : question => Dialogs.Ask(question, \"Process anyway\"), AddLog)", code, StringComparison.Ordinal);
        // A drive too full for any run is refused before the question whether to replace the files.
        Assert.Contains("(DiskSpace.ProblemFor(FolderPaths.Clean(Settings.OutputFolder)).Length == 0 && !Dialogs.Ask(ExistingFilesSkips.Question(songs.Count)", code, StringComparison.Ordinal);
    }

    [Fact]
    public void DiskSpace_NoProblemOnADriveWithRoom()
    {
        Assert.Equal("", DiskSpace.ProblemFor(Path.GetTempPath()));
        Assert.Equal("", DiskSpace.ProblemFor(@"\\server\share\songs"));
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    public void ASongThatIsOnlyInTheCloud_SaysSoWhenItCannotBeRead(Type errorType)
    {
        using var temp = new TempFolder("cloud");
        string path = Path.Combine(temp.Path, "Song.gp");
        File.WriteAllText(path, "x");
        File.SetAttributes(path, FileAttributes.Offline);
        try
        {
            string sentence = ReadFailures.Describe((Exception)Activator.CreateInstance(errorType)!, path);

            Assert.Equal("Song.gp is only in the cloud (OneDrive) and could not be downloaded. Connect to the internet, or choose Always keep on this device in Explorer, then try again.", sentence);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }
    }

    [Fact]
    public void TheReadingForTheLibraryPage_LeavesCloudSongsOutAndSaysHowMany()
    {
        using var temp = new TempFolder("cloud");
        List<string> files = [.. "abc".Select(letter => Path.Combine(temp.Path, $"{letter}.gp"))];
        files.ForEach(file => File.WriteAllText(file, "x"));
        File.SetAttributes(files[1], FileAttributes.Offline);
        try
        {
            var one = SourceScanner.LeaveOutCloudOnly(files, out string oneNote);
            File.SetAttributes(files[2], FileAttributes.Offline);
            var two = SourceScanner.LeaveOutCloudOnly(files, out string twoNote);

            Assert.Equal([files[0], files[2]], one);
            Assert.Equal("1 song is only in the cloud and was not read.", oneNote);
            Assert.Equal([files[0]], two);
            Assert.Equal("2 songs are only in the cloud and were not read.", twoNote);
            SourceScanner.LeaveOutCloudOnly([files[0]], out string noNote);
            Assert.Equal("", noNote);
        }
        finally
        {
            files.ForEach(file => File.SetAttributes(file, FileAttributes.Normal));
        }
    }

    [Fact]
    public async Task AFileThatHoldsNoSong_FailsInARunAndInTheEditor()
    {
        using var temp = new TempFolder("nothing");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        const string OnlyZeros = "This file holds no data (only zeros); it was probably not copied or downloaded completely. Download or export it again.";
        const string NotASong = "This is not a Guitar Pro, MIDI or MusicXML file. Check that it is a song file.";
        byte[] blanks = Encoding.ASCII.GetBytes(new string(' ', 200) + "\r\n\t");
        var files = new Dictionary<string, (byte[] Content, string Sentence)>
        {
            ["zeros.gp"] = (new byte[20_000], OnlyZeros),
            ["blanks.gp5"] = (blanks, "This file is empty. Download or export it again."),
            ["padded.gp"] = ([.. blanks, .. new byte[100]], NotASong),
            ["audio.gp"] = ([0, 0, 0, 0x18, .. "ftypM4A "u8.ToArray(), .. new byte[100]], NotASong),
        };
        foreach (var (name, (content, _)) in files)
        {
            File.WriteAllBytes(Path.Combine(input, name), content);
        }

        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var result = await new BatchProcessor().RunAsync(settings, previewOnly: false, null, CancellationToken.None);

        Assert.Equal(files.Count, result.Failed);
        foreach (var (name, (_, sentence)) in files)
        {
            Assert.Equal(sentence, result.Files.Single(file => file.RelativePath == name).Reason);
            var opened = GuitarProWizard.Core.Editing.EditorSongs.Open(Path.Combine(input, name), input, temp.Path);
            Assert.Null(opened.Song);
            Assert.Equal($"{name}: {sentence}", opened.Message);
        }

        string real = Path.Combine(temp.Path, "real.gp");
        File.WriteAllText(real, "\r\n  \\title \"T\" . :4 3.6 5.6 7.6 8.6 |");
        Assert.NotNull(GuitarProWizard.Core.Editing.EditorSongs.Open(real, input, temp.Path).Song);
    }
}
