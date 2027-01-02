using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Batch;

/// <summary>The Demo's Preview covers the first 10 songs of a folder (owner, 2027-01-01).</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class DemoPreviewTests : IDisposable
{
    private readonly TempFolder temp = new("demopreview");
    private readonly WizardSettings settings = BuiltInPresets.Create("Every 4 bars");

    public DemoPreviewTests()
    {
        settings.Input.InputFolder = Path.Combine(temp.Path, "in");
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        Directory.CreateDirectory(settings.Input.InputFolder);
    }

    public void Dispose() => temp.Dispose();

    private DemoSongCount Count(bool isDemo = true) => new(Path.Combine(temp.Path, "count"), isDemo);

    private void AddSongs(int count)
    {
        for (int number = 1; number <= count; number++)
        {
            File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, $"s{number:00}.gp"), TestSongs.ToGuitarProBytes(TestSongs.FromBarFrets(number, 1, 2, 3)));
        }
    }

    private Task<BatchResult> Preview(bool isDemo = true) =>
        new BatchProcessor(demoSongs: Count(isDemo)).RunAsync(settings, true, null, CancellationToken.None);

    [Fact]
    public async Task TwelveSongs_TenArePlanned_FiveOfThemPastTheLimit_TwoNotRead()
    {
        AddSongs(12);

        var preview = await Preview();

        Assert.Equal((5, 7), (preview.Successful, preview.Skipped));
        Assert.Equal(["s06.gp", "s07.gp", "s08.gp", "s09.gp", "s10.gp"],
            preview.Files.Where(file => file.Reason == "Over the Demo limit: the Demo saves 5 songs in total.").Select(file => file.RelativePath));
        Assert.All(preview.Files.Take(10), file => Assert.NotEmpty(file.Parts));
        var notRead = preview.Files.Skip(10).ToList();
        Assert.Equal(["s11.gp", "s12.gp"], notRead.Select(file => file.RelativePath));
        Assert.All(notRead, file => Assert.Equal(("Not looked at: a Preview of the Demo covers the first 10 songs.", 0, null, SkipKind.DemoLimit), (file.Reason, file.Parts.Count, file.Facts, SkipKinds.Of(file))));
        string notice = Assert.Single(preview.Notices, notice => notice.StartsWith("Demo version", StringComparison.Ordinal));
        Assert.Equal(
            "Demo version: the songs folder has 12 songs, and this Preview covers the first 10 by name. The Demo saves 5 songs in total (0 used so far). " +
            "The songs past that are marked \"Over the Demo limit\". The full version (one payment, free updates, 14-day refund) previews and processes every song: https://s070s.itch.io/scoreshaper",
            notice);
        Assert.Equal(NoticeAction.Buy, preview.ActionOf(notice));
        Assert.Equal(0, Count().Read().Used);
    }

    [Fact]
    public async Task ASongWithAPlace_IsReady_BesideTheSongsThatStillGetOne()
    {
        AddSongs(7);
        Count().Take(DemoSongCount.IdOf(Path.Combine(settings.Input.InputFolder, "s07.gp")));
        Enumerable.Range(0, 2).ToList().ForEach(number => Count().Take($"1-{number}"));

        var preview = await Preview();

        Assert.Equal(["s01.gp", "s02.gp", "s07.gp"], preview.Files.Where(file => file.Status == FileStatus.Success).Select(file => file.RelativePath));
    }

    [Fact]
    public async Task ATwinThatIsLeftOut_UsesNoPlace()
    {
        AddSongs(6);
        var twin = TestSongs.FromBarFrets(1, 1, 2, 3);
        twin.Title = "The same music under another title";
        File.WriteAllBytes(Path.Combine(settings.Input.InputFolder, "s01b.gp"), TestSongs.ToGuitarProBytes(twin));
        settings.Library.SkipSameMusic = true;

        var preview = await Preview();

        Assert.Equal(5, preview.Successful);
        Assert.Equal("s01.gp", preview.Files.Single(file => file.RelativePath == "s01b.gp").SameMusicAs);
        Assert.StartsWith(BatchProcessor.OverTheLimitStart, preview.Files.Single(file => file.RelativePath == "s06.gp").Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheFullVersion_PreviewsAll()
    {
        AddSongs(12);

        var preview = await Preview(isDemo: false);

        Assert.Equal(12, preview.Successful);
        Assert.False(Directory.Exists(Path.Combine(temp.Path, "count")));
    }
}
