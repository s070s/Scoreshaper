using System.Globalization;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>
/// What a run writes: the tunings in a file name, one and many in its sentences, the time column of report.csv, the command line's own words and
/// the dates of its files.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RunWordsTests : IDisposable
{
    private const string Guitar = "\\track \"Guitar\" :4 0.6 12.1 5.3 r |";
    private const string Dropped = "\\track \"Dropped\" \\tuning E4 B3 G3 D3 A2 D2 :4 0.6 12.1 5.3 r |";
    private const string Bass = "\\track \"Bass\" \\instrument 33 \\tuning G2 D2 A1 E1 :4 0.4 3.4 r r |";
    private const string Drums = "\\track \"Drums\" \\instrument percussion :4 36 38 42 r |";

    private readonly TempFolder temp = new("run-words");

    public void Dispose() => temp.Dispose();

    private WizardSettings SongWithFourTracks(string template)
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TrackSongs.Build(Guitar, Dropped, Bass, Drums)));
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Output.FileNameTemplate = template;
        return settings;
    }

    private static async Task<List<string>> FileNamesOf(WizardSettings settings)
    {
        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        var paths = result.Files.SelectMany(file => file.Parts).SelectMany(part => part.Outputs);
        return [.. paths.Select(path => Path.GetFileNameWithoutExtension(path).TrimEnd()).Order()];
    }

    [Fact]
    public async Task OneFilePerTrack_NamesTheTuningOfItsOwnTrack_AndADrumFileNone()
    {
        var settings = SongWithFourTracks("{track} {tuning}");
        settings.Tracks.OutputFiles = OutputFilesMode.OnePerTrack;

        Assert.Equal(["Bass Standard", "Dropped Drop D", "Drums", "Guitar Standard"], await FileNamesOf(settings));
    }

    [Fact]
    public async Task AllTracksTogether_StillNameEveryTuning()
    {
        var settings = SongWithFourTracks("{tuning}");

        Assert.Equal(["Standard, Drop D"], await FileNamesOf(settings));
    }

    [Theory]
    [InlineData("5", "bar 5")]
    [InlineData("5-8", "bars 5-8")]
    [InlineData("1, 3", "bars 1, 3")]
    [InlineData("1 (beats 3-4)", "bar 1 (beats 3-4)")]
    [InlineData("4-6 (pickup + 2)", "bars 4-6 (pickup + 2)")]
    public void BarsInWords_SayBarForOneBar(string bars, string words)
    {
        Assert.Equal(words, BarRanges.InWords(bars));
    }

    [Fact]
    public void ReportCsv_SaysBarForAPartOfOneBar_AndAnOlderListWithBarsStillMatches()
    {
        var file = new FileReport { RelativePath = "a.gp", Status = FileStatus.Success };
        file.Parts.Add(new PartReport { PartNumber = 1, Status = FileStatus.Success, OriginalBars = "5" });

        Assert.Contains("\"bar 5\"", ReportWriter.BuildCsv([file]), StringComparison.Ordinal);
        Assert.True(ReportWriter.SameBars("bar 5", "5"));
        Assert.True(ReportWriter.SameBars("bars 5", "5"));
        Assert.False(ReportWriter.SameBars("bar 4", "5"));
    }

    [Theory]
    [InlineData(1, "1 cut was left out so held notes stay whole; that part is longer.")]
    [InlineData(2, "2 cuts were left out so held notes stay whole; those parts are longer.")]
    public void TheHeldNoteNote_CountsOneCutAsTwo(int cuts, string warning)
    {
        var one = new FileReport { Warnings = ["1 " + BeatChunker.LeftOutOneCutText] };
        var other = new FileReport { Warnings = [warning] };

        string line = RunSizeNotices.HeldNoteLine(new BatchResult { Files = [one, other] });

        Assert.Contains($"{cuts + 1} cuts in 2 songs were left out", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(1, "the first one stays in.")]
    [InlineData(2, "the first 2 stay in.")]
    public void RepeatsToKeep_StayInOneOrMany(int copies, string ending)
    {
        var settings = new WizardSettings { Duplicates = { Mode = DuplicateRemovalMode.InWholeSong, Keep = KeepWhichCopies.First, CopiesToKeep = copies } };

        Assert.Contains(ending, ResultSentences.Duplicates(settings), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ViewModels/ResultRow.cs", "BarRanges.InWords(OriginalBars)")]
    [InlineData("ViewModels/SongLookups.cs", "\"1 song\"")]
    [InlineData("EditorOverview.cs", "\"cell\")")]
    [InlineData("ViewModels/MainViewModel.Run.cs", "\"stays\" : \"stay\"")]
    [InlineData("Dialogs.cs", "*.kar")]
    public void TheAppsSentences_UseTheRightWords(string file, string words)
    {
        Assert.Contains(words, AppSource.File(file.Split('/')), StringComparison.Ordinal);
    }

    private static List<double> TimesOf(FileReport file) =>
        [.. ReportWriter.BuildCsv([file]).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(line => double.Parse(line.Split("\",\"")[15], CultureInfo.InvariantCulture))];

    [Fact]
    public void TimeTaken_OfASongRow_IsOnlyWhatNoPartRowHas()
    {
        var file = new FileReport { RelativePath = "a.gp", Status = FileStatus.Success, TimeTaken = TimeSpan.FromSeconds(10), SongSheet = "a - sheets.pdf" };
        for (int number = 1; number <= 3; number++)
        {
            file.Parts.Add(new PartReport { PartNumber = number, Status = FileStatus.Success, TimeTaken = TimeSpan.FromSeconds(2) });
        }

        Assert.Equal([2.0, 2.0, 2.0, 4.0], TimesOf(file));
    }

    [Fact]
    public void TimeTaken_OfAFailedSongWithoutParts_IsItsWholeTime()
    {
        var file = new FileReport { RelativePath = "a.gp", Status = FileStatus.Failed, TimeTaken = TimeSpan.FromSeconds(10) };

        Assert.Equal([10.0], TimesOf(file));
    }

    private static void AssertNoWindowWords(string line)
    {
        Assert.DoesNotContain("press", line, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("gear", line, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("More >", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheCommandLine_SaysExistingFilesAndUnclearKeysItsOwnWay()
    {
        var settings = SongWithFourTracks("{song}");
        settings.Output.IfFileExists = ExistingFileMode.Skip;
        await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        var second = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);
        second.AddNotice("1 song has an unclear key, press \"Move chosen songs\".", NoticeAction.ChooseKeys);

        var lines = CommandLineNotices.Of(second);

        Assert.Contains(lines, line => line.Contains("--settings", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Contains("unclear key", StringComparison.Ordinal));
        lines.ForEach(AssertNoWindowWords);
    }

    [Fact]
    public void TheCommandLine_HasNoButtonsToPress()
    {
        CommandLineNotices.Advice[] advices =
        [
            CommandLineNotices.ReplaceAdvice, CommandLineNotices.OldFilesAdvice, CommandLineNotices.RunAgainAdvice, CommandLineNotices.RenamedAdvice,
        ];

        foreach (var advice in advices)
        {
            string line = CommandLineNotices.ForCommandLine("The drive is full, " + advice.App);
            Assert.Equal("The drive is full, " + advice.CommandLine, line);
            AssertNoWindowWords(line);
        }

        AssertNoWindowWords(CommandLineOptions.Usage);
        string program = AppSource.File("..", "GuitarProWizard.Cli", "Program.cs");
        Assert.Contains("CommandLineNotices.Of(result)", program, StringComparison.Ordinal);
        Assert.Contains("CommandLineNotices.ForCommandLine(diskProblem)", program, StringComparison.Ordinal);
        Assert.Contains("Console.Error.WriteLine(problem.Message)", program, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Split every track separately", "Preset \"Split every track separately\" is an old name. It still works as before; no preset of today makes the same files.")]
    [InlineData("One file per track", "Preset \"One file per track\" is now called \"Whole songs, one file per track\".")]
    public void AnOldPresetName_GetsTheLineThatFitsIt(string asked, string line)
    {
        Assert.Equal(line, CommandLineNotices.OldPresetLine(asked, BuiltInPresets.RenamedTo(asked)!));
    }

    [Fact]
    public void FileDatesUnderThai_UseTheOrdinaryYear()
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("th-TH");
        try
        {
            var log = new RunLog();
            log.Write("x");
            File.WriteAllText(Path.Combine(temp.Path, "presets.json"), "{ \"Bad\": 5 }");
            new SettingsStore(temp.Path).LoadUserPresets();

            string year = DateTime.Now.Year.ToString(CultureInfo.InvariantCulture);
            Assert.StartsWith(year, log.Lines[0], StringComparison.Ordinal);
            Assert.Single(Directory.GetFiles(temp.Path, $"presets.damaged-{year}-*.json"));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
