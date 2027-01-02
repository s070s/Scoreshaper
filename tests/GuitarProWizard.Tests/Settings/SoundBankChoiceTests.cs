using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Editing;

// Not namespace ...Tests.Settings: that name would hide the "Settings" variables of the other tests.
namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>A sound bank is checked before it is taken; the last choice counts, also one made during the check (SS-QB9-C17-C01).</summary>
public class SoundBankChoiceTests
{
    private readonly TaskCompletionSource<string> check = new();
    private SoundSettings sound = new() { BankPath = "old.sf2" };
    private int saves;

    private SoundBankChoice Choice() => new(() => sound, () => saves++, _ => check.Task);

    [Fact]
    public async Task AGoodBank_IsTakenAfterTheCheck()
    {
        var choosing = Choice().Choose("m/new.sf2");
        Assert.Equal(("old.sf2", 0), (sound.BankPath, saves));

        check.SetResult("");

        Assert.Equal("new.sf2 is used from the next Play.", await choosing);
        Assert.Equal(("m/new.sf2", 1), (sound.BankPath, saves));
    }

    [Fact]
    public async Task ABankThatIsRefused_LeavesTheOldOne()
    {
        var choosing = Choice().Choose("new.sf2");
        check.SetResult(SoundBankFile.NotABankSentence);

        Assert.Equal(SoundBankFile.NotABankSentence, await choosing);
        Assert.Equal(("old.sf2", 0), (sound.BankPath, saves));
    }

    [Theory]
    [InlineData("")]
    [InlineData(SoundBankFile.NotABankSentence)]
    public async Task TheBuiltInBankChosenDuringTheCheck_Stays(string problem)
    {
        var choice = Choice();
        var choosing = choice.Choose("new.sf2");

        Assert.Equal("ScoreShaper's own sound bank is used from the next Play.", choice.UseBuiltIn());
        check.SetResult(problem);

        Assert.Null(await choosing);
        Assert.Equal(("", 1), (sound.BankPath, saves));
    }

    [Fact]
    public async Task AResetDuringTheCheck_KeepsTheFreshSettings()
    {
        var choice = Choice();
        var choosing = choice.Choose("new.sf2");

        sound = new SoundSettings();
        choice.DropCheck();
        check.SetResult("");

        Assert.Null(await choosing);
        Assert.Equal(("", 0), (sound.BankPath, saves));
    }

    [Fact]
    public void ResetAllSettings_TellsTheSoundPage() =>
        Assert.Contains("SoundPage.ShowReset();", AppSource.File("ViewModels", "MainViewModel.SettingsFile.cs"));
}
