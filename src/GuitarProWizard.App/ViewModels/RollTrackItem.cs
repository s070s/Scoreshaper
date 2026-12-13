using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One line of the track list beside the piano roll (FR-S07): the track's name, its colour in the roll, whether its eye is open and whether it is the active track.</summary>
public sealed partial class RollTrackItem(int index) : ObservableObject
{
    /// <summary>The track's place in the song, counted from 0.</summary>
    public int Index { get; } = index;

    [ObservableProperty]
    private string name = "";

    [ObservableProperty]
    private bool isShown;

    [ObservableProperty]
    private bool isActive;

    [ObservableProperty]
    private Brush swatch = Brushes.Transparent;

    /// <summary>Takes the new state of the line; a property that did not change tells nobody.</summary>
    public void Show(RollTrackRow row, Brush colour)
    {
        Name = row.Name;
        IsShown = row.IsShown;
        IsActive = row.IsActive;
        Swatch = colour;
    }
}
