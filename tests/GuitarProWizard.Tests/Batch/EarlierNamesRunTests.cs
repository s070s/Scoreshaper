using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A song keeps the name its results have, also when the other song file of the same name comes or goes.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class EarlierNamesRunTests : IDisposable
{
    private readonly TempFolder temp = new("earliernames");
    private readonly WizardSettings settings;

    public EarlierNamesRunTests()
    {
        settings = BuiltInPresets.Create("Every 8 bars");
        settings.Input.InputFolder = Path.Combine(temp.Path, "in");
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        settings.Output.IfFileExists = ExistingFileMode.Skip;
        Directory.CreateDirectory(settings.Input.InputFolder);
    }

    public void Dispose() => temp.Dispose();

    private string AddSong(string name, int firstFret)
    {
        string path = Path.Combine(settings.Input.InputFolder, name);
        File.WriteAllBytes(path, TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(firstFret, 1, 2, 3, 4, 5, 6, 7, 8, 9)));
        return path;
    }

    private Task<BatchResult> RunAsync() => new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

    private List<string> SongFolders() => Directory.GetDirectories(settings.Output.OutputFolder)
        .Select(path => Path.GetFileName(path)!)
        .Where(name => name != ReportWriter.ReportsFolderName)
        .Order(StringComparer.Ordinal)
        .ToList();

    private static void AssertAlreadyThere(BatchResult result, string song)
    {
        var parts = result.Files.Single(file => file.RelativePath == song).Parts;
        Assert.NotEmpty(parts);
        Assert.All(parts, part => Assert.Equal((FileStatus.Skipped, PartWriter.ExistsReason), (part.Status, part.Reason)));
    }

    /// <summary>"kept": as this version writes the report; "column": a list without the song's name; "list": no list at all (2.10.0).</summary>
    private static void MakeReportOlder(string reportFolder, string age)
    {
        string list = Path.Combine(reportFolder, ReportWriter.WrittenFilesName);
        if (age == "list")
        {
            File.Delete(list);
        }
        else if (age == "column")
        {
            File.WriteAllLines(list, File.ReadAllLines(list).Select(line => string.Join('\t', line.Split('\t').Take(7))));
        }
    }

    [Theory]
    [InlineData("kept", false)]
    [InlineData("column", false)]
    [InlineData("list", false)]
    [InlineData("kept", true)]
    public async Task WithoutItsTwin_TheSongIsFoundAgain(string age, bool isUnticked)
    {
        AddSong("song.gp", 0);
        string twin = AddSong("song.gp5", 5);
        var first = await RunAsync();
        var foldersBefore = SongFolders();
        MakeReportOlder(first.ReportFolder, age);
        if (isUnticked)
        {
            settings.Input.FileTypes = [InputFileTypes.GuitarPro7];
        }
        else
        {
            File.Delete(twin);
        }

        var second = await RunAsync();

        Assert.Equal(["song (gp)", "song (gp5)"], foldersBefore);
        Assert.Equal(foldersBefore, SongFolders());
        AssertAlreadyThere(second, "song.gp");
    }

    [Theory]
    [InlineData("kept")]
    [InlineData("list")]
    public async Task WhenATwinIsAdded_TheFirstSongKeepsItsName(string age)
    {
        AddSong("song.gp", 0);
        var first = await RunAsync();
        MakeReportOlder(first.ReportFolder, age);
        AddSong("song.gp5", 5);

        var second = await RunAsync();

        Assert.Equal(["song", "song (gp5)"], SongFolders());
        AssertAlreadyThere(second, "song.gp");
    }

    private static string MoveReport(BatchResult result, string name)
    {
        string moved = Path.Combine(Path.GetDirectoryName(result.ReportFolder)!, name);
        Directory.Move(result.ReportFolder, moved);
        return moved;
    }

    private List<string> FilesOf(string folder) => Directory.GetFiles(Path.Combine(settings.Output.OutputFolder, folder), "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal)
        .Select(path => path + " " + Convert.ToBase64String(File.ReadAllBytes(path)))
        .ToList();

    [Fact]
    public async Task OfTwoSongsThatBothHadThePlainName_OnlyTheNewerKeepsIt()
    {
        string first = AddSong("song.gp", 0);
        MoveReport(await RunAsync(), "2026-01-01_00-00-00");
        string aside = Path.Combine(temp.Path, "aside.gp");
        File.Move(first, aside);
        AddSong("song.gp5", 5);
        settings.Output.IfFileExists = ExistingFileMode.Overwrite;
        MoveReport(await RunAsync(), "2026-01-02_00-00-00");
        File.Move(aside, first);
        settings.Output.IfFileExists = ExistingFileMode.Skip;
        var plainBefore = FilesOf("song");

        var third = await RunAsync();
        var fourth = await RunAsync();

        Assert.Equal(["song", "song (gp)"], SongFolders());
        AssertAlreadyThere(third, "song.gp5");
        Assert.Equal(plainBefore, FilesOf("song"));
        AssertAlreadyThere(fourth, "song.gp");
        AssertAlreadyThere(fourth, "song.gp5");
    }

    [Fact]
    public void OnATie_TheSongWhoseTypeComesFirstKeepsThePlainName()
    {
        string report = Path.Combine(settings.Output.OutputFolder, ReportWriter.ReportsFolderName, "2026-01-01_00-00-00");
        foreach (string song in new[] { "song.gp5", "song.gp" })
        {
            string part = Path.Combine(settings.Output.OutputFolder, "song", song + " part.gp");
            Directory.CreateDirectory(Path.GetDirectoryName(part)!);
            File.WriteAllText(part, song);
            WrittenLines.Add(report, settings.Output.OutputFolder, part, WrittenList.FullFolder(settings.Input.InputFolder), song);
        }

        var names = new EarlierSongNames(SavedResults.Read(settings.Output.OutputFolder), settings.Output.OutputFolder, settings.Input.InputFolder);

        Assert.True(names.OtherKeepsPlainName("song.gp5", "song.gp", "song", "song (gp)"));
        Assert.False(names.OtherKeepsPlainName("song.gp", "song.gp5", "song", "song (gp5)"));
    }
}
