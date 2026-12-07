using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Practice controls of the Now playing bar: marked bars, a loop over them, a speed of 70, 85 or 100 percent and a
/// count-in bar. Speed and count-in are read when a part starts to play (they apply from the next Play); the loop starts
/// the part again, because its start and end come from the practice file that Play makes.
/// </summary>
public sealed partial class MainViewModel
{
    private static readonly int[] SpeedChoices = [70, 85, 100];
    private const int FullSpeedIndex = 2;

    /// <summary>The loop goes back this much before its end (the timer ticks every 33 ms and the second player needs a moment to start), so the beat holds.</summary>
    private static readonly TimeSpan LoopLead = TimeSpan.FromMilliseconds(50);

    /// <summary>The loop and the time map of the sound that plays now (null when nothing plays or there is no loop).</summary>
    private PracticeLoop? activeLoop;
    private PracticeTimeMap activeTimeMap = new(PracticeSpeeds.FullSpeed, TimeSpan.Zero);

    /// <summary>The bars marked on the strip, null when nothing is marked; set by the strip, cleared with the selection.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMarkedBars))]
    private BarRange? markedBars;

    /// <summary>True while the loop button repeats the marked bars.</summary>
    [ObservableProperty]
    private bool isLooping;

    /// <summary>The place of the 70 / 85 / 100 % choice (100 % first time).</summary>
    [ObservableProperty]
    private int practiceSpeedIndex = FullSpeedIndex;

    /// <summary>True when the next Play starts with one bar of clicks.</summary>
    [ObservableProperty]
    private bool isCountIn;

    public bool HasMarkedBars => MarkedBars != null;

    partial void OnMarkedBarsChanged(BarRange? value)
    {
        if (value == null)
        {
            // Without marked bars there is nothing to repeat.
            IsLooping = false;
        }

        RestartForLoop();
    }

    partial void OnIsLoopingChanged(bool value) => RestartForLoop();

    /// <summary>The request of the next Play: the chosen speed and count-in, and the marked bars while the loop is on.</summary>
    private PracticeRequest CurrentPracticeRequest()
    {
        int speed = SpeedChoices[Math.Clamp(PracticeSpeedIndex, 0, SpeedChoices.Length - 1)];
        BarRange? loopBars = IsLooping ? MarkedBars : null;
        return new PracticeRequest(speed, IsCountIn, loopBars?.FirstBar, loopBars?.LastBar);
    }

    /// <summary>Where the sound starts: the loop's start, else the line's place (the very start keeps its count-in).</summary>
    private TimeSpan PracticeStart(PracticeResult result, double stripSeconds)
    {
        if (result.Loop == null)
        {
            return activeTimeMap.ToPractice(stripSeconds);
        }

        // A loop that begins at bar 1 starts at 0, so the count-in is heard once before the first round.
        bool beginsAtBarOne = MarkedBars?.FirstBar == 1;
        return beginsAtBarOne ? TimeSpan.Zero : result.Loop.Start;
    }

    /// <summary>A change of the mark or of the loop button while a part plays starts that part again, from the loop's start or the line.</summary>
    private void RestartForLoop()
    {
        ResultRow? row = PlayingRow;
        if (row == null || row != SelectedResult || (activeLoop == null && !IsLooping))
        {
            return;
        }

        StopPlaying("");
        _ = StartPlayAsync(row);
    }

    /// <summary>Seeks back to the loop's start when the sound is about to reach its end.</summary>
    private void LoopBackWhenDue()
    {
        if (activeLoop != null && PracticeLoopCheck.IsDue(player.Position, activeLoop.End, LoopLead))
        {
            player.GoBackToLoopStart();
        }
    }
}
