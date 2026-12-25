using GuitarProWizard.Core.Library;
using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.Library;

public sealed class SongLookupTests
{
    [Fact]
    public void AStoppedReading_IsNeededAgain_AndAFinishedOneIsNot()
    {
        var mark = new ReadingMark();
        mark.Start("songs");
        Assert.False(mark.IsNeeded("songs"));

        mark.Stop();
        Assert.True(mark.IsNeeded("songs"));

        mark.Start("songs");
        mark.Finish();
        mark.Stop();
        Assert.False(mark.IsNeeded("songs"));

        mark.Forget();
        Assert.True(mark.IsNeeded("songs"));
    }

    [Fact]
    public void TheSettingsPages_StopBothMarks_AndEndTheBusyState()
    {
        string source = AppSource.File("ViewModels", "SongLookups.cs");

        Assert.Contains("tracksMark.Stop();", source);
        Assert.Contains("foundMark.Stop();", source);
        Assert.Contains("stop.Token.ThrowIfCancellationRequested();", source);
    }
}
