using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.Tests.Batch;

public sealed class RunSizeGuardTests
{
    [Fact]
    public void MayWrite_BelowTheLimit_NeverAsks()
    {
        var questions = new List<int>();
        var guard = new RunSizeGuard(2000, written => { questions.Add(written); return true; }, () => { });

        Assert.True(guard.MayWrite(1000));
        Assert.True(guard.MayWrite(1000));

        Assert.Empty(questions);
        Assert.Equal(2000, guard.FilesWritten);
    }

    [Fact]
    public void MayWrite_AtTheFileThatCrossesTheLimit_AsksOnceAndGoesOnAfterYes()
    {
        var questions = new List<int>();
        var guard = new RunSizeGuard(2000, written => { questions.Add(written); return true; }, () => { });

        Assert.True(guard.MayWrite(1999));
        Assert.True(guard.MayWrite(2));
        Assert.True(guard.MayWrite(500));

        Assert.Equal([1999], questions);
        Assert.False(guard.WasStopped);
        Assert.Equal(2501, guard.FilesWritten);
    }

    [Fact]
    public void MayWrite_AfterNo_StopsTheRunAndWritesNothingMore()
    {
        int stops = 0;
        var guard = new RunSizeGuard(2000, _ => false, () => stops++);
        guard.MayWrite(1999);

        Assert.False(guard.MayWrite(2));
        Assert.False(guard.MayWrite(1));

        Assert.Equal(1, stops);
        Assert.True(guard.WasStopped);
        Assert.Equal(1999, guard.FilesWritten);
    }

    [Fact]
    public async Task Use_IsSeenByTheWorkerThreadsOfARun()
    {
        var guard = new RunSizeGuard(10, _ => true, () => { });
        Assert.Null(RunSizeGuard.Current);

        using (guard.Use())
        {
            Assert.Same(guard, await Task.Run(() => RunSizeGuard.Current));
            Assert.Same(guard, await Task.Run(() => Parallel.For(0, 4, _ => { }) is { IsCompleted: true } ? RunSizeGuard.Current : null));
        }

        Assert.Null(RunSizeGuard.Current);
    }
}
