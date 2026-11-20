using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>A quick-choice button under the preset list; it is marked while the chosen preset is one of its groups.</summary>
public sealed partial class PresetChip(PresetQuickChoice choice) : ObservableObject
{
    public string Label => choice.Label;

    public IReadOnlyList<string> Groups => choice.Groups;

    [ObservableProperty]
    private bool isCurrent;

    /// <summary>The name a screen reader gives the list item (without it, it would be the class name).</summary>
    public override string ToString() => Label;
}
