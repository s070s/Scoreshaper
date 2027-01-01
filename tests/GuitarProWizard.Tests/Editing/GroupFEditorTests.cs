using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing;

[Collection(AlphaTabCollection.Name)]
public class GroupFEditorTests
{
    private static AlphaTab.Model.Score Song() => TestSongs.FromAlphaTex("\\track \"Guitar\" :4 1.6 1.6 1.6 1.6 |");

    [Fact]
    public void Print_ThatCannotDraw_SendsToSupportAndNamesNoFolder()
    {
        var job = EditorPrint.Make(Song(), [], new PrintRequest([null]), new SheetSettings(), isDemo: false,
            _ => throw new InvalidOperationException("drawing"));

        Assert.Contains(GuitarProWizard.Core.Help.ErrorText.TryAgainOrSupport, job.Problem, StringComparison.Ordinal);
        Assert.DoesNotContain("folder", job.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void Export_ThatCannotDraw_SendsToSupportAndNamesNoFolder()
    {
        using var folder = new TempFolder("export");

        var result = EditorExport.Run(Song(), [], new ExportRequest(ExportFormat.Pdf, folder.Path, "Band", [null]), new SheetSettings(),
            new SongSaver(isDemo: false), writeSong: _ => throw new InvalidOperationException("drawing"));

        Assert.Contains(GuitarProWizard.Core.Help.ErrorText.TryAgainOrSupport, result.Problem, StringComparison.Ordinal);
        Assert.DoesNotContain("choose another folder", result.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void LookingForOneSongsCopy_NamesTheSongsWhoseCopiesCannotBeRead()
    {
        using var folder = new TempFolder("backup");
        var backups = new EditorBackups(folder.Path, isDemo: false);
        var other = new BackupInfo(Path.Combine(folder.Path, "Other.gp"), "", "Other.gp");
        backups.Write(new BackupInfo(Path.Combine(folder.Path, "Damaged.gp"), "", "Damaged.gp"), Song());
        backups.Write(other, Song());
        foreach (string copy in Directory.GetFiles(folder.Path, "Damaged*.gp"))
        {
            File.WriteAllText(copy, "damaged");
        }

        var found = backups.For(other.SongPath, out var unreadable);

        Assert.NotNull(found);
        Assert.Equal("Damaged.gp", Assert.Single(unreadable));
    }

    [Fact]
    public void ATakenTemplateName_IsRefusedWhileItIsTyped()
    {
        using var folder = new TempFolder("templates");
        var store = new TemplateStore(folder.Path, new SongFiles(_ => "", _ => false, isDemo: false), isDemo: false);
        Assert.Equal("", store.Save("Mine", Song()));
        Assert.Equal("", store.Save("Duo", Song()));
        var duo = store.Own().Single(template => template.Name == "Duo");

        Assert.Equal(store.Save("Mine", Song()), store.SaveProblem("Mine"));
        Assert.NotEqual("", store.SaveProblem("Mine"));
        Assert.Equal("", store.SaveProblem("Trio"));
        Assert.Equal(store.RenameProblem(duo, "Mine"), store.Rename(duo, "Mine"));
        Assert.Equal("", store.RenameProblem(duo, "DUO"));
    }

    [Fact]
    public void ATakenToolName_IsRefusedWithoutRenaming()
    {
        using var folder = new TempFolder("tunings");
        var store = new TuningStore(folder.Path);
        store.Save("Low", [36, 43, 48, 53, 57, 62]);
        store.Save("High", [40, 45, 50, 55, 59, 64]);

        string problem = store.RenameProblem("Low", "High");

        Assert.NotEqual("", problem);
        Assert.Equal("", store.RenameProblem("Low", "Deep"));
        Assert.Equal(["High", "Low"], store.Names);
        Assert.Equal(store.Rename("Low", "High"), problem);
    }

    [Fact]
    public void Rename_CancelAtReplace_BringsTheNameBoxBackWithWhatWasTyped()
    {
        using var folder = new TempFolder("actions");
        string path = Path.Combine(folder.Path, "a.gp");
        File.WriteAllText(path, "song");
        File.WriteAllText(Path.Combine(folder.Path, "b.gp"), "other");
        var questions = new TwoNames("b", "c");
        var actions = new EditorFileActions(questions, new SongFiles(_ => "", _ => true, isDemo: false), _ => true, isDemo: false);

        actions.Rename(path, () => "");

        Assert.Equal(["a", "b"], questions.ShownNames);
        Assert.True(File.Exists(Path.Combine(folder.Path, "c.gp")));
        Assert.Equal("other", File.ReadAllText(Path.Combine(folder.Path, "b.gp")));
    }

    [Theory]
    [InlineData("ViewModels/EditorViewModel.Export.cs", "templateStore.SaveProblem")]
    [InlineData("NewSongWindow.xaml.cs", "templates.RenameProblem(template, typed)")]
    [InlineData("ToolDialog.Saved.cs", "saved.RenameProblem(name, typed)")]
    [InlineData("PresetNameWindow.xaml.cs", "problem.Length == 0 && mayReplace(PresetName)")]
    [InlineData("ViewModels/MainViewModel.cs", "DeleteSavedPreset, MayReplacePreset)")]
    [InlineData("ViewModels/EditorViewModel.Backups.cs", "backups.For(path, out var unreadableNames)")]
    [InlineData("ViewModels/EditorViewModel.Backups.cs", "Dialogs.ShowMessage(text)")]
    [InlineData("MainWindow.xaml.cs", "viewModel.WaitForRunningBatch();")]
    [InlineData("ViewModels/MainViewModel.Run.cs", "runningBatch = previewOnly ? null : batch;")]
    [InlineData("ViewModels/MainViewModel.Run.cs", "ShowCleanResult(result, plan.Folder)")]
    [InlineData("ViewModels/MainViewModel.Run.cs", "FolderPaths.ClearsResults(lastMovedFolder, resultsSaveFolder, Results.Count)")]
    [InlineData("ViewModels/MainViewModel.Run.cs", "ResultWords.SongsInCatalogue(finished")]
    [InlineData("ViewModels/MainViewModel.Preview.cs", "Preview.PlaceText(seconds)")]
    [InlineData("PartPreview.cs", "Tell(Preview.PlaceText(shownSeconds))")]
    [InlineData("ViewModels/ResultRow.cs", "SpokenRows.KeyAndLevel(Key, Level)")]
    [InlineData("ViewModels/ResultRow.cs", "SpokenRows.Part(PlayName, Section, bars, Status)")]
    [InlineData("Sound/SampledSound.cs", "SoundBankFile.ChosenNotUsedSentence(path")]
    public void TheApp_IsWired(string file, string code) =>
        Assert.Contains(code, AppSource.File(file.Split('/')), StringComparison.Ordinal);

    // Says no at the first "Replace?" and gives a second name.
    private sealed class TwoNames(string first, string second) : IFileQuestions
    {
        public List<string> ShownNames { get; } = [];

        public string? AskName(string question, string currentName, Func<string, string> check)
        {
            ShownNames.Add(currentName);
            return ShownNames.Count == 1 ? first : second;
        }

        public bool Confirm(string question, string actionText) => false;

        public bool OpenSongHasChanges() => false;
    }
}
