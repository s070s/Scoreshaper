using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Playback;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The catalogue and each riff once in all songs are only in the full version (owner, 2027-01-01).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class DemoLibraryFeatureTests : IDisposable
{
    private const string FullVersion = "is part of the full version (one payment, free updates, 14-day refund): https://s070s.itch.io/scoreshaper";

    private readonly TempFolder temp = new("demolibrary");
    private readonly string output;

    public DemoLibraryFeatureTests()
    {
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(Path.Combine(temp.Path, "in"));
        for (int number = 1; number <= 2; number++)
        {
            File.WriteAllBytes(Path.Combine(temp.Path, "in", $"s{number}.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(1, 2, 3, number)));
        }
    }

    public void Dispose() => temp.Dispose();

    private WizardSettings SettingsFor(string preset)
    {
        var settings = BuiltInPresets.Create(preset);
        settings.Input.InputFolder = Path.Combine(temp.Path, "in");
        settings.Output.OutputFolder = output;
        return settings;
    }

    private async Task<BatchResult> Process(WizardSettings settings, bool isDemo = true) =>
        await new BatchProcessor(demoSongs: new DemoSongCount(Path.Combine(temp.Path, "count"), isDemo)).RunAsync(settings, false, null, CancellationToken.None);

    private List<string> Names() => [.. Directory.GetFiles(output, "*", SearchOption.AllDirectories).Select(file => Path.GetFileName(file))];

    [Fact]
    public async Task ANormalRun_LeavesNoCatalogue_AndKeepsTheReportAndTheLog()
    {
        var settings = SettingsFor("Every 4 bars");
        Assert.True(settings.Library.WriteCatalog);

        var result = await Process(settings);

        Assert.Equal(2, result.Successful);
        Assert.DoesNotContain(Names(), name => name is "catalog.csv" or "catalog.html" or "part-index.tsv");
        Assert.Contains("report.csv", Names());
        Assert.Contains("log.txt", Names());
        Assert.DoesNotContain(result.Notices, notice => notice.Contains("part of the full version", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SettingsWithBothOn_RunWithoutThem_SayItOnce_AndStayAsTheyAre()
    {
        var settings = SettingsFor("Every 4 bars");
        settings.PresetName = BuiltInPresets.CustomPresetName;
        settings.Duplicates.AcrossSongs = true;
        new SettingsStore(Path.Combine(temp.Path, "saved")).SaveLast(settings);
        string file = Assert.Single(Directory.GetFiles(Path.Combine(temp.Path, "saved"), "*.json", SearchOption.AllDirectories));
        string before = File.ReadAllText(file);
        WizardSettings opened = SettingsStore.LoadFile(file, out string error, out _)!;
        Assert.Equal("", error);

        var result = await Process(opened);

        Assert.Equal(2, result.Files.Count(song => song.Parts.All(part => part.Status == FileStatus.Success)));
        Assert.DoesNotContain(Names(), name => name is "catalog.csv" or "catalog.html" or "part-index.tsv");
        string notice = Assert.Single(result.Notices, notice => notice.Contains("part of the full version", StringComparison.Ordinal));
        Assert.Equal($"This run was made without a setting of the full version. Each riff once in all songs {FullVersion}", notice);
        Assert.Equal(NoticeAction.Buy, result.ActionOf(notice));
        Assert.True(opened.Duplicates.AcrossSongs && opened.Library.WriteCatalog);
        Assert.Equal(before, File.ReadAllText(file));
    }

    [Fact]
    public async Task EveryReadyPresetThatNeedsOneOfThem_IsMarkedAndRefused_TheOthersRun()
    {
        string[] needing = [.. BuiltInPresets.Names.Where(name => DemoFeatures.NeededBy(BuiltInPresets.Create(name)) is not null)];
        Assert.Contains(BuiltInPresets.OneBarRiffsPresetName, needing);
        Assert.Contains("Catalogue of all songs, no new song files", needing);

        foreach (string name in BuiltInPresets.Names)
        {
            bool isRefused = needing.Contains(name);
            Assert.Equal(isRefused ? $"{name} · Full version" : name, PresetGuide.Describe(name, isDemo: true).ListName);
            Assert.Equal(name, PresetGuide.Describe(name, isDemo: false).ListName);
            var problems = SettingsValidator.Validate(BuiltInPresets.Create(name), checkFolders: false, isDemo: true);
            Assert.Equal(isRefused, problems.Any(problem => problem.StopsRun && problem.Message.EndsWith(FullVersion, StringComparison.Ordinal)));
            Assert.Empty(SettingsValidator.Validate(BuiltInPresets.Create(name), checkFolders: false, isDemo: false));
        }

        foreach (string name in needing)
        {
            var refusal = await Assert.ThrowsAsync<ArgumentException>(() => Process(SettingsFor(name)));
            Assert.Contains(FullVersion, refusal.Message);
        }

        Assert.False(Directory.Exists(output));
    }

    [Fact]
    public async Task TheFullVersion_WritesTheCatalogueAndTheList()
    {
        var settings = SettingsFor("Every 4 bars");
        settings.Duplicates.AcrossSongs = true;

        await Process(settings, isDemo: false);

        Assert.Contains("catalog.csv", Names());
        Assert.Contains("part-index.tsv", Names());
    }

    [Fact]
    public void TheCommandLine_RefusesThemBeforeTheRun()
    {
        string program = File.ReadAllText(RepositoryFile.Path("src", "GuitarProWizard.Cli", "Program.cs")).ReplaceLineEndings("\n");

        Assert.Contains("Console.Error.WriteLine(DemoLimits.FeatureSentence(feature));\n            return CommandLineExit.BadArguments;", program);
        Assert.Equal(FullVersionFeature.Catalogue, DemoFeatures.NeededBy(BuiltInPresets.Create("Catalogue of all songs, no new song files")));
        Assert.Equal(FullVersionFeature.RiffLibrary, DemoFeatures.NeededBy(BuiltInPresets.Create(BuiltInPresets.OneBarRiffsPresetName)));
        Assert.Null(DemoFeatures.NeededBy(new WizardSettings()));
    }

    [Fact]
    public void TheWindow_ShowsBothAsOff_WithTheSentence()
    {
        string page = AppSource.File("SettingsPage.xaml");

        Assert.Contains("Reason=\"{Binding Settings.Texts.AcrossSongsReason}\"", page);
        Assert.Contains("Text=\"{Binding ListName}\"", AppSource.File("MainWindow.xaml"));
        Assert.Contains("get => HasFullVersionSettings && settings.Duplicates.AcrossSongs;", AppSource.File("ViewModels", "SettingsViewModel.More.cs"));
        Assert.Contains("get => HasFullVersionSettings && SettingRules.WantsCatalog(WriteCatalog, Format);", AppSource.File("ViewModels", "SettingsViewModel.Library.cs"));
    }
}
