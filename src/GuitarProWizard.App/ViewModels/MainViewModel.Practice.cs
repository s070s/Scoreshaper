using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// Practice controls of the Now playing bar: marked bars, a loop over them, a speed from the list the Editor offers too and a
/// count-in bar. Count-in is read when a part starts to play (it applies from the next Play); a new speed or a change of the loop
/// starts the part again, because its speed, start and end come from the practice file that Play makes. A new speed starts it without clicks.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The speeds the list offers: the same as the Editor's.</summary>
    public static IReadOnlyList<int> SpeedChoices => PlaybackSpeeds.Choices;

    /// <summary>The loop goes back this much before its end (the timer ticks every 33 ms and the second player needs a moment to start), so the beat holds.</summary>
    private static readonly TimeSpan LoopLead = TimeSpan.FromMilliseconds(50);

    /// <summary>The loop and the time map of the sound that plays now (null when nothing plays or there is no loop).</summary>
    private PracticeLoop? activeLoop;

    private PracticeTimeMap activeTimeMap = new(PracticeSpeeds.FullSpeed);

    /// <summary>True after a change of the marked bars or of Loop: the next sound starts at the loop's start, not at the line.</summary>
    private bool playsFromLoopStart;

    /// <summary>The bars the running or waiting sound loops (null when it loops none): the sound may still be on its way when the loop is taken back.</summary>
    private BarRange? askedLoop;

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

        playsFromLoopStart = true;
        RestartForLoop();
    }

    partial void OnIsLoopingChanged(bool value)
    {
        playsFromLoopStart = true;
        RestartForLoop();
    }

    /// <summary>The request of the next Play: the chosen speed and count-in, and the marked bars while the loop is on.</summary>
    private PracticeRequest CurrentPracticeRequest()
    {
        BarRange? loopBars = IsLooping ? MarkedBars : null;
        return new PracticeRequest(PracticeSpeedPercent, IsCountIn, loopBars?.FirstBar, loopBars?.LastBar, Editor.MetronomeVolumePercent, Editor.MetronomeSound, Editor.CountInBars);
    }

    /// <summary>Where the sound starts: the line's place, or the loop's start when the line is outside it or the loop is new.</summary>
    private TimeSpan PracticeStart(PracticeResult result, double stripSeconds) =>
        PracticeLoopStart.Of(result.Loop, activeTimeMap.ToPractice(stripSeconds), playsFromLoopStart);

    /// <summary>A new speed while the selected part plays starts it again at the same place with that speed.</summary>
    partial void OnPracticeSpeedPercentChanged(int value) => RestartPlaying(withCountIn: false);

    /// <summary>A change of the mark or of the loop button while a part plays starts that part again, from the loop's start or the line.</summary>
    private void RestartForLoop()
    {
        if (!PracticeLoopCheck.MustStartAgain(askedLoop != null, IsLooping))
        {
            return;
        }

        RestartPlaying(withCountIn: IsLooping);
    }

    private void RestartPlaying(bool withCountIn)
    {
        ResultRow? row = PlayingRow;
        if (row == null || row != controlsRow)
        {
            return;
        }

        isRestartingPart = true;
        StopPlaying("");
        _ = StartPlayAsync(row, withCountIn);
        isRestartingPart = false;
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
