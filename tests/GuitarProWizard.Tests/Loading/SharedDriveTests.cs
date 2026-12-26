using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Watching;

namespace GuitarProWizard.Tests.Loading;

/// <summary>One folder under a drive letter and under its network name. A temp folder plays Z:\Tabs, a handed-in translation plays Windows.</summary>
public sealed class SharedDriveTests : IDisposable
{
    private const string ShareName = @"\\NAS\Band\Tabs";

    private readonly TempFolder temp = new("shared-drive");
    private int questions;

    public void Dispose() => temp.Dispose();

    private string Songs => Path.Combine(temp.Path, "songs");

    private IDisposable ConnectTheShare() => RealPaths.AskInstead(path =>
    {
        questions++;
        return path.StartsWith(Songs, StringComparison.OrdinalIgnoreCase) ? ShareName + path[Songs.Length..] : path;
    });

    private (string Song, string Part) SongAndPart()
    {
        string results = Directory.CreateDirectory(Path.Combine(Songs, "Riffs")).FullName;
        string song = Path.Combine(Songs, "A.gp");
        string part = Path.Combine(results, "Made.gp");
        File.WriteAllText(song, "a song");
        File.WriteAllText(part, "a part");
        return (song, part);
    }

    [Fact]
    public void AScan_LeavesOutTheSaveFolderUnderItsNetworkName()
    {
        var (song, _) = SongAndPart();
        using var share = ConnectTheShare();

        var found = SourceScanner.Scan(new InputSettings { InputFolder = Songs }, ShareName + @"\Riffs");

        Assert.Equal([song], found);
    }

    [Fact]
    public void TheWatcher_AsksForBothFoldersOnce_AndTakesNoPartForASong()
    {
        var (song, part) = SongAndPart();
        using var share = ConnectTheShare();
        using var watcher = new FolderWatcher(new InputSettings { InputFolder = Songs }, ShareName + @"\Riffs", _ => { });
        int questionsAtTheStart = questions;

        Assert.False(watcher.IsSongFile(part));
        Assert.True(watcher.IsSongFile(song));
        Assert.Equal(questionsAtTheStart, questions);
    }

    [Fact]
    public void TheSameFolderUnderBothNames_IsRefused_AndNeverCleaned()
    {
        SongAndPart();
        using var share = ConnectTheShare();
        var settings = new WizardSettings();
        settings.Input.InputFolder = Songs;
        settings.Output.OutputFolder = ShareName;

        Assert.Contains(SettingsValidator.Validate(settings), problem => problem.Field == "Output.OutputFolder");
        Assert.Contains("could delete your songs", OutputCleaner.Plan(Songs, ShareName).Problem);
    }

    [Fact]
    public void ATranslationThatFails_GivesTheWrittenPath()
    {
        using var share = RealPaths.AskInstead(_ => "");

        Assert.Equal(Path.GetFullPath(Songs), RealPaths.Of(Songs));
    }
}
