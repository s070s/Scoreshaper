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
        Assert.Contains("\"details\"", csv, StringComparison.Ordinal);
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
            "Not read: 2 .xml files (tick .xml under File types to read them), 1 hidden file, 1 Office temp file, 2 files of other types.",
            result.Notices);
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

        string notice = Assert.Single(result.Notices, text => text.StartsWith("No song files were found", StringComparison.Ordinal));
        Assert.Contains("Guitar Pro (.gp, .gpx, .gp5, .gp4, .gp3)", notice, StringComparison.Ordinal);
        Assert.Contains("MIDI (.mid, .midi, .rmi)", notice, StringComparison.Ordinal);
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

    [Fact]
    public void DiskSpace_NoProblemOnADriveWithRoom()
    {
        Assert.Equal("", DiskSpace.ProblemFor(Path.GetTempPath()));
        Assert.Equal("", DiskSpace.ProblemFor(@"\\server\share\songs"));
    }
}
