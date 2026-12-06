using CommunityToolkit.Mvvm.ComponentModel;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// One toggle button of the Editor toolbar: its label, its accessible name and tooltip, whether it is on now (asked from the
/// song each time <see cref="Refresh"/> runs) and what a click does. A click that changes nothing leaves the button as the song says.
/// </summary>
public sealed class ToolbarChoice(string label, string name, string toolTip, Func<bool> isOnNow, Action clicked) : ObservableObject
{
    public string Label { get; } = label;

    public string Name { get; } = name;

    public string ToolTip { get; } = toolTip;

    public bool IsOn
    {
        get => isOnNow();
        set
        {
            clicked();
            Refresh();
        }
    }

    public void Refresh() => OnPropertyChanged(nameof(IsOn));
}
