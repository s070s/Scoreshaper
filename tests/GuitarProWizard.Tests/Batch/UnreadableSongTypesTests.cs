using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>A run names the songs of other programs it cannot read, and says once what to do with them.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class UnreadableSongTypesTests
{
    private const string Advice = "MusicXML or MIDI first";

    private static async Task<IReadOnlyList<string>> NoticesFor(bool hasSong, params string[] otherFiles)
    {
        using var temp = new TempFolder("othersongs");
        string input = Path.Combine(temp.Path, "in");
        Directory.CreateDirectory(input);
        if (hasSong)
        {
            File.WriteAllBytes(Path.Combine(input, "song.gp"), GuitarProWriter.ToBytes(TestSongs.FromBarFrets(3)));
        }

        foreach (string file in otherFiles)
        {
            File.WriteAllText(Path.Combine(input, file), "x");
        }

        var settings = BuiltInPresets.Create("Whole song → Guitar Pro");
        settings.Input.InputFolder = input;
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        var result = await new BatchProcessor().RunAsync(settings, previewOnly: true, null, CancellationToken.None);
        return [.. result.Notices];
    }

    private static int AdviceCount(IReadOnlyList<string> notices) => string.Join(" ", notices).Split(Advice).Length - 1;

    [Fact]
    public async Task OneSongAndPowerTabFiles_NameTheEndingAndTheAdvice()
    {
        var notices = await NoticesFor(hasSong: true, "a.ptb", "b.PTB", "c.ptb");

        Assert.Contains("Not read: 3 .ptb files. Export the .ptb songs as MusicXML or MIDI first to use them.", notices);
    }

    [Fact]
    public async Task OnlyPicturesBesideASong_GiveTheSentenceWithoutAdvice()
    {
        var notices = await NoticesFor(hasSong: true, "a.jpg", "b.png");

        Assert.Contains("Not read: 2 files of other types.", notices);
        Assert.Equal(0, AdviceCount(notices));
    }

    [Fact]
    public async Task NoSongAndPowerTabFiles_GiveTheAdviceOnce()
    {
        var notices = await NoticesFor(hasSong: false, "a.ptb", "b.tg");

        Assert.Contains("Not read: 1 .ptb file, 1 .tg file.", notices);
        Assert.Equal(1, AdviceCount(notices));
    }

    [Fact]
    public void SeveralKinds_AreAllNamedBesideTheOtherFiles()
    {
        var skipped = new SkippedFiles();
        foreach (string ending in new[] { ".ptb", ".mscz", ".txt" })
        {
            skipped.CountOtherType(ending);
        }

        Assert.Equal(
            "Not read: 1 .mscz file, 1 .ptb file, 1 file of another type. Export the .mscz and .ptb songs as MusicXML or MIDI first to use them.",
            skipped.Describe());
    }
}
