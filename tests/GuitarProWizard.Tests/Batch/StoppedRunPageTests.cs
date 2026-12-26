using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Batch;

/// <summary>What the Start page gets back when a run has no result.</summary>
public sealed class StoppedRunPageTests
{
    private static readonly string[] EarlierRows = ["first", "second"];
    private static readonly string[] EarlierKeys = ["picked"];

    [Fact]
    public async Task MissingSongsFolder_SaysWhyAndBringsTheEarlierResultsAndKeysBack()
    {
        using var temp = new TempFolder("stoppedrun");
        var settings = new WizardSettings();
        settings.Input.InputFolder = Path.Combine(temp.Path, "gone");
        settings.Output.OutputFolder = Path.Combine(temp.Path, "out");
        Exception problem = await Assert.ThrowsAnyAsync<Exception>(
            () => new BatchProcessor().RunAsync(settings, previewOnly: true, null, CancellationToken.None));

        var page = StoppedRunPage.For(problem, songsDone: 0, EarlierRows, EarlierKeys);

        Assert.Equal("The run could not start", page.CardText);
        Assert.Equal("", page.TimeText);
        Assert.StartsWith("The run stopped because of a problem", page.Notice);
        Assert.Contains("songs folder does not exist", page.Notice);
        Assert.Equal(EarlierRows, page.Rows);
        Assert.Equal(EarlierKeys, page.WaitingKeys);
    }

    [Fact]
    public void Failed_AfterSomeSongs_DoesNotSayThatItNeverStarted()
    {
        var page = StoppedRunPage.For(new DirectoryNotFoundException(), songsDone: 3, EarlierRows, EarlierKeys);

        Assert.Equal("The run ended early", page.CardText);
        Assert.Contains("not there any more", page.Notice);
    }

    [Fact]
    public void Cancelled_SaysStoppedWithoutANotice()
    {
        var page = StoppedRunPage.For(new OperationCanceledException(), songsDone: 0, EarlierRows, EarlierKeys);

        Assert.Equal("Stopped", page.CardText);
        Assert.Equal("", page.TimeText);
        Assert.Equal("", page.Notice);
        Assert.Equal(EarlierRows, page.Rows);
    }

    [Fact]
    public void SizeOf_ASongDeletedAfterTheSearch_IsZero()
    {
        using var temp = new TempFolder("stoppedsize");

        Assert.Equal(0, BatchProcessor.SizeOf(Path.Combine(temp.Path, "gone.gp")));
    }
}
