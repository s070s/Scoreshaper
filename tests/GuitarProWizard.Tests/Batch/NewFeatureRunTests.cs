using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Library;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Whole runs with the pitch, practice-speed and library settings.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class NewFeatureRunTests : IDisposable
{
    private const string CMajorRiff = "\\title \"Scale\" . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |";
    private const string PentatonicRiff = "\\title \"Riff\" . :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |";

    private readonly TempFolder temp = new("features");
    private readonly string input;
    private readonly string output;

    public NewFeatureRunTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
    }

    public void Dispose() => temp.Dispose();

    private void AddSong(string name, string alphaTex) =>
        File.WriteAllBytes(Path.Combine(input, name), TestSongs.ToGuitarProBytes(TestSongs.FromAlphaTex(alphaTex)));

    private WizardSettings WholeSongSettings()
    {
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        return settings;
    }

    private static Task<BatchResult> Run(WizardSettings settings, bool previewOnly = false, IReadOnlyCollection<string>? onlyFiles = null) =>
        new BatchProcessor().RunAsync(settings, previewOnly, null, CancellationToken.None, onlyFiles);

    private static List<int> Pitches(string path) =>
        TrackSongs.Notes(ScoreReader.LoadFile(path).Tracks[0]).Select(note => (int)note.RealValue).ToList();

    [Fact]
    public async Task BassNameWithGuitarSound_ShowsTheSoundRemarkInTracksAndNotes()
    {
        AddSong("band.gp", "\\title \"Band\" . \\track \"Bass Guitar\" \\instrument 25 :4 0.6 r r r |");

        var file = (await Run(WholeSongSettings())).Files.Single();

        Assert.Equal("Bass Guitar (guitar sound)", file.Parts.Single().Tracks);
        Assert.Contains("\"Bass Guitar\" has a guitar sound, so it counts by its sound, not by its name.", file.Warnings);
    }

    [Fact]
    public async Task BassRuleWithOnlyAGuitarSoundTrack_IsSkippedAndExplained()
    {
        AddSong("band.gp", "\\title \"Band\" . \\track \"Bass Guitar\" \\instrument 25 :4 0.6 r r r |");
        var settings = WholeSongSettings();
        settings.Tracks.KeepTracks = "Bass";

        var file = (await Run(settings)).Files.Single();

        Assert.Equal(FileStatus.Skipped, file.Status);
        Assert.Contains(file.Warnings, warning => warning.Contains("guitar sound"));
    }

    [Fact]
    public async Task Transpose_WritesEveryNoteMoved()
    {
        AddSong("scale.gp", CMajorRiff);
        var original = Pitches(Path.Combine(input, "scale.gp"));
        var settings = WholeSongSettings();
        settings.Pitch.Mode = TransposeMode.BySemitones;
        settings.Pitch.Semitones = 2;

        var file = (await Run(settings)).Files.Single();

        Assert.Equal(FileStatus.Success, file.Status);
        Assert.Equal("C/Am → D/Bm", file.KeyText);
        Assert.Equal(original.Select(pitch => pitch + 2), Pitches(file.Parts.Single().Outputs.Single()));
    }

    [Fact]
    public async Task Transpose_FailsTheSongWhenANoteCannotBePlayed()
    {
        AddSong("low.gp", "\\title \"Low\" . :4 0.6 r r r |");
        var settings = WholeSongSettings();
        settings.Pitch.Mode = TransposeMode.BySemitones;
        settings.Pitch.Semitones = -3;

        var file = (await Run(settings)).Files.Single();

        Assert.Equal(FileStatus.Failed, file.Status);
        Assert.Contains("lower than the lowest string", file.Reason);
        Assert.Contains("Nothing was written for this song. Try a smaller move or the other direction.", file.Reason);
        Assert.False(Directory.Exists(output) && Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories).Length > 0);
    }

    [Fact]
    public async Task MoveToKey_UnclearSongWaitsThenMovesInTheSecondPass()
    {
        AddSong("riff.gp", PentatonicRiff);
        AddSong("scale.gp", CMajorRiff);
        var settings = WholeSongSettings();
        settings.Pitch.Mode = TransposeMode.ToKey;
        settings.Pitch.TargetKey = "A/F#m";

        var first = await Run(settings);
        var waiting = Assert.Single(first.SongsNeedingKeyChoice);
        Assert.Equal("riff.gp", waiting.RelativePath);
        Assert.Equal(FileStatus.Skipped, waiting.Status);
        string keysNotice = Assert.Single(first.Notices, notice => notice.Contains("unclear key", StringComparison.Ordinal));
        Assert.Equal(NoticeAction.ChooseKeys, first.ActionOf(keysNotice));
        Assert.DoesNotContain("tab", keysNotice, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(FileStatus.Success, first.Files.Single(file => file.RelativePath == "scale.gp").Status);

        settings.Input.KeyChoices.Add(new KeyChoice { File = "riff.gp", Key = "D/Bm" });
        var second = await Run(settings, onlyFiles: ["riff.gp"]);

        var moved = Assert.Single(second.Files);
        Assert.Equal(FileStatus.Success, moved.Status);
        Assert.Equal(["Moved down 5 semitones"], moved.Changes);
        Assert.Contains("key chosen earlier: D/Bm", moved.Warnings);
        Assert.Equal("D/Bm → A/F#m", moved.KeyText);
    }

    [Fact]
    public async Task Transpose_TiedSongBySemitones_ShowsThatItsKeyIsUnclear()
    {
        AddSong("riff.gp", PentatonicRiff);
        var settings = WholeSongSettings();
        settings.Pitch.Mode = TransposeMode.BySemitones;
        settings.Pitch.Semitones = 2;

        var file = (await Run(settings)).Files.Single();

        Assert.Equal(FileStatus.Success, file.Status);
        Assert.Equal("(key unclear)", file.KeyText);
    }

    [Theory]
    [InlineData(1, "Moved up 1 semitone")]
    [InlineData(2, "Moved up 2 semitones")]
    [InlineData(-1, "Moved down 1 semitone")]
    [InlineData(-5, "Moved down 5 semitones")]
    public async Task Transpose_SaysUpOrDownWithTheRightPlural(int semitones, string expected)
    {
        AddSong("scale.gp", CMajorRiff);
        var settings = WholeSongSettings();
        settings.Pitch.Mode = TransposeMode.BySemitones;
        settings.Pitch.Semitones = semitones;

        var file = (await Run(settings)).Files.Single();

        Assert.Equal([expected], file.Changes);
    }

    [Fact]
    public async Task MoveToKey_KeyChosenForAnOlderVersionOfTheSongIsForgotten()
    {
        AddSong("riff.gp", PentatonicRiff);
        var settings = WholeSongSettings();
        settings.Pitch.Mode = TransposeMode.ToKey;
        settings.Pitch.TargetKey = "A/F#m";
        settings.Input.KeyChoices.Add(new KeyChoice { File = "riff.gp", Key = "D/Bm", Stamp = "1-1" });

        var result = await Run(settings);

        Assert.Single(result.SongsNeedingKeyChoice);
    }

    [Fact]
    public async Task MoveToKey_TiedSongWithAFileSignatureStillWaits()
    {
        AddSong("riff.gp", "\\title \"Riff\" . \\ks G :4 7.6 10.6 7.5 9.5 | 7.4 9.4 7.3 r |");
        var settings = WholeSongSettings();
        settings.Pitch.Mode = TransposeMode.ToKey;
        settings.Pitch.TargetKey = "A/F#m";

        var result = await Run(settings);

        var waiting = Assert.Single(result.SongsNeedingKeyChoice);
        Assert.Equal(FileStatus.Skipped, waiting.Status);
        Assert.Contains("Key unclear", waiting.Reason);
    }

    [Fact]
    public async Task MoveToKey_NothingFitsEitherWay_SaysWhatHappenedAndWhatToTry()
    {
        // E major with the open low E and a fret-24 E6: up 1 and down 11 both leave a note without a place.
        AddSong("wide.gp", "\\title \"Wide\" . :4 0.6 2.5 4.5 2.4 | 4.4 1.4 1.3 2.3 | 24.1 r r r |");
        var settings = WholeSongSettings();
        settings.Pitch.Mode = TransposeMode.ToKey;
        settings.Pitch.TargetKey = "F/Dm";

        var file = (await Run(settings)).Files.Single();

        Assert.Equal(FileStatus.Failed, file.Status);
        Assert.Contains("up 1 semitone", file.Reason);
        Assert.Contains("down 11 semitones", file.Reason);
        Assert.Contains("Nothing was written for this song. Try another target key or tuning.", file.Reason);
        Assert.DoesNotContain("tied or slid", file.Reason);
    }

    [Fact]
    public async Task Retune_NoteCannotBePlayed_SuggestsAnotherTuning()
    {
        // The low D of Drop D has no string in standard tuning.
        AddSong("dropd.gp", "\\title \"D\" . \\tuning E4 B3 G3 D3 A2 D2 :4 0.6 r r r |");
        var settings = WholeSongSettings();
        settings.Pitch.Retune = RetuneTarget.Standard;

        var file = (await Run(settings)).Files.Single();

        Assert.Equal(FileStatus.Failed, file.Status);
        Assert.Contains("Nothing was written for this song. Try another tuning.", file.Reason);
        Assert.DoesNotContain("smaller move", file.Reason);
    }

    [Fact]
    public async Task MoveToKey_Nearest_GoesTheOtherWayWhenTheShortWayDoesNotFit()
    {
        // E major with an open low E: down 4 to C/Am is below the lowest string, so the song moves up 8.
        AddSong("e.gp", "\\title \"E\" . :4 0.6 2.5 4.5 2.4 | 4.4 1.4 1.3 2.3 |");
        var settings = WholeSongSettings();
        settings.Pitch.Mode = TransposeMode.ToKey;
        settings.Pitch.TargetKey = "C/Am";

        var file = (await Run(settings)).Files.Single();

        Assert.Equal(FileStatus.Success, file.Status);
        Assert.Equal(["Moved up 8 semitones"], file.Changes);
        Assert.Contains(file.Warnings, warning => warning.Contains("moved the other way"));
    }

    [Fact]
    public async Task SameFrets_TransposesDownWithEveryFretKept()
    {
        // The open low E cannot go 2 semitones down in standard tuning, but it can when the strings go down too.
        AddSong("low.gp", "\\title \"Low\" . :4 0.6 3.6 (0.6 2.5 2.4) 5.1 |");
        var oldFrets = TrackSongs.Notes(ScoreReader.LoadFile(Path.Combine(input, "low.gp")).Tracks[0]).Select(note => (int)note.Fret).ToList();
        var settings = WholeSongSettings();
        settings.Pitch.Mode = TransposeMode.BySemitones;
        settings.Pitch.Semitones = -2;
        settings.Pitch.Retune = RetuneTarget.SameFrets;

        var file = (await Run(settings)).Files.Single();

        Assert.Equal(FileStatus.Success, file.Status);
        var written = ScoreReader.LoadFile(file.Parts.Single().Outputs.Single());
        Assert.Equal(oldFrets, TrackSongs.Notes(written.Tracks[0]).Select(note => (int)note.Fret));
        Assert.Equal("D standard", Core.Library.SongFacts.TuningName(written.Tracks[0]));
    }

    [Fact]
    public async Task Retune_ReportsTheNewTuning()
    {
        AddSong("song.gp", "\\title \"S\" . :4 0.6 3.6 5.6 r |");
        var settings = WholeSongSettings();
        settings.Pitch.Retune = RetuneTarget.DropD;

        var file = (await Run(settings)).Files.Single();

        Assert.Equal(FileStatus.Success, file.Status);
        Assert.Contains(file.Changes, change => change.EndsWith("Standard → Drop D", StringComparison.Ordinal));
    }

    [Fact]
    public async Task CatalogOnly_WritesTheCatalogAndNoSongs()
    {
        AddSong("scale.gp", CMajorRiff);
        var settings = WholeSongSettings();
        settings.Output.Format = OutputFormat.CatalogOnly;

        var result = await Run(settings);

        Assert.Equal(FileStatus.Success, result.Files.Single().Status);
        Assert.True(File.Exists(Path.Combine(result.ReportFolder, CatalogWriter.CsvFileName)));
        Assert.Empty(Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ExactCopies_AreSkippedAndSameMusicIsFound()
    {
        AddSong("a.gp", CMajorRiff);
        File.Copy(Path.Combine(input, "a.gp"), Path.Combine(input, "b.gp"));
        AddSong("c.gp", CMajorRiff.Replace("Scale", "Other title"));
        var settings = WholeSongSettings();
        settings.Library.ExactCopies = CopyMode.Skip;
        settings.Library.SkipSameMusic = true;

        var files = (await Run(settings)).Files;

        Assert.Equal(FileStatus.Success, files[0].Status);
        Assert.Equal("a.gp", files[1].ExactCopyOf);
        Assert.Equal(FileStatus.Skipped, files[1].Status);
        Assert.Equal("a.gp", files[2].SameMusicAs);
        Assert.Equal(FileStatus.Skipped, files[2].Status);
        string keptFile = Path.GetFileName(files[0].Parts.Single().Outputs[0]);
        Assert.Equal($"Same music as a.gp, saved as {keptFile}.", files[2].Reason);
        Assert.Single(Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task SkipSameMusic_DecidesBeforeWriting_SoNoFileOfTheLaterSongIsMade()
    {
        AddSong("a.gp", CMajorRiff);
        // The same music under a title of the same length, so a.gp (first by path) starts first.
        AddSong("c.gp", CMajorRiff.Replace("Scale", "Scalf"));
        var settings = WholeSongSettings();
        settings.Run.ParallelFiles = false;
        settings.Library.SkipSameMusic = true;

        var files = (await Run(settings)).Files;

        Assert.Equal(FileStatus.Skipped, files[1].Status);
        string keptFile = Path.GetFileName(files[0].Parts.Single().Outputs[0]);
        Assert.Equal($"Same music as a.gp, saved as {keptFile}.", files[1].Reason);
        // A deleted file would leave its (empty) song folder behind: nothing of c.gp was ever written.
        Assert.DoesNotContain(Directory.GetFileSystemEntries(output).Select(Path.GetFileName), name => name == "c");
        Assert.Single(Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories));
        string log = File.ReadAllText(Path.Combine(Directory.GetDirectories(Path.Combine(output, ReportWriter.ReportsFolderName)).Single(), ReportWriter.LogFileName));
        Assert.Single(log.Split('\n'), line => line.Contains("Skipped: c.gp", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Catalog_InKeepMode_NamesTheOriginalOfAnExactCopy()
    {
        AddSong("a.gp", CMajorRiff);
        File.Copy(Path.Combine(input, "a.gp"), Path.Combine(input, "b.gp"));
        var settings = WholeSongSettings();
        settings.Library.ExactCopies = CopyMode.Keep;
        settings.Library.WriteCatalog = true;

        var result = await Run(settings);

        string[] lines = File.ReadAllLines(Path.Combine(result.ReportFolder, CatalogWriter.CsvFileName));
        Assert.EndsWith("\"a.gp\",\"Done\"", lines.Single(line => line.StartsWith("\"b.gp\"", StringComparison.Ordinal)), StringComparison.Ordinal);
        Assert.All(result.Files, file => Assert.Equal(FileStatus.Success, file.Status));
    }

    [Fact]
    public async Task TuningNoSongHas_GetsANoticeWithTheTuningsFound()
    {
        AddSong("a.gp", CMajorRiff);
        var settings = WholeSongSettings();
        settings.Library.Tunings = "Dorp D";

        var result = await Run(settings, previewOnly: true);

        Assert.Contains(result.Notices, notice => notice == "No song has the tuning \"Dorp D\". Tunings found in your songs: Standard.");
    }

    [Fact]
    public async Task TuningNotice_IsOnlyGivenWhenTheWholeFolderWasRead()
    {
        AddSong("a.gp", CMajorRiff);
        AddSong("b.gp", PentatonicRiff);
        var settings = WholeSongSettings();
        settings.Library.Tunings = "Dorp D";

        var picked = await Run(settings, previewOnly: true, onlyFiles: ["a.gp"]);
        var watched = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None, null, new GuitarProWizard.Core.Watching.WatchSession());

        Assert.DoesNotContain(picked.Notices, notice => notice.StartsWith("No song has the tuning", StringComparison.Ordinal));
        Assert.DoesNotContain(watched.Notices, notice => notice.StartsWith("No song has the tuning", StringComparison.Ordinal));
    }

    [Fact]
    public async Task KeepWithSkipSameMusic_TheOriginalIsWrittenNotItsCopyThatSortsFirst()
    {
        AddSong("Alpha.gp", CMajorRiff);
        File.Copy(Path.Combine(input, "Alpha.gp"), Path.Combine(input, "Alpha copy.gp"));
        var settings = WholeSongSettings();
        settings.Run.ParallelFiles = false;
        settings.Library.ExactCopies = CopyMode.Keep;
        settings.Library.SkipSameMusic = true;

        var files = (await Run(settings)).Files;

        Assert.Equal(FileStatus.Success, files.Single(file => file.RelativePath == "Alpha.gp").Status);
        Assert.Equal(FileStatus.Skipped, files.Single(file => file.RelativePath == "Alpha copy.gp").Status);
        Assert.Single(Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ReportCsv_HasRelativeOutputs_AppWordsAndBarsAsWords()
    {
        AddSong("a.gp", CMajorRiff);

        var result = await Run(WholeSongSettings());

        string csv = File.ReadAllText(Path.Combine(result.ReportFolder, ReportWriter.ReportFileName));
        string[] lines = csv.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.StartsWith("\"Song\",\"New files\",\"Status\",\"Bars\"", lines[0], StringComparison.Ordinal);
        Assert.DoesNotContain(temp.Path, csv, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("\"Done\"", lines[1], StringComparison.Ordinal);
        Assert.Contains("\"bars 1-2\"", lines[1], StringComparison.Ordinal);
        Assert.Contains(Path.Combine("a", "a - 01.gp"), lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReadOnlyOutputFileWithOverwrite_FailsThePartNamingTheFile()
    {
        AddSong("a.gp", CMajorRiff);
        var settings = WholeSongSettings();
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        await Run(settings);
        string written = Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories).Single();
        File.SetAttributes(written, FileAttributes.ReadOnly);

        try
        {
            var result = await Run(settings);

            string reason = result.Files.Single().Parts.Single().Reason;
            Assert.Equal(FileStatus.Failed, result.Files.Single().Status);
            Assert.Contains(Path.GetFileName(written), reason, StringComparison.Ordinal);
            Assert.Contains("read-only or open in another program", reason, StringComparison.Ordinal);
            Assert.DoesNotContain("Access is denied", reason, StringComparison.Ordinal);
            Assert.DoesNotContain("Unexpected problem", reason, StringComparison.Ordinal);
        }
        finally
        {
            File.SetAttributes(written, FileAttributes.Normal);
        }
    }

    [Fact]
    public async Task Preview_WithSkipSameMusic_NeverDeletesFilesFromAnEarlierRun()
    {
        AddSong("a.gp", CMajorRiff);
        AddSong("c.gp", CMajorRiff.Replace("Scale", "Other title"));
        var settings = WholeSongSettings();
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        await Run(settings);
        var written = Directory.GetFiles(output, "*.gp", SearchOption.AllDirectories);
        Assert.Equal(2, written.Length);
        settings.Library.SkipSameMusic = true;

        var preview = await Run(settings, previewOnly: true);

        Assert.Equal("a.gp", preview.Files.Single(file => file.RelativePath == "c.gp").SameMusicAs);
        Assert.All(written, path => Assert.True(File.Exists(path), path));
    }

    [Fact]
    public void EveryPreset_HasAPlainDescription()
    {
        Assert.True(PresetGuide.DescribesEveryBuiltInPreset());
        Assert.Equal(PresetGuide.MyPresetsGroup, PresetGuide.Describe("My own riffs").Group);
        Assert.Contains("All settings", PresetGuide.Describe(BuiltInPresets.CustomPresetName).Description);
    }

    [Fact]
    public async Task EmptySongsFolder_SaysWhatToCheck()
    {
        var result = await Run(WholeSongSettings(), previewOnly: true);

        Assert.Contains(result.Notices, notice => notice.StartsWith("No songs found in this folder", StringComparison.Ordinal));
    }

    [Fact]
    public void RecycleBin_OnlyOnDrivesThatHaveOne()
    {
        Assert.False(RecycleBin.HasRecycleBin(@"\\server\share\song.gp"));
        Assert.True(RecycleBin.HasRecycleBin(Path.Combine(temp.Path, "song.gp")));
    }

    [Fact]
    public async Task PracticeSpeeds_WriteOneFileSetPerSpeedAndASpeedUpFile()
    {
        AddSong("scale.gp", "\\title \"Scale\" \\tempo 100 . :4 3.5 0.4 2.4 3.4 | 0.3 2.3 0.2 1.2 |");
        var settings = WholeSongSettings();
        settings.Practice.Speeds = "50, 100";
        settings.Practice.SpeedUpFile = true;

        var outputs = (await Run(settings)).Files.Single().Parts.Single().Outputs;

        Assert.Equal(3, outputs.Count);
        string slow = Assert.Single(outputs, path => path.Contains("(50%)"));
        string speedUp = Assert.Single(outputs, path => path.Contains("(speed-up)"));
        Assert.Equal(50, ScoreReader.LoadFile(slow).Tempo);
        var rounds = ScoreReader.LoadFile(speedUp);
        Assert.Equal(4, rounds.MasterBars.Count);
        Assert.Equal(100, rounds.MasterBars[2].TempoAutomations[0].Value);
    }

    [Fact]
    public async Task TuningFilter_LeavesOutOtherSongs()
    {
        AddSong("standard.gp", CMajorRiff);
        AddSong("drop.gp", "\\title \"Drop\" . \\tuning E4 B3 G3 D3 A2 D2 :4 0.6 r r r |");
        var settings = WholeSongSettings();
        settings.Library.Tunings = "Drop D";

        var files = (await Run(settings)).Files;

        Assert.Equal(FileStatus.Success, files.Single(file => file.RelativePath == "drop.gp").Status);
        Assert.Contains("tuning filter", files.Single(file => file.RelativePath == "standard.gp").Reason);
    }

    [Fact]
    public async Task MusicXmlAndAlphaTexFiles_AreRead()
    {
        File.WriteAllText(Path.Combine(input, "song.musicxml"), MusicXmlSong);
        File.WriteAllText(Path.Combine(input, "riff.atex"), CMajorRiff);
        var settings = WholeSongSettings();

        var files = (await Run(settings)).Files;

        Assert.All(files, file => Assert.Equal(FileStatus.Success, file.Status));
        Assert.Equal(2, files.Count);
    }

    [Fact]
    public void Validator_ReportsBadNewSettings()
    {
        var settings = WholeSongSettings();
        settings.Pitch.Mode = TransposeMode.ToKey;
        settings.Pitch.TargetKey = "H";
        settings.Practice.Speeds = "fast";
        settings.Library.Keys = "C/Am, X";
        settings.Library.MinimumLevel = 8;
        settings.Library.MaximumLevel = 3;

        var fields = SettingsValidator.Validate(settings, checkFolders: false).Select(problem => problem.Field).ToList();

        Assert.Contains("Pitch.TargetKey", fields);
        Assert.Contains("Practice.Speeds", fields);
        Assert.Contains("Library.Keys", fields);
        Assert.Contains("Library.MaximumLevel", fields);
    }

    private const string MusicXmlSong = """
        <?xml version="1.0" encoding="UTF-8"?>
        <score-partwise version="3.1">
          <part-list><score-part id="P1"><part-name>Piano</part-name></score-part></part-list>
          <part id="P1">
            <measure number="1">
              <attributes><divisions>1</divisions><key><fifths>0</fifths></key><time><beats>4</beats><beat-type>4</beat-type></time><clef><sign>G</sign><line>2</line></clef></attributes>
              <note><pitch><step>C</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note>
              <note><pitch><step>E</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note>
              <note><pitch><step>G</step><octave>4</octave></pitch><duration>1</duration><type>quarter</type></note>
              <note><pitch><step>C</step><octave>5</octave></pitch><duration>1</duration><type>quarter</type></note>
            </measure>
          </part>
        </score-partwise>
        """;
}
