using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

public sealed class OneWindowTests
{
    // Only a failing test waits this long; a busy PC may need some seconds.
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(100);

    private readonly string name = "ScoreShaper-test-" + Guid.NewGuid().ToString("N");

    /// <summary>The first start, on a thread of its own as another program is; it closes when told to.</summary>
    private Thread FirstStart(ManualResetEventSlim isOpen, ManualResetEventSlim close, ManualResetEventSlim shown)
    {
        var thread = new Thread(() =>
        {
            using var first = OneWindow.TryTake(name, Short);
            first!.WhenAskedToShow(shown.Set);
            isOpen.Set();
            close.Wait(Long);
        });
        thread.Start();
        Assert.True(isOpen.Wait(Long));
        return thread;
    }

    [Fact]
    public void ASecondStartEnds_AndAsksTheOpenWindowToComeForward_TheNextOneAfterItStarts()
    {
        using var isOpen = new ManualResetEventSlim();
        using var close = new ManualResetEventSlim();
        using var shown = new ManualResetEventSlim();
        var first = FirstStart(isOpen, close, shown);

        using var second = OneWindow.TryTake(name, Short);

        Assert.Null(second);
        Assert.True(shown.Wait(Long));
        close.Set();
        first.Join();
        using var next = OneWindow.TryTake(name, Short);
        Assert.NotNull(next);
    }

    [Fact]
    public void WhileTheFirstOneIsClosing_TheSecondWaitsAndStarts()
    {
        using var isOpen = new ManualResetEventSlim();
        using var close = new ManualResetEventSlim();
        using var shown = new ManualResetEventSlim();
        var first = FirstStart(isOpen, close, shown);
        // A thread of its own: a timer needs a pool thread, and the other tests may hold them all.
        var closing = new Thread(() =>
        {
            Thread.Sleep(Short);
            close.Set();
        });
        closing.Start();

        using var second = OneWindow.TryTake(name, Long);

        Assert.NotNull(second);
        closing.Join();
        first.Join();
    }

    [Fact]
    public void TheApp_TakesTheOneWindowBeforeItStartsAnything()
    {
        string source = AppSource.File("App.xaml.cs");

        int taken = source.IndexOf("OneWindow.TryTake(", StringComparison.Ordinal);
        Assert.InRange(taken, 0, source.IndexOf("base.OnStartup(e);", StringComparison.Ordinal));
    }
}
