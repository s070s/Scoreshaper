using CommunityToolkit.Mvvm.ComponentModel;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// One toggle button of the Editor toolbar: its label, its accessible name and tooltip (given as a sentence, or as a function that makes it when first needed), whether it is on now (asked from the
/// song each time <see cref="Refresh"/> runs) and what a click does. A click that changes nothing leaves the button as the song says.
/// </summary>
public sealed class ToolbarChoice(string label, string name, Func<string> toolTipText, Func<bool> isOnNow, Action clicked) : ObservableObject
{
    /// <summary>A button with a tooltip that is a plain sentence.</summary>
    public ToolbarChoice(string label, string name, string toolTip, Func<bool> isOnNow, Action clicked)
        : this(label, name, () => toolTip, isOnNow, clicked)
    {
    }

    public string Label { get; } = label;

    public string Name { get; } = name;

    /// <summary>A small text shown beside the label (the General MIDI key of a drum button); "" for none.</summary>
    public string KeyHint { get; init; } = "";

    /// <summary>The tooltip, made when it is first needed (a sentence with the key of the button needs the key table).</summary>
    public string ToolTip => toolTipText();

    public bool IsOn
    {
        get => isOnNow();
        set
        {
            clicked();
            Refresh();
        }
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsOn));
        OnPropertyChanged(nameof(ToolTip));
    }
}
