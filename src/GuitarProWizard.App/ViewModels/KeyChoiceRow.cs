using CommunityToolkit.Mvvm.ComponentModel;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// One song whose key is unclear: the keys that fit equally well, and the one the musician picks. After "Move chosen
/// songs" the row stays, with what happened to the song, so the tab does not vanish under the buyer.
/// </summary>
public sealed partial class KeyChoiceRow : ObservableObject
{
    private readonly Action<string, string> onChosen;

    /// <param name="fitText">The tied keys in words, like "fits C/Am, F/Dm and G/Em equally".</param>
    /// <param name="chosen">The key shown as picked, "" for none. It is not saved until the buyer picks or moves.</param>
    /// <param name="movedText">"" while the song waits; after the move what happened, like "Moved: G/Em → A/F#m".</param>
    public KeyChoiceRow(string file, IReadOnlyList<string> candidates, string fitText, string chosen, Action<string, string> onChosen, string movedText = "")
    {
        File = file;
        Candidates = candidates;
        FitText = fitText;
        MovedText = movedText;
        this.onChosen = onChosen;
        chosenKey = chosen;
    }

    public string File { get; }

    public IReadOnlyList<string> Candidates { get; }

    public string FitText { get; }

    public string MovedText { get; }

    public bool IsMoved => MovedText.Length > 0;

    /// <summary>False once the song was moved: its key can no longer be changed here.</summary>
    public bool CanChoose => !IsMoved;

    /// <summary>The tooltip of the key list: what it is for while the song waits, why it is greyed after the move.</summary>
    public string KeyTip => CanChoose ? "Pick the key this song is in." : "This song was already moved to its key.";

    /// <summary>The line under the song name: the tied keys while it waits, what happened after the move.</summary>
    public string InfoText => IsMoved ? MovedText : FitText;

    /// <summary>"" until a key is picked.</summary>
    [ObservableProperty]
    private string chosenKey;

    partial void OnChosenKeyChanged(string value) => onChosen(File, value ?? "");

    /// <summary>What a screen reader reads for the row.</summary>
    public override string ToString()
    {
        string picked = string.IsNullOrEmpty(ChosenKey) ? "" : $", key {ChosenKey}";
        return $"{File}, {InfoText}{picked}";
    }
}
