using CommunityToolkit.Mvvm.ComponentModel;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One track in the Editor's track choice: its name, and whether its staves are on screen.</summary>
public sealed partial class TrackChoice(string name, Action<TrackChoice> shownChanged) : ObservableObject
{
    public string Name { get; } = name;

    [ObservableProperty]
    private bool isShown = true;

    partial void OnIsShownChanged(bool value) => shownChanged(this);
}
