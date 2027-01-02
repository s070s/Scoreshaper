using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Validation;
using GuitarProWizard.Tests.Midi;

namespace GuitarProWizard.Tests.Export;

public sealed class DragSelectionTests : IDisposable
{
    private const int BarTicks = 3840;
    private const int BarsPerPart = 8;
    private const int SongBars = 24;
    private const int LowestPitch = 40;

    private readonly TempFolder temp = new("dragselection");

    public void Dispose() => temp.Dispose();

    private string Input => Path.Combine(temp.Path, "in");

    private string Output => Path.Combine(temp.Path, "out");

    private string DragFolder => Path.Combine(Output, DragMidi.FolderName);

    private WizardSettings Settings(Action<WizardSettings>? change = null)
    {
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = Input;
        settings.Output.OutputFolder = Output;
        change?.Invoke(settings);
        return settings;
    }

    private DragJob JobOf(WizardSettings settings) => new(settings, Output, DateTime.UtcNow.AddMinutes(-5));

    /// <summary>Writes a song of 24 bars (bar b has fret b % 6 on the low string) and runs it like a run does.</summary>
    private FileReport RunSong(WizardSettings settings, string relativePath)
    {
        string path = Path.Combine(Input, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var frets = Enumerable.Range(0, SongBars).Select(bar => bar % 6).ToArray();
        File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(frets)));
        var report = new SongProcessor(settings, false, new HashSet<string>()).Process(path, relativePath, _ => { }, CancellationToken.None);
        Assert.True(report.Status == FileStatus.Success, report.Reason);
        Assert.Equal(SongBars / BarsPerPart, report.Parts.Count);
        return report;
    }

    private static DragRow SongRow(FileReport report) => DragRow.ForSong(report.Status, report.SourcePath, report.RelativePath);

    private static DragRow PartRow(FileReport report, int partIndex)
    {
        var part = report.Parts[partIndex];
        return new DragRow(part.Status, part.Outputs, report.SourcePath, report.RelativePath, part.PartNumber);
    }

    [Fact]
    public void ASongRowOfAPreview_GivesNoFile()
    {
        var settings = Settings();
        var report = RunSong(settings, "song.gp");

        bool made = DragSelection.TryGetWholeSong(SongRow(report), JobOf(settings) with { IsPreview = true }, out string? midiPath, out string problem);

        Assert.False(made);
        Assert.Null(midiPath);
        Assert.Contains("only planned", problem);
        Assert.False(Directory.Exists(DragFolder));
    }

    private static string MidiOfPart(FileReport report, int partIndex) =>
        report.Parts[partIndex].Outputs.Single(path => path.EndsWith(".mid", StringComparison.OrdinalIgnoreCase));

    private static List<MidiNote> PartsEndToEnd(FileReport report, int gapBars = 0) => MidiNotes.Sorted(Enumerable.Range(0, report.Parts.Count)
        .SelectMany(index => MidiNotes.Shifted(MidiNotes.Of(File.ReadAllBytes(MidiOfPart(report, index))), (long)index * (BarsPerPart + gapBars) * BarTicks)));

    // dragFolderLength: the length of the drag folder's path, for a deep save folder; 0 = as it is.
    [Theory]
    [InlineData(0, 70)]
    [InlineData(180, 70)]
    [InlineData(197, 50)]
    public void WholeSong_OfTwoSongsWhoseShortenedNamesAreTheSame_GetsAFileOfItsOwn(int dragFolderLength, int nameLength)
    {
        var settings = Settings();
        string saveFolder = Output;
        if (dragFolderLength > 0)
        {
            saveFolder = Path.Combine(temp.Path, new string('x', dragFolderLength - temp.Path.Length - DragMidi.FolderName.Length - 2));
        }

        Directory.CreateDirectory(saveFolder);
        var job = new DragJob(settings, saveFolder, DateTime.UtcNow.AddMinutes(-5));
        var files = new List<byte[]>();
        // Both songs are there before the first drag, or the second one would be newer than the first one's file.
        var rows = new List<DragRow>();
        foreach (var (year, fret) in new[] { ("2019", 1), ("2021", 3) })
        {
            string name = new string('a', nameLength - year.Length - 1) + " " + year + ".gp";
            string path = Path.Combine(Input, name);
            Directory.CreateDirectory(Input);
            File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(fret, fret)));
            rows.Add(DragRow.ForSong(FileStatus.Success, path, name));
        }

        foreach (var row in rows)
        {
            bool made = DragSelection.TryGetWholeSong(row, job, out string? midiPath, out string problem);

            Assert.True(made, problem);
            files.Add(File.ReadAllBytes(midiPath!));
        }

        Assert.NotEqual(files[0], files[1]);
    }

    [Fact]
    public void Collect_StopsAfterTheRowAtWhichItIsCancelled()
    {
        var settings = Settings();
        var rows = new[] { SongRow(RunSong(settings, "first.gp")), SongRow(RunSong(settings, "second.gp")) };
        using var stop = new CancellationTokenSource();

        Assert.Throws<OperationCanceledException>(() => DragSelection.Collect(rows, JobOf(settings), new CancelAtFirstRow(stop), stop.Token));

        Assert.Single(Directory.GetFiles(DragFolder, "*", SearchOption.AllDirectories));
    }

    private sealed class CancelAtFirstRow(CancellationTokenSource stop) : IProgress<int>
    {
        public void Report(int value) => stop.Cancel();
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(20, true)]
    [InlineData(21, false)]
    [InlineData(400, false)]
    public void OnlyASmallSelectionIsPreparedAhead(int rows, bool expected) => Assert.Equal(expected, DragSelection.IsPreparedAhead(rows));

    [Theory]
    [InlineData(TransposeMode.Off, RetuneTarget.Off, 0)]
    [InlineData(TransposeMode.BySemitones, RetuneTarget.Off, 2)]
    [InlineData(TransposeMode.Off, RetuneTarget.DropD, 0)]
    public void WholeSong_HasTheNotesOfTheRunsPartsEndToEnd_WithTheRunsChanges(TransposeMode mode, RetuneTarget retune, int semitones)
    {
        var settings = Settings(change =>
        {
            change.Pitch.Mode = mode;
            change.Pitch.Semitones = semitones == 0 ? 2 : semitones;
            change.Pitch.Retune = retune;
        });
        var report = RunSong(settings, "song.gp");

        bool made = DragSelection.TryGetWholeSong(SongRow(report), JobOf(settings), out string? path, out string problem);

        Assert.True(made, problem);
        byte[] midi = File.ReadAllBytes(path!);
        Assert.Equal("", OutputValidator.CheckMidi(midi));
        var notes = MidiNotes.Of(midi);
        Assert.Equal(PartsEndToEnd(report), notes);
        // Each note is the original one (bar b, fret b % 6 on the low E string) moved by the run's change.
        Assert.Equal(SongBars * 4, notes.Count);
        Assert.All(notes, note => Assert.Equal(LowestPitch + (int)(note.Start / BarTicks % 6) + semitones, note.Pitch));
    }

    [Fact]
    public void WholeSong_IsMadeInTheMirroredSubfolder_AndReusedUntilTheSongOrTheRunChanges()
    {
        var settings = Settings();
        var report = RunSong(settings, Path.Combine("sub", "song.gp"));
        var job = JobOf(settings);

        DragSelection.TryGetWholeSong(SongRow(report), job, out string? path, out string problem);

        Assert.Equal(Path.Combine(DragFolder, "sub", "song.mid"), path);
        Assert.Equal("", problem);
        Assert.Empty(Directory.GetFiles(DragFolder, "*" + SafeFile.TemporaryEnding, SearchOption.AllDirectories));
        byte[] marker = [9, 9, 9];
        ReplaceKeepingTheTime(path!, marker);

        DragSelection.TryGetWholeSong(SongRow(report), job, out string? reusedPath, out _);

        Assert.Equal(path, reusedPath);
        Assert.Equal(marker, File.ReadAllBytes(path!));

        DragSelection.TryGetWholeSong(SongRow(report), job with { RunStartedUtc = DateTime.UtcNow.AddHours(1) }, out _, out _);

        Assert.NotEqual(marker, File.ReadAllBytes(path!));
    }

    [Fact]
    public void WholeSong_AfterTheClockFellBack_OrTheSongWasPutBack_IsMadeAgain()
    {
        var settings = Settings();
        var report = RunSong(settings, "song.gp");
        var job = JobOf(settings);
        Assert.True(DragSelection.TryGetWholeSong(SongRow(report), job, out string? path, out string problem), problem);
        byte[] marker = [9, 9, 9];
        ReplaceKeepingTheTime(path!, marker);
        var olderTime = DateTime.UtcNow.AddDays(-365);
        File.SetLastWriteTimeUtc(report.SourcePath, olderTime);

        Assert.True(DragSelection.TryGetWholeSong(SongRow(report), job with { RunStartedUtc = olderTime.AddDays(-1) }, out _, out problem), problem);

        Assert.NotEqual(marker, File.ReadAllBytes(path!));
    }

    private static void ReplaceKeepingTheTime(string path, byte[] bytes)
    {
        var writeTime = File.GetLastWriteTimeUtc(path);
        File.WriteAllBytes(path, bytes);
        File.SetLastWriteTimeUtc(path, writeTime);
    }

    private static void SaveAgain(string path)
    {
        File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(9, 9)));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
    }

    [Fact]
    public void StillFits_IsFalseAfterTheSongWasSavedAgain_AndANewListHasTheNewMusic()
    {
        var settings = Settings();
        var report = RunSong(settings, "song.gp");
        var job = JobOf(settings);
        var list = DragSelection.Collect([SongRow(report)], job);
        var before = MidiNotes.Of(File.ReadAllBytes(list.Paths.Single()));
        Assert.True(list.StillFits());

        SaveAgain(report.SourcePath);

        Assert.False(list.StillFits());
        var again = DragSelection.Collect([SongRow(report)], job);
        Assert.NotEqual(before, MidiNotes.Of(File.ReadAllBytes(again.Paths.Single())));
    }

    [Theory]
    [InlineData(OutputFormat.GuitarPro)]
    [InlineData(OutputFormat.GuitarProAndMidi)]
    public void StillFits_IsFalseAfterAPartsGuitarProFileWasSavedAgain_AndANewListHasTheNewMusic(OutputFormat format)
    {
        var settings = Settings(change => change.Output.Format = format);
        var report = RunSong(settings, "song.gp");
        var job = JobOf(settings);
        var list = DragSelection.Collect([PartRow(report, 0)], job);
        var before = MidiNotes.Of(File.ReadAllBytes(list.Paths.Single()));
        Assert.True(list.StillFits());

        SaveAgain(report.Parts[0].Outputs.Single(path => path.EndsWith(".gp", StringComparison.OrdinalIgnoreCase)));

        Assert.False(list.StillFits());
        var again = DragSelection.Collect([PartRow(report, 0)], job);
        Assert.NotEqual(before, MidiNotes.Of(File.ReadAllBytes(again.Paths.Single())));
    }

    [Fact]
    public void StillFits_IsFalseAfterAFileWasDeleted()
    {
        var settings = Settings();
        var report = RunSong(settings, "song.gp");
        var list = DragSelection.Collect([PartRow(report, 0)], JobOf(settings));

        File.Delete(list.Paths.Single());

        Assert.False(list.StillFits());
    }

    [Fact]
    public void WholeSong_OfAFailedSong_IsLeftOutWithAPlainSentence()
    {
        var settings = Settings();
        var failed = DragRow.ForSong(FileStatus.Failed, Path.Combine(Input, "bad.gp"), "bad.gp");

        var list = DragSelection.Collect([failed], JobOf(settings));

        Assert.Empty(list.Paths);
        Assert.Single(list.Reasons);
        Assert.Equal("1 row was left out: this song cannot be dragged: it failed, so there is no file to drag.", list.LeftOutText);
    }

    [Fact]
    public void WholeSong_ThatCannotBeRead_IsLeftOut_AndNothingIsWritten()
    {
        var settings = Settings();
        Directory.CreateDirectory(Input);
        Directory.CreateDirectory(Output);
        string broken = Path.Combine(Input, "broken.gp");
        File.WriteAllText(broken, "not a guitar pro file");

        var list = DragSelection.Collect([DragRow.ForSong(FileStatus.Success, broken, "broken.gp")], JobOf(settings));

        Assert.Empty(list.Paths);
        Assert.Single(list.Reasons);
        Assert.StartsWith("1 row was left out: this song cannot be dragged: ", list.LeftOutText);
        Assert.Empty(Directory.EnumerateFiles(Output, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Collect_SeveralSongRowsAndParts_GiveOneFilePerSongAndOneJoinedFile()
    {
        var settings = Settings();
        var first = RunSong(settings, "first.gp");
        var second = RunSong(settings, "second.gp");

        var list = DragSelection.Collect([SongRow(first), SongRow(second), PartRow(first, 0), PartRow(first, 1), PartRow(second, 2)], JobOf(settings));

        Assert.Empty(list.Reasons);
        Assert.Equal([Path.Combine(DragFolder, "first.mid"), Path.Combine(DragFolder, "second.mid")], list.Paths.Take(2));
        Assert.Matches(@"^first part 1 and 2 more \([0-9a-f]{6}\)\.mid$", Path.GetFileName(list.Paths[2]));
        var joined = MidiNotes.Of(File.ReadAllBytes(list.Paths[2]));
        Assert.Equal(3 * BarsPerPart * 4, joined.Count);
    }

    [Fact]
    public void Collect_OneSelectedPart_StaysItsOwnFile()
    {
        var settings = Settings();
        var report = RunSong(settings, "song.gp");

        var list = DragSelection.Collect([PartRow(report, 1)], JobOf(settings));

        Assert.Equal([MidiOfPart(report, 1)], list.Paths);
        Assert.False(Directory.Exists(DragFolder));
    }

    [Fact]
    public void Collect_PartsOfOneSong_AreJoinedInTableOrder_NamedByTheirNumbers()
    {
        var settings = Settings();
        var report = RunSong(settings, Path.Combine("sub", "song.gp"));

        var all = DragSelection.Collect([PartRow(report, 0), PartRow(report, 1), PartRow(report, 2)], JobOf(settings));
        var someOfThem = DragSelection.Collect([PartRow(report, 0), PartRow(report, 2)], JobOf(settings));

        Assert.Equal([Path.Combine(DragFolder, "sub", "song parts 1-3.mid")], all.Paths);
        Assert.Equal([Path.Combine(DragFolder, "sub", "song parts 1,3.mid")], someOfThem.Paths);
        byte[] midi = File.ReadAllBytes(all.Paths[0]);
        Assert.Equal("", OutputValidator.CheckMidi(midi));
        Assert.Equal(PartsEndToEnd(report), MidiNotes.Of(midi));
    }

    [Fact]
    public void Collect_PartsInAnotherOrder_FollowTheOrderOfTheSelection()
    {
        var settings = Settings();
        var report = RunSong(settings, "song.gp");

        var list = DragSelection.Collect([PartRow(report, 2), PartRow(report, 0)], JobOf(settings));

        var joined = MidiNotes.Of(File.ReadAllBytes(list.Paths.Single()));
        var thirdPart = MidiNotes.Of(File.ReadAllBytes(MidiOfPart(report, 2)));
        var firstPart = MidiNotes.Of(File.ReadAllBytes(MidiOfPart(report, 0)));
        Assert.Equal(MidiNotes.Sorted(thirdPart.Concat(MidiNotes.Shifted(firstPart, BarsPerPart * BarTicks))), joined);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(2, 2)]
    [InlineData(9, 0)]
    [InlineData(-1, 0)]
    public void Collect_PartsAreSeparatedByTheGapSetting_AndAnOutOfRangeGapIsNone(int setting, int gapBars)
    {
        var settings = Settings(change => change.Output.DragGapBars = setting);
        var report = RunSong(settings, "song.gp");

        var list = DragSelection.Collect([PartRow(report, 0), PartRow(report, 1), PartRow(report, 2)], JobOf(settings));

        Assert.Equal(PartsEndToEnd(report, gapBars), MidiNotes.Of(File.ReadAllBytes(list.Paths.Single())));
    }

    [Fact]
    public void Collect_SameSelectionWithAnotherGap_NeverWritesOverTheEarlierFile()
    {
        var settings = Settings();
        var report = RunSong(settings, "song.gp");
        var rows = new[] { PartRow(report, 0), PartRow(report, 1) };
        string earlier = DragSelection.Collect(rows, JobOf(settings)).Paths.Single();
        byte[] earlierBytes = File.ReadAllBytes(earlier);

        settings.Output.DragGapBars = 3;
        var withGap = DragSelection.Collect(rows, JobOf(settings));
        settings.Output.DragGapBars = 0;
        var again = DragSelection.Collect(rows, JobOf(settings));

        Assert.Equal(Path.Combine(DragFolder, "song parts 1-2 (2).mid"), withGap.Paths.Single());
        Assert.Equal(earlier, again.Paths.Single());
        Assert.Equal(earlierBytes, File.ReadAllBytes(earlier));
        Assert.NotEqual(earlierBytes, File.ReadAllBytes(withGap.Paths[0]));
    }

    [Fact]
    public void Collect_ALongSongName_IsShortenedLikeOtherFileNames()
    {
        var settings = Settings();
        string longName = new string('a', 59) + " " + new string('b', 20);
        var report = RunSong(settings, longName + ".gp");

        var list = DragSelection.Collect([PartRow(report, 0), PartRow(report, 1)], JobOf(settings));

        Assert.Equal(new string('a', 33) + " … aaa " + new string('b', 20) + " parts 1-2.mid", Path.GetFileName(list.Paths.Single()));
    }

    [Fact]
    public void Collect_PartsThatCannotBeJoined_AreLeftOut_AndNoSavingFileStays()
    {
        var settings = Settings();
        Directory.CreateDirectory(Output);
        string firstBad = Path.Combine(Output, "one.mid");
        string secondBad = Path.Combine(Output, "two.mid");
        File.WriteAllBytes(firstBad, [1, 2, 3]);
        File.WriteAllBytes(secondBad, [4, 5, 6]);
        var rows = new[]
        {
            new DragRow(FileStatus.Success, [firstBad], Path.Combine(Input, "song.gp"), "song.gp", 1),
            new DragRow(FileStatus.Success, [secondBad], Path.Combine(Input, "song.gp"), "song.gp", 2),
        };

        var list = DragSelection.Collect(rows, JobOf(settings));

        Assert.Empty(list.Paths);
        Assert.Equal(2, list.Reasons.Count);
        Assert.StartsWith("2 rows were left out: these parts cannot be joined: ", list.LeftOutText);
        Assert.Empty(Directory.GetFiles(Output, "*" + SafeFile.TemporaryEnding, SearchOption.AllDirectories));
        Assert.False(Directory.Exists(DragFolder));
    }

    [Fact]
    public void Collect_RowsWithoutFiles_AreCountedAndTheOthersGo()
    {
        var settings = Settings();
        var report = RunSong(settings, "song.gp");
        var failedPart = new DragRow(FileStatus.Failed, [], report.SourcePath, report.RelativePath, 9);

        var list = DragSelection.Collect([failedPart, PartRow(report, 0)], JobOf(settings));

        Assert.Equal([MidiOfPart(report, 0)], list.Paths);
        Assert.Single(list.Reasons);
        Assert.Equal("1 row was left out: this part failed, so there is no file to play.", list.LeftOutText);
    }

    [Fact]
    public void Collect_RowsLeftOutForDifferentReasons_NamesTheFirst_AndOneReasonIsNamedOnce()
    {
        var settings = Settings();
        var report = RunSong(settings, "song.gp");
        var failed = new DragRow(FileStatus.Failed, [], report.SourcePath, report.RelativePath, 9);
        var skipped = PartRow(report, 1) with { Status = FileStatus.Skipped };

        var different = DragSelection.Collect([failed, PartRow(report, 0), skipped], JobOf(settings));
        var same = DragSelection.Collect([failed, failed], JobOf(settings));

        Assert.Equal([MidiOfPart(report, 0)], different.Paths);
        Assert.Equal("2 rows were left out for different reasons; the first: this part failed, so there is no file to play.", different.LeftOutText);
        Assert.Empty(same.Paths);
        Assert.Equal("2 rows were left out: this part failed, so there is no file to play.", same.LeftOutText);
    }

    [Theory]
    [InlineData(FileStatus.Pending)]
    [InlineData(FileStatus.Processing)]
    [InlineData(FileStatus.Cancelled)]
    public void Collect_RowsNotFinished_AreLeftOut(FileStatus status)
    {
        var settings = Settings();
        var report = RunSong(settings, "song.gp");

        var list = DragSelection.Collect([PartRow(report, 0) with { Status = status }], JobOf(settings));

        Assert.Empty(list.Paths);
        Assert.StartsWith("1 row was left out: ", list.LeftOutText);
    }

    [Fact]
    public void Collect_APartWithOnlyAPdf_IsLeftOut()
    {
        var settings = Settings();
        var row = new DragRow(FileStatus.Success, [Path.Combine(Output, "Song.pdf")], Path.Combine(Input, "song.gp"), "song.gp", 1);

        var list = DragSelection.Collect([row], JobOf(settings));

        Assert.Empty(list.Paths);
        Assert.Equal("1 row was left out: this part has no MIDI or Guitar Pro file to play.", list.LeftOutText);
    }

    [Fact]
    public void Collect_OnePartTwice_GoesOnce()
    {
        var settings = Settings();
        var report = RunSong(settings, "song.gp");

        var list = DragSelection.Collect([PartRow(report, 0), PartRow(report, 0)], JobOf(settings));

        Assert.Equal([MidiOfPart(report, 0)], list.Paths);
        Assert.Equal("", list.LeftOutText);
    }

    /// <summary>A part row with its own made-up MIDI file of one note, for sets that need many different files.</summary>
    private DragRow NotePartRow(string songName, int partNumber, int pitch)
    {
        Directory.CreateDirectory(Output);
        string path = Path.Combine(Output, $"note {pitch} of part {partNumber}.mid");
        File.WriteAllBytes(path, MidiTestFiles.BytesOf(MidiTestFiles.Chunk(MidiTestFiles.NoteEvents(0, BarTicks, pitch))));
        return new DragRow(FileStatus.Success, [path], Path.Combine(Input, songName + ".gp"), songName + ".gp", partNumber);
    }

    private string[] JoinedFiles() => Directory.Exists(DragFolder) ? Directory.GetFiles(DragFolder, "*", SearchOption.AllDirectories) : [];

    [Fact]
    public void Prepare_ThreeParts_WritesNoJoinedFile_AndTheDragWritesExactlyOne()
    {
        var rows = new[] { NotePartRow("Song A", 3, 40), NotePartRow("Song B", 1, 41), NotePartRow("Song C", 2, 42) };

        var prepared = DragSelection.Prepare(rows, JobOf(Settings()));

        Assert.True(prepared.HasFiles);
        Assert.Empty(JoinedFiles());

        var dragged = prepared.WithJoinedFile();
        var again = prepared.WithJoinedFile();

        Assert.Equal(dragged.Paths, again.Paths);
        Assert.Equal(dragged.Paths, JoinedFiles());
        Assert.Matches(@"^Song A part 3 and 2 more \([0-9a-f]{6}\)\.mid$", Path.GetFileName(dragged.Paths.Single()));
    }

    [Fact]
    public void Collect_TwoSetsOfOneSize_GetDifferentNames_AlsoWithAVeryLongSongName()
    {
        string longName = new string('a', 200);
        var first = NotePartRow(longName, 1, 40);

        string one = DragSelection.Collect([first, NotePartRow("Song B", 1, 41)], JobOf(Settings())).Paths.Single();
        string two = DragSelection.Collect([first, NotePartRow("Song B", 2, 42)], JobOf(Settings())).Paths.Single();

        Assert.NotEqual(one, two);
        Assert.Matches(@"\([0-9a-f]{6}\)\.mid$", one);
        Assert.Matches(@"\([0-9a-f]{6}\)\.mid$", two);
    }

    [Fact]
    public void Collect_AHundredDifferentSetsOfOneSize_AllGetAFile()
    {
        var first = NotePartRow("Song A", 1, 20);
        var settings = Settings();

        var paths = Enumerable.Range(0, 100)
            .Select(index => DragSelection.Collect([first, NotePartRow("Song B", 1, 21 + index)], JobOf(settings)).Paths.Single())
            .ToList();

        Assert.Equal(100, paths.Distinct().Count());
    }

    /// <summary>A song row or part row that remembers the run it comes from.</summary>
    private static DragRow Of(DragRow row, DragJob job) => row with { Job = job };

    private static WizardSettings TwoSemitonesUp(WizardSettings settings)
    {
        settings.Pitch.Mode = TransposeMode.BySemitones;
        settings.Pitch.Semitones = 2;
        return settings;
    }

    [Fact]
    public void Collect_SongsOfTwoRuns_EachHasTheChangesOfItsOwnRun()
    {
        var earlier = Settings();
        var later = TwoSemitonesUp(Settings());
        var first = RunSong(earlier, "first.gp");
        var second = RunSong(later, "second.gp");

        var list = DragSelection.Collect([Of(SongRow(first), JobOf(earlier)), Of(SongRow(second), JobOf(later))], JobOf(later));

        Assert.Equal(2, list.Paths.Count);
        Assert.Equal(PartsEndToEnd(first), MidiNotes.Of(File.ReadAllBytes(list.Paths[0])));
        Assert.Equal(PartsEndToEnd(second), MidiNotes.Of(File.ReadAllBytes(list.Paths[1])));
    }

    [Fact]
    public void Collect_APartFromAnEarlierSaveFolder_CanStillBeDragged()
    {
        var earlier = Settings(change => change.Output.Format = OutputFormat.GuitarPro);
        var report = RunSong(earlier, "song.gp");
        string newSaveFolder = Path.Combine(temp.Path, "out2");
        Directory.CreateDirectory(newSaveFolder);
        var newJob = new DragJob(Settings(), newSaveFolder, DateTime.UtcNow);

        var list = DragSelection.Collect([Of(PartRow(report, 0), JobOf(earlier))], newJob);

        Assert.Equal("", list.LeftOutText);
        Assert.StartsWith(DragFolder, list.Paths.Single());
    }

    [Fact]
    public void Collect_PartsOfTwoRuns_AreJoinedWithTheGapOfNow_InTheSaveFolderOfTheFirstPart()
    {
        var earlier = Settings();
        var first = RunSong(earlier, "first.gp");
        var second = RunSong(earlier, "second.gp");
        var newJob = new DragJob(Settings(), Path.Combine(temp.Path, "out2"), DateTime.UtcNow);

        var list = DragSelection.Collect([Of(PartRow(first, 0), JobOf(earlier)), Of(PartRow(second, 0), newJob)], newJob, gapBars: 2);

        string joined = list.Paths.Single();
        Assert.Equal(DragFolder, Path.GetDirectoryName(joined));
        var secondPart = MidiNotes.Of(File.ReadAllBytes(MidiOfPart(second, 0)));
        var expected = MidiNotes.Of(File.ReadAllBytes(MidiOfPart(first, 0)))
            .Concat(MidiNotes.Shifted(secondPart, (long)(BarsPerPart + 2) * BarTicks));
        Assert.Equal(MidiNotes.Sorted(expected), MidiNotes.Of(File.ReadAllBytes(joined)));
    }
}
