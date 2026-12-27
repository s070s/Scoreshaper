using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>Two PCs that save into one folder: each has its own unfinished file, and neither takes the other's finished one.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class UnfinishedFileTests : IDisposable
{
    private readonly TempFolder temp = new("unfinished");
    private readonly string input;
    private readonly string output;

    public UnfinishedFileTests()
    {
        input = Path.Combine(temp.Path, "in");
        output = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(input);
        File.WriteAllBytes(Path.Combine(input, "song.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(0, 2, 3, 5)));
    }

    public void Dispose() => temp.Dispose();

    private WizardSettings Settings(ExistingFileMode mode)
    {
        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = output;
        settings.Output.IfFileExists = mode;
        return settings;
    }

    [Fact]
    public async Task AnUnfinishedFileOfAnotherProgramUnderTheOldName_IsNotInTheWay()
    {
        var settings = Settings(ExistingFileMode.Overwrite);
        var planned = await new BatchProcessor().RunAsync(settings, true, null, CancellationToken.None);
        string path = planned.Files.Single().Parts.Single().Outputs.Single();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var locked = new FileStream(path + PartWriter.TemporarySuffix, FileMode.Create, FileAccess.ReadWrite, FileShare.None);

        var result = await new BatchProcessor().RunAsync(settings, false, null, CancellationToken.None);

        Assert.Equal(FileStatus.Success, result.Files.Single().Parts.Single().Status);
        Assert.True(File.Exists(path));
    }

    [Theory]
    [InlineData(ExistingFileMode.Skip)]
    [InlineData(ExistingFileMode.AddNumber)]
    public async Task AFileThatComesWhileThePartIsWritten_IsLeftAsItIs(ExistingFileMode mode)
    {
        byte[] otherBytes = [1, 2, 3];
        string taken = "";
        void Write(string path, byte[] bytes)
        {
            File.WriteAllBytes(path, bytes);
            if (taken.Length == 0)
            {
                taken = path[..^PartWriter.TemporaryPath("").Length];
                File.WriteAllBytes(taken, otherBytes);
            }
        }

        var result = await new BatchProcessor(writeFile: Write).RunAsync(Settings(mode), false, null, CancellationToken.None);

        var part = result.Files.Single().Parts.Single();
        Assert.Equal(otherBytes, File.ReadAllBytes(taken));
        Assert.Empty(Directory.GetFiles(output, "*" + PartWriter.TemporarySuffix, SearchOption.AllDirectories));
        if (mode == ExistingFileMode.Skip)
        {
            Assert.Equal(PartWriter.ExistsReason, part.Reason);
            return;
        }

        Assert.Equal(FileStatus.Success, part.Status);
        string written = part.Outputs.Single();
        Assert.NotEqual(taken, written);
        Assert.True(File.Exists(written));
    }

    [Fact]
    public void TryMoveIntoPlace_ReplacesOnlyWhenItMay()
    {
        string finalPath = Path.Combine(temp.Path, "a.gp");
        string unfinished = PartWriter.TemporaryPath(finalPath);
        File.WriteAllBytes(finalPath, [1]);
        File.WriteAllBytes(unfinished, [2]);

        Assert.False(PartWriter.TryMoveIntoPlace(unfinished, finalPath, mayReplace: false));
        Assert.Equal([1], File.ReadAllBytes(finalPath));
        Assert.False(File.Exists(unfinished));

        File.WriteAllBytes(unfinished, [2]);
        Assert.True(PartWriter.TryMoveIntoPlace(unfinished, finalPath, mayReplace: true));
        Assert.Equal([2], File.ReadAllBytes(finalPath));
    }

    [Fact]
    public void APathOf250Characters_KeepsItsName_AndCanBeWritten()
    {
        string extension = GuitarProWriter.Extension;
        string name = new('n', FileNamer.MaxPathLength - temp.Path.Length - 1 - extension.Length);
        string finalPath = Path.Combine(temp.Path, name + extension);
        Assert.Equal(FileNamer.MaxPathLength, finalPath.Length);

        Assert.Equal(name, FileNamer.FitFileName(temp.Path, name, extension));
        File.WriteAllBytes(PartWriter.TemporaryPath(finalPath), [1]);
        Assert.True(PartWriter.TryMoveIntoPlace(PartWriter.TemporaryPath(finalPath), finalPath, mayReplace: false));
    }
}
