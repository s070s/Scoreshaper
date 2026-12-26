using System.IO.Compression;
using AlphaTab.Model;
using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Audio;

/// <summary>SS-AU-RUNRULE: the unsure list lives in the .gp file, and a song with unchecked notes stays out of every run.</summary>
public sealed class AudioCheckFileTests : IDisposable
{
    private const string UncheckedName = "unchecked.gp";
    private const string CheckedName = "checked.gp";
    private const string TwelveNotesReason = "needs checking: 12 notes";

    private readonly TempFolder temp = new("audio-check");

    public void Dispose() => temp.Dispose();

    private string PathOf(string name) => Path.Combine(temp.Path, name);

    private static NoteMark Mark(int bar, int pitch) => new(Track: 0, bar, TickInBar: 960, pitch, String: 3, Sure: false, HeardAsPitch: pitch + 12, AfterBend: false);

    private static AudioCheck Unchecked(int count) =>
        new(Checked: false, Enumerable.Range(0, count).Select(index => Mark(index, 40 + index)).ToList());

    private static byte[] SongBytes(params int[] fretPerBar) => GuitarProWriter.ToBytes(TestSongs.FromBarFrets(fretPerBar));

    private static NoteMark MarkOn(Note note) => new((int)note.Beat.Voice.Bar.Staff.Track.Index, (int)note.Beat.Voice.Bar.Index, (int)note.Beat.PlaybackStart,
        (int)note.RealValue, (int)note.String, Sure: false, HeardAsPitch: (int)note.RealValue, AfterBend: false);

    [Theory]
    [InlineData(1, "1 note in it is still unchecked, and this file cannot show that. A run will use it.")]
    [InlineData(2, "2 notes in it are still unchecked, and this file cannot show that. A run will use it.")]
    [InlineData(0, "")]
    public void MidiSave_SaysHowManyNotesAreStillUnchecked(int count, string sentence)
    {
        var options = new SaveOptions(AudioCheck: count == 0 ? new AudioCheck(Checked: true, []) : Unchecked(count));

        string problem = new SongSaver(isDemo: false).Save(TestSongs.FromBarFrets(1, 2), PathOf("out.mid"), options, out string warning);

        Assert.Equal("", problem);
        Assert.Equal(sentence, warning);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Paste_OfUnsureNotesSaysThatTheSongCannotShowIt(bool intoAnotherSong)
    {
        var score = TestSongs.FromBarFrets(1, 2);
        var note = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Notes[0];
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], [], new AudioCheck(Checked: false, [MarkOn(note)])));
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        screen.Selection.SelectBeat(note.Beat);
        Assert.True(keys.Do(EditorAction.Copy).Success);
        if (intoAnotherSong)
        {
            var other = new EditorScreen(new EditorSong(TestSongs.FromBarFrets(3, 4), "", SongPlace.New, [], [], null));
            keys = new EditorKeyActions(other, new EditorToolbar(other)) { Clipboard = keys.Clipboard };
        }

        var pasted = keys.Do(EditorAction.Paste);

        Assert.True(pasted.Success);
        Assert.Contains("1 note in it is still unchecked, and this song cannot show that. A run will use it.", pasted.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Paste_OfSureNotesSaysNothingAboutChecking()
    {
        var score = TestSongs.FromBarFrets(1, 2);
        var screen = new EditorScreen(new EditorSong(score, "", SongPlace.New, [], [], null));
        var keys = new EditorKeyActions(screen, new EditorToolbar(screen));
        screen.Selection.SelectBeat(score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0]);
        keys.Do(EditorAction.Copy);

        var pasted = keys.Do(EditorAction.Paste);

        Assert.DoesNotContain("unchecked", pasted.Message, StringComparison.Ordinal);
    }

    private WizardSettings RunSettings()
    {
        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = temp.Path;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Run.ParallelFiles = false;
        return settings;
    }

    private async Task<BatchResult> RunFolderAsync(bool previewOnly)
    {
        // Different music in each song, so neither is skipped as a copy of the other.
        AudioCheckFile.Write(PathOf(UncheckedName), SongBytes(0, 1, 2, 3, 4, 5, 6, 7), Unchecked(12));
        AudioCheckFile.Write(PathOf(CheckedName), SongBytes(7, 6, 5, 4, 3, 2, 1, 0), new AudioCheck(Checked: true, []));
        return await new BatchProcessor().RunAsync(RunSettings(), previewOnly, null, CancellationToken.None);
    }

    [Fact]
    public void Write_ThenRead_GivesTheSameList()
    {
        var check = Unchecked(3);

        AudioCheckFile.Write(PathOf(UncheckedName), SongBytes(0, 2), check);

        var read = AudioCheckFile.Read(PathOf(UncheckedName));
        Assert.NotNull(read);
        Assert.False(read.Checked);
        Assert.Equal(check.UnsureNotes, read.UnsureNotes);
        using var zip = ZipFile.OpenRead(PathOf(UncheckedName));
        Assert.NotNull(zip.GetEntry("ScoreShaper/audio-check.json"));
        Assert.DoesNotContain("audio", Path.GetFileName(PathOf(UncheckedName)));
    }

    [Fact]
    public void Write_LeavesNoHalfFile()
    {
        AudioCheckFile.Write(PathOf(UncheckedName), SongBytes(0), Unchecked(1));

        Assert.Equal([UncheckedName], Directory.GetFiles(temp.Path).Select(Path.GetFileName));
    }

    [Fact]
    public void ScoreReader_ReopensTheFileWithTheSameNotes()
    {
        var song = TestSongs.FromBarFrets(0, 2, 3, 5);
        AudioCheckFile.Write(PathOf(UncheckedName), GuitarProWriter.ToBytes(song), Unchecked(2));

        var reopened = ScoreReader.LoadFile(PathOf(UncheckedName));

        List<(double String, double Fret)> NotesOf(AlphaTab.Model.Score score) =>
            ScoreFacts.AllNotes(score).Select(note => (note.String, note.Fret)).ToList();
        Assert.Equal(NotesOf(song), NotesOf(reopened));
    }

    [Fact]
    public void AddTo_ASecondTimeReplacesTheEntryOfTheFirst()
    {
        byte[] first = AudioCheckFile.AddTo(SongBytes(0, 2), Unchecked(5));

        byte[] second = AudioCheckFile.AddTo(first, new AudioCheck(Checked: true, []));

        File.WriteAllBytes(PathOf(CheckedName), second);
        using var zip = ZipFile.OpenRead(PathOf(CheckedName));
        Assert.Single(zip.Entries, entry => entry.FullName == AudioCheckFile.EntryName);
        Assert.True(AudioCheckFile.Read(PathOf(CheckedName))!.Checked);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Run_SkipsOnlyTheUncheckedSongWithItsReason(bool previewOnly)
    {
        var result = await RunFolderAsync(previewOnly);

        var waiting = result.Files.Single(file => file.RelativePath == UncheckedName);
        Assert.Equal(FileStatus.Skipped, waiting.Status);
        Assert.Equal(TwelveNotesReason, waiting.Reason);
        Assert.Equal(SkipKind.NeedsChecking, SkipKinds.Of(waiting));
        Assert.Equal("Needs checking", SkipKinds.Label(SkipKind.NeedsChecking));
        var normal = result.Files.Single(file => file.RelativePath == CheckedName);
        Assert.NotEqual(FileStatus.Skipped, normal.Status);
        Assert.Equal(1, result.Skipped);
        string outputFolder = RunSettings().Output.OutputFolder;
        bool wroteWaitingSong = Directory.Exists(outputFolder) && Directory.GetFiles(outputFolder, "unchecked*", SearchOption.AllDirectories).Length > 0;
        Assert.False(wroteWaitingSong);
    }

    [Fact]
    public async Task Preview_ListsTheUncheckedSongWithTheReason()
    {
        var result = await RunFolderAsync(previewOnly: true);

        var rows = ReportRows.Of(result.Files.Single(file => file.RelativePath == UncheckedName));

        var row = Assert.Single(rows);
        Assert.Equal(TwelveNotesReason, row.Reason);
    }

    [Fact]
    public void SkipReason_OneNoteSaysNote_CheckedOrEmptyListIsNormalInput()
    {
        AudioCheckFile.Write(PathOf("one.gp"), SongBytes(0), Unchecked(1));
        AudioCheckFile.Write(PathOf("done.gp"), SongBytes(0), new AudioCheck(Checked: true, []));
        AudioCheckFile.Write(PathOf("empty.gp"), SongBytes(0), new AudioCheck(Checked: false, []));

        Assert.Equal("needs checking: 1 note", AudioCheckFile.SkipReason(PathOf("one.gp")));
        Assert.Equal("", AudioCheckFile.SkipReason(PathOf("done.gp")));
        Assert.Equal("", AudioCheckFile.SkipReason(PathOf("empty.gp")));
    }

    [Fact]
    public void SkipReason_MissingEntryIsNormalInput_DamagedEntryIsSkipped()
    {
        // A .gp without the entry is any ordinary song. An entry that cannot be read means the file came from audio and its
        // unsure notes are unknown, so the safe choice is to keep it out of the run.
        File.WriteAllBytes(PathOf("plain.gp"), SongBytes(0, 2));
        byte[] damaged = AudioCheckFile.AddTo(SongBytes(0, 2), Unchecked(2));
        using (var stream = new MemoryStream())
        {
            stream.Write(damaged);
            using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
            {
                zip.GetEntry(AudioCheckFile.EntryName)!.Delete();
                using var writer = new StreamWriter(zip.CreateEntry(AudioCheckFile.EntryName).Open());
                writer.Write("{ this is not json");
            }

            File.WriteAllBytes(PathOf("damaged.gp"), stream.ToArray());
        }

        Assert.Equal("", AudioCheckFile.SkipReason(PathOf("plain.gp")));
        Assert.StartsWith("needs checking: the check list", AudioCheckFile.SkipReason(PathOf("damaged.gp")), StringComparison.Ordinal);
    }

    /// <summary>A song file whose check list is exactly this text.</summary>
    private string WriteWithList(string name, string json)
    {
        File.WriteAllBytes(PathOf(name), SongBytes(0, 2));
        using var zip = ZipFile.Open(PathOf(name), ZipArchiveMode.Update);
        using var writer = new StreamWriter(zip.CreateEntry(AudioCheckFile.EntryName).Open());
        writer.Write(json);
        return PathOf(name);
    }

    [Theory]
    [InlineData("{\"checked\":false}")]
    [InlineData("{\"checked\":false,\"unsureNotes\":[{\"track\":0,\"bar\":0,\"tickInBar\":960,\"pitch\":40,\"string\":3},null]}")]
    public void ACheckListWithoutItsNotes_CountsAsDamaged(string json)
    {
        string path = WriteWithList("holes.gp", json);

        Assert.Equal(0, AudioCheckFile.CountToCheck(path));
        Assert.Equal("needs checking: the check list in this file cannot be read.", AudioCheckFile.SkipReason(path));
    }

    [Fact]
    public void CountToCheck_AFileThatMayNotBeOpened_IsZero()
    {
        // Windows refuses to open a folder as a file, the same answer as for a file without the right to read it.
        Directory.CreateDirectory(PathOf("locked.gp"));

        Assert.Equal(0, AudioCheckFile.CountToCheck(PathOf("locked.gp")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASongHeldByAnotherProgram_FailsWithThatReason_AndIsNotCalledNeedsChecking(bool previewOnly)
    {
        File.WriteAllBytes(PathOf("held.gp"), SongBytes(0, 1, 2, 3, 4, 5, 6, 7));
        using var holder = new FileStream(PathOf("held.gp"), FileMode.Open, FileAccess.Read, FileShare.None);

        var result = await new BatchProcessor().RunAsync(RunSettings(), previewOnly, null, CancellationToken.None);

        var song = result.Files.Single();
        Assert.Equal(FileStatus.Failed, song.Status);
        Assert.Contains("held.gp is being used by another program.", song.Reason);
    }

    [Fact]
    public void SkipReason_AFileThatIsNoZipIsLeftToTheNormalReader()
    {
        File.WriteAllText(PathOf("broken.gp"), "not a zip");

        Assert.Equal("", AudioCheckFile.SkipReason(PathOf("broken.gp")));
    }
}
