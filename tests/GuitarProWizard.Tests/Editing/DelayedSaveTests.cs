using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Many changes in a row write the settings once (R15-S18-004).</summary>
public class DelayedSaveTests
{
    private string state = "old";
    private readonly List<string> written = [];

    private DelayedSave Save() => new(() => written.Add(state), () => { }, () => { });

    [Fact]
    public void ManyCallsInARow_WriteOnceWhenTheWaitIsOver()
    {
        var save = Save();

        for (int step = 0; step < 300; step++)
        {
            save.Ask();
        }

        Assert.Empty(written);
        save.WriteWaiting();
        save.WriteWaiting();
        Assert.Equal(["old"], written);
    }

    [Fact]
    public void WithNothingWaiting_NothingIsWritten()
    {
        Save().WriteWaiting();

        Assert.Empty(written);
    }

    [Fact]
    public void AWaitingSave_WritesTheStateOfThatMoment_SoAResetStays()
    {
        var save = Save();
        state = "changed";
        save.Ask();
        state = "reset";

        save.WriteWaiting();

        Assert.Equal(["reset"], written);
    }
}
