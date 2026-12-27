using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// One field of the Editor's side panel: its label, its text (a typed box, or a drop-down when it has choices) and what a
/// changed text does. Text the song sets (<see cref="Show"/>) is not a change by the user, so it runs nothing.
/// </summary>
public sealed partial class PanelFieldViewModel(PanelField field, string label, bool isReadOnly, Action<PanelField, string> commit) : ObservableObject
{
    private bool isShowing;

    public PanelField Field { get; } = field;

    public string Label { get; } = label;

    /// <summary>True for a field that is shown only (the tuning: its button opens the tuning window).</summary>
    public bool IsReadOnly { get; } = isReadOnly;

    /// <summary>True for a field whose list only offers what was used last: any other text can be typed too.</summary>
    public bool CanBeTyped { get; } = field == PanelField.TimeSignature;

    public bool ShowsText => !IsReadOnly && Choices.Count == 0;

    public bool ShowsChoices => !IsReadOnly && Choices.Count > 0 && !CanBeTyped;

    public bool ShowsTypedChoices => !IsReadOnly && Choices.Count > 0 && CanBeTyped;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsText))]
    [NotifyPropertyChangedFor(nameof(ShowsChoices))]
    [NotifyPropertyChangedFor(nameof(ShowsTypedChoices))]
    private IReadOnlyList<string> choices = [];

    [ObservableProperty]
    private string text = "";

    /// <summary>What a screen reader says about the box besides its label ("" for most fields).</summary>
    [ObservableProperty]
    private string helpText = "";

    /// <summary>A line under the field ("" shows none).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLineBelow))]
    private string lineBelow = "";

    public bool HasLineBelow => LineBelow.Length > 0;

    partial void OnTextChanged(string value)
    {
        // A list that is empty because the selected notes differ hands "" over when it closes without a choice.
        bool isNoChoice = !CanBeTyped && Choices.Count > 0 && string.IsNullOrEmpty(value);
        if (!isShowing && !isNoChoice)
        {
            commit(Field, value ?? "");
        }
    }

    /// <summary>Shows what the song holds now.</summary>
    public void Show(string shownText, IReadOnlyList<string> shownChoices)
    {
        isShowing = true;
        bool isNewList = !Choices.SequenceEqual(shownChoices);
        if (isNewList)
        {
            Choices = shownChoices;
        }

        Text = shownText;
        // A new list clears a box that can be typed in: it gets its text again, also when that did not change.
        if (isNewList && CanBeTyped)
        {
            OnPropertyChanged(nameof(Text));
        }

        isShowing = false;
    }
}
