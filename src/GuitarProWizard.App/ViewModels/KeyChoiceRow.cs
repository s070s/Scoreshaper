using CommunityToolkit.Mvvm.ComponentModel;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One song whose key is unclear: the keys that fit equally well, and the one the musician picks.</summary>
public sealed partial class KeyChoiceRow : ObservableObject
{
    private readonly Action<string, string> onChosen;

    public KeyChoiceRow(string file, IReadOnlyList<string> candidates, string chosen, Action<string, string> onChosen)
    {
        File = file;
        Candidates = candidates;
        this.onChosen = onChosen;
        chosenKey = chosen;
    }

    public string File { get; }

    public IReadOnlyList<string> Candidates { get; }

    /// <summary>"" until a key is picked.</summary>
    [ObservableProperty]
    private string chosenKey;

    partial void OnChosenKeyChanged(string value) => onChosen(File, value ?? "");
}
