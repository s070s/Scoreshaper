using CommunityToolkit.Mvvm.Input;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One line of the Details panel's Technique drop-down: a mark, whether the note under the cursor has it, and the click that turns it on or off.</summary>
public sealed class TechniqueMarkViewModel(string name, bool isOn, Action<string> toggle)
{
    public string Name { get; } = name;

    public bool IsOn { get; } = isOn;

    public IRelayCommand ToggleCommand { get; } = new RelayCommand(() => toggle(name));
}
