using System.Security.Cryptography;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Validation;
using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Interaction;

namespace GuitarProWizard.Tests.Export;

public sealed class DragMidiTests : IDisposable
{
    private const string MidiHeader = "MThd";

    private readonly TempFolder temp = new("drag");

    public void Dispose() => temp.Dispose();

    private string saveFolder => Path.Combine(temp.Path, "out");

    private string DragFolder => Path.Combine(saveFolder, DragMidi.FolderName);

    private string GuitarProFile(string relativePath, params int[] fretPerBar)
    {
        string path = Path.Combine(saveFolder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(fretPerBar.Length == 0 ? [0, 2, 3, 5] : fretPerBar)));
        return path;
    }

    private string MidiFileAt(string relativePath, byte[]? bytes = null)
    {
        string path = Path.Combine(saveFolder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes ?? [1, 2, 3]);
        return path;
    }

    private static string Fingerprint(string folder) => string.Join("|", Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal)
        .Select(path => Path.GetRelativePath(folder, path) + "=" + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))));

    private static string StartOf(string path) => System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(path), 0, 4);

    [Fact]
    public void TryGetFile_SavedMidi_IsUsedAsItIs_AndNothingIsWritten()
    {
        string midi = MidiFileAt(Path.Combine("Song", "Song - 01.mid"));
        string guitarPro = GuitarProFile(Path.Combine("Song", "Guitars", "Song - 01.gp"));
        string before = Fingerprint(saveFolder);

        bool ok = DragMidi.TryGetFile([guitarPro, midi], saveFolder, out string? path, out string problem);

        Assert.True(ok, problem);
        Assert.Equal(midi, path);
        Assert.Equal("", problem);
        Assert.Equal(before, Fingerprint(saveFolder));
        Assert.False(Directory.Exists(DragFolder));
    }

    [Fact]
    public void TryGetFile_GuitarProOnly_MakesAValidMidiInTheMirroredSubfolder()
    {
        string guitarPro = GuitarProFile(Path.Combine("Song", "Guitars", "Song - 01.gp"));

        bool ok = DragMidi.TryGetFile([guitarPro], saveFolder, out string? path, out string problem);

        Assert.True(ok, problem);
        Assert.Equal(Path.Combine(DragFolder, "Song", "Guitars", "Song - 01.mid"), path);
        Assert.Equal(MidiHeader, StartOf(path!));
        Assert.Equal("", OutputValidator.CheckMidi(File.ReadAllBytes(path!)));
        Assert.Empty(Directory.GetFiles(DragFolder, "*" + SafeFile.TemporaryEnding, SearchOption.AllDirectories));
    }

    [Fact]
    public void TryGetFile_GuitarProInTheSaveFolderItself_GoesDirectlyIntoTheDragFolder()
    {
        string guitarPro = GuitarProFile("Song - 01.gp");

        bool ok = DragMidi.TryGetFile([guitarPro], saveFolder, out string? path, out string problem);

        Assert.True(ok, problem);
        Assert.Equal(Path.Combine(DragFolder, "Song - 01.mid"), path);
    }

    [Fact]
    public void TryGetFile_AMidiWithItsPartsTimeIsReused_AnyOtherIsMadeAgain()
    {
        string guitarPro = GuitarProFile("Song - 01.gp");
        string target = Path.Combine(DragFolder, "Song - 01.mid");
        var guitarProTime = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(guitarPro, guitarProTime);
        byte[] marker = [9, 9, 9];
        MidiFileAtDragFolder(target, marker, guitarProTime.AddSeconds(1));

        bool reused = DragMidi.TryGetFile([guitarPro], saveFolder, out string? reusedPath, out string reusedProblem);

        Assert.True(reused, reusedProblem);
        Assert.Equal(target, reusedPath);
        Assert.Equal(marker, File.ReadAllBytes(target));
        Assert.Equal(guitarProTime.AddSeconds(1), File.GetLastWriteTimeUtc(target));

        File.SetLastWriteTimeUtc(target, guitarProTime.AddMinutes(5));
        bool remade = DragMidi.TryGetFile([guitarPro], saveFolder, out string? remadePath, out string remadeProblem);

        Assert.True(remade, remadeProblem);
        Assert.Equal(MidiHeader, StartOf(remadePath!));
        Assert.Equal(guitarProTime, File.GetLastWriteTimeUtc(remadePath!));
    }

    [Fact]
    public void TryGetFile_APartPutBackWithAnOlderDate_GivesANewMidi_AndASecondDragWritesNothing()
    {
        string guitarPro = GuitarProFile("Song - 01.gp");
        Assert.True(DragMidi.TryGetFile([guitarPro], saveFolder, out string? path, out string problem), problem);
        File.WriteAllBytes(guitarPro, TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(7, 8, 10, 12)));
        var olderTime = File.GetLastWriteTimeUtc(guitarPro).AddDays(-30);
        File.SetLastWriteTimeUtc(guitarPro, olderTime);

        Assert.True(DragMidi.TryGetFile([guitarPro], saveFolder, out _, out problem), problem);

        Assert.Contains(NotesOf(File.ReadAllBytes(path!)), note => note.Pitch == 47);
        File.WriteAllBytes(path!, [9, 9, 9]);
        File.SetLastWriteTimeUtc(path!, olderTime);
        Assert.True(DragMidi.TryGetFile([guitarPro], saveFolder, out _, out problem), problem);
        Assert.Equal([9, 9, 9], File.ReadAllBytes(path!));
    }

    private static void MidiFileAtDragFolder(string path, byte[] bytes, DateTime writeTimeUtc)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        File.SetLastWriteTimeUtc(path, writeTimeUtc);
    }

    [Fact]
    public void TryGetFile_GuitarProChangedAfterItsMidi_MakesANewMidiWithTheChangedNotes()
    {
        string guitarPro = GuitarProFile("Song - 01.gp", 7, 8, 10, 12);
        string oldMidi = MidiFileAt("Song - 01.mid");
        File.SetLastWriteTimeUtc(oldMidi, File.GetLastWriteTimeUtc(guitarPro).AddMinutes(-5));

        bool ok = DragMidi.TryGetFile([guitarPro, oldMidi], saveFolder, out string? path, out string problem);

        Assert.True(ok, problem);
        Assert.Equal(Path.Combine(DragFolder, "Song - 01.mid"), path);
        Assert.Contains(NotesOf(File.ReadAllBytes(path!)), note => note.Pitch == 47);
        Assert.Equal([1, 2, 3], File.ReadAllBytes(oldMidi));
    }

    [Fact]
    public void TryGetFile_SamePartNameInTwoSubfolders_GivesTwoDifferentFiles()
    {
        string first = GuitarProFile(Path.Combine("Song A", "Part 01.gp"), 0, 2, 3, 5);
        string second = GuitarProFile(Path.Combine("Song B", "Part 01.gp"), 7, 8, 10, 12);

        Assert.True(DragMidi.TryGetFile([first], saveFolder, out string? firstPath, out string firstProblem), firstProblem);
        Assert.True(DragMidi.TryGetFile([second], saveFolder, out string? secondPath, out string secondProblem), secondProblem);

        Assert.NotEqual(firstPath, secondPath);
        Assert.NotEqual(File.ReadAllBytes(firstPath!), File.ReadAllBytes(secondPath!));
    }

    [Fact]
    public async Task TryGetFile_MidiMadeOnTheSpot_HasExactlyTheNotesOfTheRunsOwnMidi()
    {
        string songFolder = Path.Combine(temp.Path, "songs");
        Directory.CreateDirectory(songFolder);
        File.WriteAllBytes(Path.Combine(songFolder, "riff.gp"),
            TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5, 7, 8, 10, 12)));
        var settings = BuiltInPresets.Create("Every 4 bars");
        settings.Input.InputFolder = songFolder;
        settings.Output.OutputFolder = saveFolder;
        settings.Output.Format = OutputFormat.GuitarProAndMidi;

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        var part = result.Files.Single().Parts[0];
        Assert.Equal(FileStatus.Success, part.Status);
        string runMidi = part.Outputs.Single(output => output.EndsWith(".mid", StringComparison.OrdinalIgnoreCase));
        string guitarPro = part.Outputs.Single(output => output.EndsWith(".gp", StringComparison.OrdinalIgnoreCase));
        Assert.True(DragMidi.TryGetFile([guitarPro], saveFolder, out string? madePath, out string problem), problem);
        Assert.NotEqual(runMidi, madePath);

        var runNotes = NotesOf(File.ReadAllBytes(runMidi));
        Assert.NotEmpty(runNotes);
        Assert.Equal(runNotes, NotesOf(File.ReadAllBytes(madePath!)));
    }

    /// <summary>Every note of every track: track number, start tick, length in ticks, pitch, velocity.</summary>
    private static List<(int Track, long Start, long Length, int Pitch, int Velocity)> NotesOf(byte[] midiBytes)
    {
        using var stream = new MemoryStream(midiBytes);
        var file = MidiFile.Read(stream);
        return file.GetTrackChunks()
            .SelectMany((chunk, track) => chunk.GetNotes().Select(note => (track, note.Time, note.Length, (int)note.NoteNumber, (int)note.Velocity)))
            .ToList();
    }

    [Fact]
    public void TryGetFile_DamagedGuitarPro_GivesASentence_AndLeavesNoFile()
    {
        string damaged = Path.Combine(saveFolder, "Song - 01.gp");
        Directory.CreateDirectory(saveFolder);
        File.WriteAllText(damaged, "not a guitar pro file");

        bool ok = DragMidi.TryGetFile([damaged], saveFolder, out string? path, out string problem);

        Assert.False(ok);
        Assert.Null(path);
        Assert.StartsWith("This part cannot be dragged: ", problem);
        Assert.Empty(Directory.GetFiles(saveFolder, "*" + SafeFile.TemporaryEnding, SearchOption.AllDirectories));
        Assert.False(Directory.Exists(DragFolder) && Directory.GetFiles(DragFolder, "*", SearchOption.AllDirectories).Length > 0);
    }

    [Fact]
    public void TryGetFile_SaveFolderGone_OrFolderNameTakenByAFile_GivesASentenceWithoutThrowing()
    {
        string guitarPro = GuitarProFile("Song - 01.gp");

        bool missing = DragMidi.TryGetFile([guitarPro], Path.Combine(temp.Path, "gone"), out string? missingPath, out string missingProblem);

        Assert.False(missing);
        Assert.Null(missingPath);
        Assert.StartsWith("This part cannot be dragged: ", missingProblem);

        // A file where the drag folder should be: the folder cannot be created, like on a protected or full disk.
        File.WriteAllText(DragFolder, "in the way");
        bool blocked = DragMidi.TryGetFile([guitarPro], saveFolder, out string? blockedPath, out string blockedProblem);

        Assert.False(blocked);
        Assert.Null(blockedPath);
        Assert.StartsWith("This part cannot be dragged: ", blockedProblem);
        Assert.Empty(Directory.GetFiles(saveFolder, "*" + SafeFile.TemporaryEnding, SearchOption.AllDirectories));
    }

    [Fact]
    public void TryGetFile_PathLongerThan259Characters_GivesASentence()
    {
        string guitarPro = GuitarProFile(Path.Combine(new string('a', 100), new string('b', 100), "Song - 01.gp"));

        bool ok = DragMidi.TryGetFile([guitarPro], saveFolder, out string? path, out string problem);

        Assert.False(ok);
        Assert.Null(path);
        Assert.Contains("259", problem);
        Assert.False(Directory.Exists(DragFolder));
    }

    [Fact]
    public void TryGetFile_GuitarProOutsideTheSaveFolder_IsRefused_AndNothingIsWritten()
    {
        string outside = Path.Combine(temp.Path, "elsewhere", "Song - 01.gp");
        Directory.CreateDirectory(Path.GetDirectoryName(outside)!);
        File.WriteAllBytes(outside, TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5)));
        Directory.CreateDirectory(saveFolder);
        // A folder that only starts with the save folder's name is not inside it.
        string lookAlike = Path.Combine(temp.Path, "out-more", "Song - 02.gp");
        Directory.CreateDirectory(Path.GetDirectoryName(lookAlike)!);
        File.Copy(outside, lookAlike);

        bool outsideOk = DragMidi.TryGetFile([outside], saveFolder, out string? outsidePath, out string outsideProblem);
        bool lookAlikeOk = DragMidi.TryGetFile([lookAlike], saveFolder, out string? lookAlikePath, out _);

        Assert.False(outsideOk);
        Assert.Null(outsidePath);
        Assert.Contains("not inside the save folder", outsideProblem);
        Assert.False(lookAlikeOk);
        Assert.Null(lookAlikePath);
        Assert.Empty(Directory.GetFileSystemEntries(saveFolder));
        Assert.Equal(["Song - 01.gp"], Directory.GetFiles(Path.GetDirectoryName(outside)!).Select(Path.GetFileName));
    }

    [Fact]
    public void TryGetFile_NoMusicFile_GivesASentence()
    {
        bool ok = DragMidi.TryGetFile([Path.Combine(saveFolder, "Song.pdf")], saveFolder, out string? path, out string problem);

        Assert.False(ok);
        Assert.Null(path);
        Assert.Equal("This part cannot be dragged: it has no MIDI or Guitar Pro file.", problem);
    }

    [Fact]
    public void Collect_KeepsTheOrder_RemovesDuplicates_AndNamesTheRowsLeftOut()
    {
        string first = MidiFileAt("a.mid");
        string second = GuitarProFile("b.gp");
        string third = MidiFileAt("c.mid");
        var rows = new[]
        {
            new DragRow(FileStatus.Success, [first]),
            new DragRow(FileStatus.Failed, []),
            new DragRow(FileStatus.Success, [second]),
            new DragRow(FileStatus.Skipped, [third]),
            new DragRow(FileStatus.Success, [first]),
            new DragRow(FileStatus.Success, [third]),
        };

        var list = DragMidi.Collect(rows, saveFolder);

        Assert.Equal([first, Path.Combine(DragFolder, "b.mid"), third], list.Paths);
        Assert.Equal(2, list.LeftOutCount);
        Assert.Equal("2 rows were left out for different reasons; the first: this part failed, so there is no file to play.", list.LeftOutText);
    }

    [Fact]
    public void Collect_SameReasonForEveryRowLeftOut_NamesItOnce_AndNothingLeftOutGivesNoText()
    {
        var failed = new DragRow(FileStatus.Failed, []);
        string midi = MidiFileAt("a.mid");

        var allFailed = DragMidi.Collect([failed, failed], saveFolder);
        var oneFailed = DragMidi.Collect([failed, new DragRow(FileStatus.Success, [midi])], saveFolder);
        var none = DragMidi.Collect([new DragRow(FileStatus.Success, [midi])], saveFolder);

        Assert.Empty(allFailed.Paths);
        Assert.Equal("2 rows were left out: this part failed, so there is no file to play.", allFailed.LeftOutText);
        Assert.Equal("1 row was left out: this part failed, so there is no file to play.", oneFailed.LeftOutText);
        Assert.Equal(1, oneFailed.LeftOutCount);
        Assert.Equal(0, none.LeftOutCount);
        Assert.Equal("", none.LeftOutText);
    }

    [Theory]
    [InlineData(FileStatus.Pending)]
    [InlineData(FileStatus.Processing)]
    [InlineData(FileStatus.Cancelled)]
    public void Collect_RowsNotFinished_AreLeftOut(FileStatus status)
    {
        string midi = MidiFileAt("a.mid");

        var list = DragMidi.Collect([new DragRow(status, [midi])], saveFolder);

        Assert.Empty(list.Paths);
        Assert.Equal(1, list.LeftOutCount);
        Assert.StartsWith("1 row was left out: ", list.LeftOutText);
    }

    [Fact]
    public void Collect_RowWithoutAMusicFile_IsLeftOut()
    {
        var list = DragMidi.Collect([new DragRow(FileStatus.Success, [Path.Combine(saveFolder, "Song.pdf")])], saveFolder);

        Assert.Empty(list.Paths);
        Assert.Equal("1 row was left out: this part has no MIDI or Guitar Pro file to play.", list.LeftOutText);
    }
}
