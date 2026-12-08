using CommunityToolkit.Mvvm.ComponentModel;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One track in the Editor's track choice: its name, and whether its staves are on screen.</summary>
public sealed partial class TrackChoice(string name, Action<TrackChoice> shownChanged) : ObservableObject
{
    private string trackName = name;

    public string Name
    {
        get => trackName;
        private set => SetProperty(ref trackName, value);
    }

    [ObservableProperty]
    private bool isShown = true;

    /// <summary>A screen reader reads an item of the track list by this text: the track's name.</summary>
    public override string ToString() => Name;

    /// <summary>The track was renamed (a rename in the side panel, or its undo).</summary>
    public void Rename(string newName) => Name = newName;

    partial void OnIsShownChanged(bool value) => shownChanged(this);
}
