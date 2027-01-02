using GuitarProWizard.Core.Settings;

// Not namespace ...Tests.Settings: that name would hide the "Settings" variables of the other tests.
namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The line of the Sound page goes when it is no longer true (SS-QB11-C17-C01).</summary>
public class SoundPageLineTests
{
    private const string Loading = "Loading sounds…";
    private const string NoSpeakers = "No speakers were found.";

    private readonly SoundPageLine line = new();

    [Theory]
    [InlineData("big.sf2 is used from the next Play.")]
    [InlineData(SoundBankFile.NotABankSentence)]
    public void TheAnswerToABankChoice_GoesWithTheSwitch_AndWhenThePageIsShownAgain(string sentence)
    {
        line.BankAnswered(sentence);
        line.SoundSwitched();
        Assert.Equal("", line.Text);

        line.BankAnswered(sentence);
        line.PageShown();
        Assert.Equal("", line.Text);
    }

    [Fact]
    public void ACheckThatRuns_KeepsItsSentence()
    {
        line.BankIsChecked();
        line.SoundSwitched();
        line.PageShown();

        Assert.Equal(SoundPageLine.CheckingSentence, line.Text);
    }

    [Fact]
    public async Task ASwitchToWindowsDuringTheCheck_IsKnownToTheAnswer()
    {
        var check = new TaskCompletionSource<string>();
        var sound = new SoundSettings { Engine = SoundEngine.ScoreShaper };
        var choosing = new SoundBankChoice(() => sound, () => { }, _ => check.Task).Choose("m/big.sf2");

        sound.Engine = SoundEngine.Windows;
        check.SetResult("");

        Assert.DoesNotContain("is used from the next Play", await choosing);
    }

    [Fact]
    public void WhatTheSoundItselfSaid_IsStillThereWhenThePageIsShownAgain()
    {
        line.SoundSaid(NoSpeakers, Loading);
        line.PageShown();
        Assert.Equal(NoSpeakers, line.Text);

        line.SoundSaid("", Loading);
        Assert.Equal(NoSpeakers, line.Text);

        line.SoundSwitched();
        Assert.Equal("", line.Text);
    }

    [Fact]
    public void TheEndOfLoading_LeavesAnotherSentenceAsItWas()
    {
        line.SoundSaid(Loading, Loading);
        line.SoundSaid("", Loading);
        Assert.Equal("", line.Text);

        line.BankAnswered("big.sf2 is used from the next Play.");
        line.SoundSaid("", Loading);
        line.PageShown();
        Assert.Equal("", line.Text);
    }
}
