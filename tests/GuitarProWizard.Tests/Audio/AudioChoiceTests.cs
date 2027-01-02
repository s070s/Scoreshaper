using GuitarProWizard.Core.Audio;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Audio;

/// <summary>Screen 08 and 09 rules: the file types, the length text, the kind, the step rows and the time left.</summary>
public sealed class AudioChoiceTests
{
    private static AudioStep Started(string name, double? left) =>
        new(name, Done: false, TimeSpan.Zero, "", left is null ? null : TimeSpan.FromSeconds(left.Value));

    private static AudioStep Finished(string name, double elapsed, string result, double left) =>
        new(name, Done: true, TimeSpan.FromSeconds(elapsed), result, TimeSpan.FromSeconds(left));

    [Theory]
    [InlineData(@"C:\music\riff.wav", true)]
    [InlineData(@"C:\music\riff.MP3", true)]
    [InlineData(@"C:\music\riff.flac", true)]
    [InlineData(@"C:\music\riff.m4a", true)]
    [InlineData(@"C:\music\riff.gp", false)]
    [InlineData(@"C:\music\riff", false)]
    public void IsSoundFile_AcceptsOnlyTheFourTypes(string path, bool expected)
    {
        Assert.Equal(expected, AudioChoice.IsSoundFile(path));
    }

    [Theory]
    [InlineData(38, "0:38")]
    [InlineData(38.6, "0:39")]
    [InlineData(245, "4:05")]
    [InlineData(3723, "1:02:03")]
    public void LengthText_ReadsLikeAClock(double seconds, string expected)
    {
        Assert.Equal(expected, AudioChoice.LengthText(TimeSpan.FromSeconds(seconds)));
    }

    [Fact]
    public void KindFor_DrumsCardWinsOverTheInstrumentBox()
    {
        Assert.Equal(AudioKind.Drums, AudioChoice.KindFor(AudioCard.Drums, "Bass"));
        Assert.Equal(AudioKind.Bass, AudioChoice.KindFor(AudioCard.OneInstrument, "Bass"));
        Assert.Equal(AudioKind.Voice, AudioChoice.KindFor(AudioCard.OneInstrument, "Voice"));
        Assert.Equal(AudioKind.Guitar, AudioChoice.KindFor(AudioCard.OneInstrument, "Drums"));
        Assert.Equal(AudioKind.Guitar, AudioChoice.KindFor(AudioCard.OneInstrument, "nonsense"));
    }

    [Fact]
    public void KindFor_ChordsCardGivesChordsForGuitarAndPianoForPiano_AndOneInstrumentNeverGivesThem()
    {
        Assert.Equal(AudioKind.Chords, AudioChoice.KindFor(AudioCard.Chords, "Guitar"));
        Assert.Equal(AudioKind.Piano, AudioChoice.KindFor(AudioCard.Chords, "Piano"));
        Assert.Equal(AudioKind.Chords, AudioChoice.KindFor(AudioCard.Chords, "nonsense"));
        Assert.Equal(AudioKind.Guitar, AudioChoice.KindFor(AudioCard.OneInstrument, "Piano"));
        Assert.Equal(AudioKind.Guitar, AudioChoice.KindFor(AudioCard.OneInstrument, "Chords"));
    }

    [Fact]
    public void Cards_AreInTheOrderOneInstrumentChordsDrums_WithTheirTexts()
    {
        Assert.Equal([AudioCard.OneInstrument, AudioCard.Chords, AudioCard.Drums], Enum.GetValues<AudioCard>());
        Assert.Equal(("One instrument", "Chords", "Drums"), (AudioChoice.OneInstrumentTitle, AudioChoice.ChordsTitle, AudioChoice.DrumsTitle));
        Assert.Equal("Guitar, bass or voice playing single notes only.", AudioChoice.OneInstrumentText);
        Assert.Equal("Guitar or piano playing chords. Notes are found together; you check them.", AudioChoice.ChordsText);
        Assert.Equal("Clean guitar works best; distorted chords find only about a third.", AudioChoice.ChordsDistortionText);
        Assert.Equal("Kick, snare and hi-hat. Toms and cymbals are not found yet.", AudioChoice.DrumsText); // unchanged
        Assert.DoesNotContain("Chords are not found yet", AudioChoice.OneInstrumentText);
    }

    [Fact]
    public void ChordsInstrumentBox_HasGuitarAndPianoOnly_AndTheOtherBoxIsUnchanged()
    {
        Assert.Equal(["Guitar", "Piano"], AudioChoice.ChordInstrumentNames);
        Assert.Equal(["Guitar", "Bass", "Voice"], AudioChoice.InstrumentNames);
    }

    [Fact]
    public void ChordsCard_SavesInTheSameFromAudioFolder_AndNeedsTheSameCheckingAsOtherNotes()
    {
        Assert.Equal(AudioChoice.CheckLine, AudioChoice.CheckLineFor(isDrums: false)); // the Chords card shows the notes line, not the drums one
        Assert.Contains("From audio", AudioChoice.SavePlace);
    }

    [Fact]
    public void Texts_SayWhereTheSongIsSavedAndThatCheckingComesFirst()
    {
        Assert.Equal(@"Your songs \ From audio", AudioChoice.SavePlace);
        Assert.Equal("Demo: you can check the notes, but saving the checks needs the full version.", AudioChoice.DemoCheckLine);
        Assert.Equal(ProductInfo.IsDemo, AudioChoice.CheckLine == AudioChoice.DemoCheckLine);
        Assert.Equal(!ProductInfo.IsDemo, AudioChoice.CheckLine.Contains("check the notes in the Editor before the song can go into a run"));
    }

    [Fact]
    public void TheDemosLines_NameNoNumberOfSongs()
    {
        Assert.DoesNotContain(AudioChoice.DemoCheckLine + AudioChoice.DemoAudioLine, char.IsDigit);
        Assert.Contains("without a limit", AudioChoice.DemoAudioLine);
    }

    [Fact]
    public void CheckLine_ForDrumsSaysToExpectWrongHits()
    {
        Assert.Contains("Expect extra and missing hits", AudioChoice.CheckLineFor(isDrums: true));
        Assert.DoesNotContain("You check the notes", AudioChoice.CheckLineFor(isDrums: true));
        Assert.Equal(AudioChoice.CheckLine, AudioChoice.CheckLineFor(isDrums: false));
    }

    [Fact]
    public void Texts_HaveNoAccessKeyUnderscores()
    {
        string all = string.Concat(AudioChoice.OneInstrumentTitle, AudioChoice.OneInstrumentText, AudioChoice.ChordsTitle, AudioChoice.ChordsText, AudioChoice.ChordsDistortionText, AudioChoice.DrumsTitle, AudioChoice.DrumsText, AudioChoice.DropText, AudioChoice.CheckLine, AudioChoice.DrumsCheckLine);

        Assert.DoesNotContain('_', all);
    }

    [Fact]
    public void StepNames_FollowTheKind()
    {
        Assert.Equal(
            [AudioStepNames.Reading, AudioStepNames.Beats, AudioStepNames.Notes, AudioStepNames.CrossCheck],
            AudioProgress.StepNamesFor(AudioKind.Guitar));
        Assert.Equal([AudioStepNames.Reading, AudioStepNames.Beats, AudioStepNames.DrumHits], AudioProgress.StepNamesFor(AudioKind.Drums));
    }

    [Fact]
    public void Rows_StartWaiting_ThenWorking_ThenDoneWithTimeAndResult()
    {
        var progress = new AudioProgress(AudioKind.Guitar);
        Assert.All(progress.Rows, row => Assert.Equal(AudioStepState.Waiting, row.State));

        progress.Apply(Started(AudioStepNames.Reading, 4), TimeSpan.Zero);
        Assert.Equal(AudioStepState.Working, progress.Rows[0].State);
        Assert.Equal("working", progress.Rows[0].TimeText);

        progress.Apply(Finished(AudioStepNames.Reading, 1.2, "38 s of sound", 3), TimeSpan.FromSeconds(1.2));
        Assert.Equal(new StepRow(AudioStepNames.Reading, AudioStepState.Done, "1 s", "38 s of sound"), progress.Rows[0]);
        Assert.Equal(AudioStepState.Waiting, progress.Rows[1].State);
    }

    [Theory]
    [InlineData(59, "59 s")]
    [InlineData(60, "1 min 0 s")]
    [InlineData(394, "6 min 34 s")]
    public void ALongStep_ShowsItsMinutes(double seconds, string expected)
    {
        var progress = new AudioProgress(AudioKind.Drums);

        progress.Apply(Finished(AudioStepNames.Reading, seconds, "x", 1), TimeSpan.FromSeconds(seconds));

        Assert.Equal(expected, progress.Rows[0].TimeText);
    }

    [Fact]
    public void FastStep_ShowsUnderOneSecond()
    {
        var progress = new AudioProgress(AudioKind.Drums);

        progress.Apply(Finished(AudioStepNames.Reading, 0.3, "x", 1), TimeSpan.FromSeconds(0.3));

        Assert.Equal("under 1 s", progress.Rows[0].TimeText);
    }

    [Fact]
    public void TimeLeft_CountsDownFromTheLastReport_AndNeverGoesBelowZero()
    {
        var progress = new AudioProgress(AudioKind.Guitar);
        Assert.Null(progress.TimeLeft(TimeSpan.Zero));
        Assert.Equal("", progress.TimeLeftText(TimeSpan.Zero));

        progress.Apply(Started(AudioStepNames.Reading, 20), TimeSpan.FromSeconds(2));

        Assert.Equal(TimeSpan.FromSeconds(15), progress.TimeLeft(TimeSpan.FromSeconds(7)));
        Assert.Equal(TimeSpan.Zero, progress.TimeLeft(TimeSpan.FromSeconds(60)));
    }

    [Theory]
    [InlineData(12, "About 12 seconds left")]
    [InlineData(3, "A few seconds left")]
    [InlineData(150, "About 3 minutes left")]
    public void TimeLeftText_IsPlainWords(double left, string expected)
    {
        var progress = new AudioProgress(AudioKind.Guitar);
        progress.Apply(Started(AudioStepNames.Reading, left), TimeSpan.Zero);

        Assert.Equal(expected, progress.TimeLeftText(TimeSpan.Zero));
    }

    [Fact]
    public void Percent_IsTimeGoneAgainstTotal_AndHundredOnlyWhenEveryStepIsDone()
    {
        var progress = new AudioProgress(AudioKind.Drums);
        Assert.Equal(0, progress.Percent(TimeSpan.Zero));

        progress.Apply(Finished(AudioStepNames.Reading, 3, "", 9), TimeSpan.FromSeconds(3));
        Assert.Equal(25, progress.Percent(TimeSpan.FromSeconds(3)));
        Assert.Equal(99, progress.Percent(TimeSpan.FromSeconds(600)));

        progress.Apply(Finished(AudioStepNames.Beats, 3, "", 1), TimeSpan.FromSeconds(6));
        progress.Apply(Finished(AudioStepNames.DrumHits, 1, "", 0), TimeSpan.FromSeconds(7));
        Assert.True(progress.IsFinished);
        Assert.Equal(100, progress.Percent(TimeSpan.FromSeconds(7)));
        Assert.Equal(TimeSpan.Zero, progress.TimeLeft(TimeSpan.FromSeconds(7)));
    }

    [Fact]
    public void Percent_NeverGoesBack_WhenALaterReportHasMoreTimeLeft()
    {
        var progress = new AudioProgress(AudioKind.Drums);
        progress.Apply(Finished(AudioStepNames.Reading, 3, "", 9), TimeSpan.FromSeconds(3));
        Assert.Equal(25, progress.Percent(TimeSpan.FromSeconds(3)));

        progress.Apply(Finished(AudioStepNames.Beats, 1, "", 96), TimeSpan.FromSeconds(4));

        Assert.Equal(25, progress.Percent(TimeSpan.FromSeconds(4)));
        Assert.Equal(52, progress.Percent(TimeSpan.FromSeconds(52)));
    }

    [Fact]
    public void Stages_CarryTheGreyLinesOfPicture07()
    {
        Assert.Equal(4, AudioAddonScreen.Stages.Count);
        Assert.Equal("WAV, MP3, FLAC or M4A", AudioAddonScreen.Stages[0].Hint);
        Assert.Equal("In the Editor", AudioAddonScreen.Stages[3].Hint);
        Assert.Equal("Find the notes", AudioAddonScreen.Stages[2].ToString());
    }
}
