using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

[Collection(AlphaTabCollection.Name)]
public class ResultWordsTests
{
    private static FileReport Skipped(string reason = "", Action<FileReport>? change = null)
    {
        var file = new FileReport { RelativePath = "a.gp", Status = FileStatus.Skipped, Reason = reason };
        change?.Invoke(file);
        return file;
    }

    [Fact]
    public void SongRow_OfASongPastTheLimit_NamesItsPartsAndTheLimit()
    {
        Assert.Equal("5 parts · Over the Demo limit", ResultWords.SkippedSongParts(5, BatchProcessor.OverTheLimitReason(10)));
        Assert.Equal($"1 part · {PartWriter.ExistsReason}", ResultWords.SkippedSongParts(1, PartWriter.ExistsReason));
        Assert.Contains("ResultWords.SkippedSongParts(PartCount, SkipReason)", Editing.AppSource.File("ViewModels", "ResultRow.cs"));
    }

    [Fact]
    public void SkipKind_TellsTheFourReasonsApart()
    {
        var demo = Skipped($"{BatchProcessor.OverTheLimitStart}: Process saves 10 songs per run.");
        var copy = Skipped("Exact copy of b.gp.", file => file.ExactCopyOf = "b.gp");
        var sameMusic = Skipped("Same music as b.gp.", file => file.SameMusicAs = "b.gp");
        var existing = Skipped(PartWriter.ExistsReason, file => file.Parts.Add(new PartReport { Status = FileStatus.Skipped, Reason = PartWriter.ExistsReason }));
        var noTrack = Skipped("No track matches the \"Keep tracks\" rule, so there is nothing to save.");

        Assert.Equal(SkipKind.DemoLimit, SkipKinds.Of(demo));
        Assert.Equal(SkipKind.ExactCopy, SkipKinds.Of(copy));
        Assert.Equal(SkipKind.SameMusic, SkipKinds.Of(sameMusic));
        Assert.Equal(SkipKind.AlreadyThere, SkipKinds.Of(existing));
        Assert.Equal(SkipKind.NothingToSave, SkipKinds.Of(noTrack));
    }

    [Fact]
    public void SkipKind_SongWaitingForAKey_HasItsOwnKind_AndOnlySkippedSongsHaveAKind()
    {
        var waiting = Skipped("Several keys fit.", file => file.NeedsKeyChoice = true);
        var written = new FileReport { Status = FileStatus.Success };

        Assert.Equal(SkipKind.WaitingForKey, SkipKinds.Of(waiting));
        Assert.Equal(SkipKind.None, SkipKinds.Of(written));
    }

    [Fact]
    public void SkipKind_PartsThatAllRepeatOtherSongs_AreSameMusic()
    {
        var file = Skipped("", f => f.Parts.Add(new PartReport { Status = FileStatus.Skipped, SameAs = "b.gp part 1" }));

        Assert.Equal(SkipKind.SameMusic, SkipKinds.Of(file));
    }

    [Fact]
    public void SkipKind_AnExactCopySkippedForAnotherReason_IsNamedByThatReason()
    {
        var existing = Skipped(PartWriter.ExistsReason, file =>
        {
            file.ExactCopyOf = "b.gp";
            file.Parts.Add(new PartReport { Status = FileStatus.Skipped, Reason = PartWriter.ExistsReason });
        });
        var waiting = Skipped("Several keys fit.", file =>
        {
            file.ExactCopyOf = "b.gp";
            file.NeedsKeyChoice = true;
        });

        Assert.Equal(SkipKind.AlreadyThere, SkipKinds.Of(existing));
        Assert.Equal(SkipKind.WaitingForKey, SkipKinds.Of(waiting));
    }

    [Theory]
    [InlineData("Left out by the tuning filter (tuning: Standard).", "")]
    [InlineData("Left out by the key filter (key: G/Em).", "")]
    [InlineData("Left out by the tempo filter (tempo: 90 BPM).", "")]
    [InlineData("Left out by the level filter (level: 3).", "")]
    [InlineData("Left out by the level filter (level: 3).", "b.gp")]
    public void SkipKind_ASongLeftOutByAFilter_HasItsOwnLabel(string reason, string exactCopyOf)
    {
        var file = Skipped(reason, song => song.ExactCopyOf = exactCopyOf);

        Assert.Equal("Left out by a filter", SkipKinds.Label(SkipKinds.Of(file)));
    }

    [Fact]
    public void Count_ListsOnlyReasonsThatHappened_WithSongCounts()
    {
        var files = new List<FileReport>
        {
            Skipped($"{BatchProcessor.OverTheLimitStart}: Process saves 1 songs per run."),
            Skipped($"{BatchProcessor.OverTheLimitStart}: Process saves 1 songs per run."),
            Skipped("Exact copy of b.gp.", file => file.ExactCopyOf = "b.gp"),
            new() { Status = FileStatus.Success },
        };

        var counts = SkipKinds.Count(files);

        Assert.Equal([(SkipKind.DemoLimit, 2), (SkipKind.ExactCopy, 1)], counts);
        Assert.Equal("Demo limit", SkipKinds.Label(SkipKind.DemoLimit));
        Assert.Equal("Exact copies", SkipKinds.Label(SkipKind.ExactCopy));
        Assert.Equal("Same music", SkipKinds.Label(SkipKind.SameMusic));
        Assert.Equal("Already there", SkipKinds.Label(SkipKind.AlreadyThere));
        Assert.Equal("Key unclear", SkipKinds.Label(SkipKind.WaitingForKey));
        Assert.Equal("Nothing to save", SkipKinds.Label(SkipKind.NothingToSave));
    }

    [Theory]
    [InlineData(1, "1 song")]
    [InlineData(0, "0 songs")]
    [InlineData(12, "12 songs")]
    public void Songs_UsesSingularForOne(int count, string expected) => Assert.Equal(expected, ResultWords.Songs(count));

    [Theory]
    [InlineData(0, 1, "Moving 0 of 1 file, reports included…")]
    [InlineData(12, 132, "Moving 12 of 132 files, reports included…")]
    public void Moving_CountsFilesAndSaysReportsAreIncluded(int done, int total, string expected) => Assert.Equal(expected, ResultWords.Moving(done, total));

    [Theory]
    [InlineData(1, "1 file")]
    [InlineData(2, "2 files")]
    public void Files_UsesSingularForOne(int count, string expected) => Assert.Equal(expected, ResultWords.Files(count));

    [Theory]
    [InlineData(60, 12, 12, "60 parts from 12 songs")]
    [InlineData(1, 1, 1, "1 part from 1 song")]
    [InlineData(0, 3, 3, "0 parts from 3 songs")]
    [InlineData(20, 15, 40, "20 parts from 15 of 40 songs")]
    public void PartsFromSongs_NamesTheUnits(int parts, int finished, int total, string expected) =>
        Assert.Equal(expected, ResultWords.PartsFromSongs(parts, finished, total));

    [Theory]
    [InlineData(60, 12, 12, 3, "60 parts from 12 songs, 3 skipped")]
    [InlineData(48, 12, 12, 2, "48 parts from 12 songs, 2 skipped")]
    [InlineData(20, 15, 40, 1, "20 parts from 15 of 40 songs, 1 skipped")]
    [InlineData(60, 12, 12, 0, "60 parts from 12 songs")]
    public void PartsFromSongs_NamesTheSkippedSongs_OnlyWhenThereAre(int parts, int finished, int total, int skipped, string expected) =>
        Assert.Equal(expected, ResultWords.PartsFromSongs(parts, finished, total, skipped));

    [Theory]
    [InlineData(0, "0 parts")]
    [InlineData(1, "1 part")]
    [InlineData(5, "5 parts")]
    public void Parts_UsesSingularForOne(int count, string expected) => Assert.Equal(expected, ResultWords.Parts(count));

    [Theory]
    [InlineData(5, 40, "Song 5 of 40")]
    [InlineData(0, 0, "Starting…")]
    public void SongProgress_SaysWhichSongIsDone(int done, int total, string expected) => Assert.Equal(expected, ResultWords.SongProgress(done, total));

    [Fact]
    public void FileNames_SpeedFileGetsItsTempo_OncePerSpeed()
    {
        string[] outputs =
        [
            @"C:\out\song - 01.gp", @"C:\out\song - 01.mid",
            @"C:\out\song - 01 (70%).gp", @"C:\out\song - 01 (70%).mid",
            @"C:\out\song - 01 (speed-up).gp",
        ];

        var speeds = new Dictionary<string, int> { [outputs[2]] = 70, [outputs[3]] = 70 };

        string text = ResultWords.FileNames(outputs, speeds, mainTempo: 100);

        Assert.Equal("song - 01.gp, song - 01.mid, song - 01 (70%).gp = 70 BPM, song - 01 (70%).mid, song - 01 (speed-up).gp", text);
    }

    [Fact]
    public void FileNames_OnlyTheEndOfTheNameCounts_AndFullSpeedAndAddedNumbersWork()
    {
        var speeds = new Dictionary<string, int> { [@"C:\out\a (100%).gp"] = 100, [@"C:\out\a (70%) (2).gp"] = 70 };

        string text = ResultWords.FileNames(
            [@"C:\out\Rock (70%) mix - 01.gp", @"C:\out\a (100%).gp", @"C:\out\a (70%) (2).gp"], speeds, mainTempo: 120);

        Assert.Equal("Rock (70%) mix - 01.gp, a (100%).gp = 120 BPM, a (70%) (2).gp = 84 BPM", text);
    }

    [Fact]
    public void FileNames_WithoutAKnownTempo_StaysPlain()
    {
        var speeds = new Dictionary<string, int> { [@"C:\out\a (70%).gp"] = 70 };

        Assert.Equal("a (70%).gp", ResultWords.FileNames([@"C:\out\a (70%).gp"], speeds, mainTempo: 0));
    }

    [Fact]
    public void FileNames_RoundsTheTempo()
    {
        var speeds = new Dictionary<string, int> { [@"C:\out\a (60%).gp"] = 60 };

        Assert.Equal("a (60%).gp = 74 BPM", ResultWords.FileNames([@"C:\out\a (60%).gp"], speeds, mainTempo: 123));
    }

    [Fact]
    public void TheResultRow_GivesTheSpeedsOfThePart() => Assert.Contains(
        "ResultWords.FileNames(part.Outputs, part.OutputSpeeds, TempoOf(row.File))", Editing.AppSource.File("ViewModels", "ResultRow.cs"));

    [Theory]
    [InlineData(@"C:\out\Riff (70%).gp", "Riff (70%).gp")]
    [InlineData(@"C:\out\Song - 01 - Solo (70%).gp", "Song - 01 - Solo (70%).gp")]
    [InlineData(@"C:\out\Riff (99999999999%).gp", "Riff (99999999999%).gp")]
    public void FileNames_ASpeedThatIsPartOfTheName_NamesNoTempo(string output, string expected)
    {
        Assert.Equal(expected, ResultWords.FileNames([output], new Dictionary<string, int>(), mainTempo: 84));
    }

    [Theory]
    [InlineData(100, "Riff (70%).gp")]
    [InlineData(50, "Riff (70%) (50%).gp = 42 BPM")]
    public async Task ASongNamedLikeASpeed_ShowsOnlyTheSpeedItWasMadeAt_AlsoWhenTheFileWasThere(int speed, string expected)
    {
        using var folder = new TempFolder("speedname");
        string input = Path.Combine(folder.Path, "in");
        Directory.CreateDirectory(input);
        var song = TestSongs.FromAlphaTex("\\title \"T\" \\tempo 84 . :4 0.6 2.6 3.6 5.6 |");
        File.WriteAllBytes(Path.Combine(input, "Riff (70%).gp"), TestSongs.ToGuitarProBytes(song));
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(folder.Path, "out");
        settings.Output.FileNameTemplate = "{song}";
        settings.Output.IfFileExists = ExistingFileMode.Skip;
        settings.Practice.Speeds = speed.ToString(System.Globalization.CultureInfo.InvariantCulture);

        for (int run = 0; run < 2; run++)
        {
            var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
            var part = result.Files.Single().Parts.Single();

            string shown = ResultWords.FileNames(part.Outputs, part.OutputSpeeds, mainTempo: 84);

            Assert.Equal(run == 0 ? expected : expected.Replace(".gp", ".gp (exists, skipped)", StringComparison.Ordinal), shown);
        }
    }
}
