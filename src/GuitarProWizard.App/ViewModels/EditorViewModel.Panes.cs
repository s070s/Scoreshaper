using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App.ViewModels;

/// <summary>The panes under the music (the fretboard and keyboard): which are shown, what they show of the cursor, and the edits their clicks make.</summary>
public sealed partial class EditorViewModel
{
    /// <summary>The fretboard and keyboard pane (shown by the Fretboard toggle).</summary>
    public FretboardPaneViewModel FretboardPane { get; }

    /// <summary>The percussion pane: a button for each drum of a drum track.</summary>
    public PercussionPaneViewModel PercussionPane { get; }

    [ObservableProperty]
    private bool isFretboardShown;

    [ObservableProperty]
    private bool isPercussionShown;

    /// <summary>The volume and pan sliders in the track strip (View menu, Mixer); on by default, for this session.</summary>
    [ObservableProperty]
    private bool isMixerShown = true;

    /// <summary>Shows the cursor in the panes that are on screen; every cursor move and edit comes through RefreshToolbar.</summary>
    private void RefreshPanes()
    {
        if (IsFretboardShown)
        {
            FretboardPane.Refresh(screen);
        }

        if (IsPercussionShown)
        {
            PercussionPane.Refresh(screen);
        }
    }

    partial void OnIsFretboardShownChanged(bool value)
    {
        if (value)
        {
            FretboardPane.ReadSongKeyAgain();
            FretboardPane.Refresh(screen);
        }
    }

    partial void OnIsPercussionShownChanged(bool value)
    {
        if (value)
        {
            PercussionPane.Refresh(screen);
        }
    }

    /// <summary>A click in a pane: runs the edit at the cursor as typing would, shows it, and says in plain words when it was refused.</summary>
    private void RunPaneEdit(Func<EditorScreen, EditResult> edit) => RunShownEdit(edit);

    /// <summary>As <see cref="RunPaneEdit"/>, and gives back the result (the Chord library window shows a refusal in its own words too).</summary>
    private EditResult RunShownEdit(Func<EditorScreen, EditResult> edit)
    {
        if (screen is null)
        {
            return EditResult.Refused("There is no song open.");
        }

        var result = edit(screen);
        ShowResult(result);
        if (!result.Success)
        {
            UpdateOverlay();
            return result;
        }

        if (result.ChangedBars.Count == 0)
        {
            // A change that names no bar can show anywhere: all lines are drawn again.
            screen.SetTracks(screen.ShownTracks.ToList());
            Redraw();
            return result;
        }

        if (screen.ShowCursor())
        {
            Redraw();
            return result;
        }

        Finished(result);
        return result;
    }

    /// <summary>The Chord library window: a click writes a fingering at the cursor (or at the roll's play line while the piano roll is on screen), shown at once, one undo step each.</summary>
    private void ShowChordLibrary(ChordLibraryState state)
    {
        state.RunEdit = RunShownEdit;
        state.WriteInRoll = ShowsRoll ? PianoRoll.EnterChordAtPlayLine : null;
        Dialogs.ShowChordLibrary(state, HearInWindow);
    }

    /// <summary>A click on a drum pad while the piano roll shows the drum track: the roll puts the hit at its cursor and plays it (FR-R14). False when the pane does it.</summary>
    private bool AddPaneHitInRoll(int sound) => ShowsRoll && PianoRoll.AddDrumHitAtCursor(sound);

    /// <summary>A scale clicked in the Find scale of selection window: the Fretboard pane is shown with that scale and root.</summary>
    private void ShowScaleInPane(ScaleChoice choice)
    {
        FretboardPane.UseScale(choice);
        IsFretboardShown = true;
    }

    /// <summary>The Hear button of the Fretboard pane: plays the short MIDI with the second player (it never stops the song); the sentence says why not while the song plays.</summary>
    private string HearPaneSound(byte[] bytes)
    {
        if (transport?.IsPlaying == true)
        {
            return "Stop playing to hear it.";
        }

        entryPlayer.Play(SoundTimeline.From(bytes), TimeSpan.Zero, []);
        return "";
    }

    /// <summary>
    /// A short sound from a window: Stop cannot be pressed while the window is open, so a playing song pauses. The cursor stays at the place the window was opened
    /// for, the selection is left alone, and Play goes on from there.
    /// </summary>
    private void HearInWindow(byte[] bytes)
    {
        PauseForWindow();
        entryPlayer.Play(SoundTimeline.From(bytes), TimeSpan.Zero, []);
    }

    private void PauseForWindow()
    {
        if (transport?.IsPlaying == true)
        {
            EndSound(backToStart: false);
        }
    }

    /// <summary>The Tuner listens to the microphone, so a playing song is paused first; a take that is being recorded is not ended by it.</summary>
    private string ShowTuner(TunerState state)
    {
        if (IsTakeRunning)
        {
            return TunerTool.RecordingRuns;
        }

        PauseForWindow();
        Dialogs.ShowTuner(state, HearInWindow);
        return "";
    }

    /// <summary>The Previous beat and Next beat buttons of a pane: those actions, whatever their keys are.</summary>
    private void StepPane(int direction) => RunAction(direction < 0 ? EditorAction.PreviousBeat : EditorAction.NextBeat);
}
