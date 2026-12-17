using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Editing;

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
    private void RunPaneEdit(Func<EditorScreen, EditResult> edit)
    {
        if (screen is null)
        {
            return;
        }

        var result = edit(screen);
        Message = result.Success ? "" : result.Message;
        if (!result.Success)
        {
            UpdateOverlay();
            return;
        }

        if (result.ChangedBars.Count == 0)
        {
            // A change that names no bar can show anywhere: all lines are drawn again.
            screen.SetTracks(screen.ShownTracks.ToList());
            Redraw();
            return;
        }

        if (screen.ShowCursor())
        {
            Redraw();
            return;
        }

        Finished(result);
    }

    /// <summary>A click on a drum pad while the piano roll shows the drum track: the roll puts the hit at its cursor and plays it (FR-R14). False when the pane does it.</summary>
    private bool AddPaneHitInRoll(int sound) => ShowsRoll && PianoRoll.AddDrumHitAtCursor(sound);

    /// <summary>The Previous beat and Next beat buttons of a pane: the Left and Right keys.</summary>
    private void StepPane(int direction) => PressKey(direction < 0 ? "Left" : "Right", false, false);
}
