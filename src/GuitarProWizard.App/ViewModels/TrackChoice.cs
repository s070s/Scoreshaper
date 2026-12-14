using CommunityToolkit.Mvvm.ComponentModel;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// One track in the Editor's track choice and the track strip under the music: its name, whether its staves are on screen,
/// whether it is muted or soloed (for this session) and whether the cursor is in it.
/// </summary>
public sealed partial class TrackChoice(string name, Action<TrackChoice> shownChanged, Action<TrackChoice>? mixerChanged = null) : ObservableObject
{
    private string trackName = name;
    private bool isShowingMixer;

    public string Name
    {
        get => trackName;
        private set => SetProperty(ref trackName, value);
    }

    [ObservableProperty]
    private bool isShown = true;

    [ObservableProperty]
    private bool isMuted;

    [ObservableProperty]
    private bool isSoloed;

    [ObservableProperty]
    private bool isActive;

    /// <summary>A screen reader reads an item of the track list by this text: the track's name.</summary>
    public override string ToString() => Name;

    /// <summary>The track was renamed (a rename in the side panel, or its undo).</summary>
    public void Rename(string newName) => Name = newName;

    partial void OnIsShownChanged(bool value)
    {
        if (!isShowingMixer)
        {
            shownChanged(this);
        }
    }

    /// <summary>Shows the mixer, cursor and shown state of the song (a menu line, an undo, a move or a hidden track the cursor went to changed it) without switching anything back.</summary>
    public void ShowState(bool muted, bool soloed, bool active, bool shown)
    {
        isShowingMixer = true;
        (IsMuted, IsSoloed, IsActive, IsShown) = (muted, soloed, active, shown);
        isShowingMixer = false;
    }

    partial void OnIsMutedChanged(bool value) => ReportMixer();

    partial void OnIsSoloedChanged(bool value) => ReportMixer();

    private void ReportMixer()
    {
        if (!isShowingMixer)
        {
            mixerChanged?.Invoke(this);
        }
    }
}
