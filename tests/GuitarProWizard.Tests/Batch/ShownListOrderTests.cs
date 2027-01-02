using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Saved lists and the songs of a Demo run follow the shown order: accents and capitals do not count, and 2 stands before 10.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class ShownListOrderTests : IDisposable
{
    private static readonly string[] SavedNames = ["Riff 10", "Ώρα", "Riff 2", "Αγάπη"];
    private static readonly string[] ShownNames = ["Riff 2", "Riff 10", "Αγάπη", "Ώρα"];

    private readonly TempFolder temp = new("shownorder");

    public void Dispose() => temp.Dispose();

    [Fact]
    public void SavedTuningsAndScales_AreListedInTheShownOrder()
    {
        var tunings = new TuningStore(temp.Path);
        var scales = new CustomScaleStore(temp.Path);
        foreach (string name in SavedNames)
        {
            Assert.Equal("", tunings.Save(name, [36, 43, 48, 53, 57, 62]));
            Assert.Equal("", scales.Save(name, CustomScaleStore.MaskOf([0, 3, 7])));
        }

        Assert.Equal(ShownNames, tunings.Names);
        Assert.Equal(ShownNames, scales.Names);
    }

    [Fact]
    public void SavedPatternsAndTemplates_AreListedInTheShownOrder()
    {
        var patterns = new PatternLibraryStore(temp.Path, withBuiltIn: false);
        var templates = new TemplateStore(temp.Path, isDemo: false);
        var song = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"Lead\" :4 2.6 3.6 3.6 3.6 |");
        var settings = new Dictionary<string, string> { ["rhythm"] = "D-DU-UDU", ["order"] = "6 5 4 3 2 1" };
        foreach (string name in SavedNames)
        {
            Assert.Equal("", patterns.Save(new LibraryPattern(name, "", PatternKinds.Strum, settings)));
            Assert.Equal("", templates.Save(name, song));
        }

        Assert.Equal(ShownNames, patterns.Names(PatternKinds.Strum));
        Assert.Equal(ShownNames, patterns.All.Select(pattern => pattern.Name));
        Assert.Equal(ShownNames, templates.Own().Select(template => template.Name));
    }

    [Fact]
    public void TheOtherSavedListsAndThePresets_UseTheSameOrder()
    {
        foreach (string store in new[] { "BendPresetStore", "KeyswitchMapStore", "KitStore", "RemapTableStore" })
        {
            string source = AppSource.File("..", "GuitarProWizard.Core", "Editing", store + ".cs");
            Assert.Contains("Keys.Order(Library.ShownText.Order)", source);
        }

        string viewModel = AppSource.File("ViewModels", "MainViewModel.cs");
        Assert.DoesNotContain("userPresets.Keys.Order()", viewModel);
        Assert.Contains("userPresets.Keys.Order(Core.Library.ShownText.Order)", viewModel);
        Assert.Contains("files.Order(Core.Library.ShownText.Order).Select(SizeOf)", AppSource.File("ViewModels", "MainViewModel.FrontPage.cs"));
    }

    [Fact]
    public async Task ADemo_TakesTheFirstSongsOfTheShownOrder()
    {
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        for (int number = 1; number <= 12; number++)
        {
            var score = TestSongs.FromBarFrets(number, 1, 2, 3, 4, 5, 6, 7);
            File.WriteAllBytes(Path.Combine(input, $"{number} - A.gp"), TestSongs.ToGuitarProBytes(score));
        }

        var settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");

        var preview = await new BatchProcessor(demoSongs: new DemoSongCount(temp.Path, isDemo: true, places: 10)).RunAsync(settings, true, null, CancellationToken.None);

        var leftOut = preview.Files.Where(file => file.Reason == BatchProcessor.NotInPreviewReason)
            .Select(file => file.RelativePath)
            .Order(StringComparer.Ordinal);
        Assert.Equal(["11 - A.gp", "12 - A.gp"], leftOut);
    }
}
