using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Practice controls of the Now playing bar: marked bars, a loop over them, a speed from the list the Editor offers too and a
/// count-in bar. Count-in is read when a part starts to play (it applies from the next Play); a new speed or a change of the loop
/// starts the part again, because its speed, start and end come from the practice file that Play makes.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The speeds the list offers: the same as the Editor's.</summary>
    public static IReadOnlyList<int> SpeedChoices => PlaybackSpeeds.Choices;

    /// <summary>The loop goes back this much before its end (the timer ticks every 33 ms and the second player needs a moment to start), so the beat holds.</summary>
    private static readonly TimeSpan LoopLead = TimeSpan.FromMilliseconds(50);

    /// <summary>The loop and the time map of the sound that plays now (null when nothing plays or there is no loop).</summary>
    private PracticeLoop? activeLoop;

    /// <summary>Where the clicks before a later loop end (the sound then jumps to the loop's start); null when there is no jump to make.</summary>
    private TimeSpan? countInJumpAt;
    private PracticeTimeMap activeTimeMap = new(PracticeSpeeds.FullSpeed, TimeSpan.Zero);

    /// <summary>The bars marked on the strip, null when nothing is marked; set by the strip, cleared with the selection.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMarkedBars))]
    private BarRange? markedBars;

    /// <summary>True while the loop button repeats the marked bars.</summary>
    [ObservableProperty]
    private bool isLooping;

    /// <summary>The playing speed in percent of the song's tempo (100 first time).</summary>
    [ObservableProperty]
    private int practiceSpeedPercent = PracticeSpeeds.FullSpeed;

    /// <summary>True when the next Play starts with one or two bars of clicks (the Editor's Count-in length).</summary>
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
        BarRange? loopBars = IsLooping ? MarkedBars : null;
        return new PracticeRequest(PracticeSpeedPercent, IsCountIn, loopBars?.FirstBar, loopBars?.LastBar, Editor.MetronomeVolumePercent, Editor.MetronomeSound, Editor.CountInBars);
    }

    /// <summary>Where the sound starts: the loop's start, else the line's place (the very start keeps its count-in).</summary>
    private TimeSpan PracticeStart(PracticeResult result, double stripSeconds)
    {
        if (result.Loop == null)
        {
            return activeTimeMap.ToPractice(stripSeconds);
        }

        // A loop that begins at bar 1 starts at 0, so the count-in is heard once before the first round. A later loop
        // starts at 0 too when a count-in is on: the clicks play, then LoopBackWhenDue jumps to the loop's start.
        bool beginsAtBarOne = MarkedBars?.FirstBar == 1;
        bool clicksFirst = PracticeLoopCheck.ClicksThenJumpToLoop(result.CountInLength, MarkedBars?.FirstBar);
        return beginsAtBarOne || clicksFirst ? TimeSpan.Zero : result.Loop.Start;
    }

    /// <summary>A new speed while the selected part plays starts it again at the same place with that speed.</summary>
    partial void OnPracticeSpeedPercentChanged(int value) => RestartPlaying();

    /// <summary>A change of the mark or of the loop button while a part plays starts that part again, from the loop's start or the line.</summary>
    private void RestartForLoop()
    {
        if (activeLoop == null && !IsLooping)
        {
            return;
        }

        RestartPlaying();
    }

    private void RestartPlaying()
    {
        ResultRow? row = PlayingRow;
        if (row == null || row != SelectedResult)
        {
            return;
        }

        StopPlaying("");
        _ = StartPlayAsync(row);
    }

    /// <summary>Seeks back to the loop's start when the sound is about to reach its end.</summary>
    private void LoopBackWhenDue()
    {
        if (countInJumpAt is { } jumpAt && activeLoop != null && PracticeLoopCheck.IsDue(player.Position, jumpAt, LoopLead))
        {
            countInJumpAt = null;
            player.Seek(activeLoop.Start);
            return;
        }

        if (activeLoop != null && PracticeLoopCheck.IsDue(player.Position, activeLoop.End, LoopLead))
        {
            player.GoBackToLoopStart();
        }
    }
}
