using System.Windows.Input;

namespace GuitarProWizard.App.ViewModels;

/// <summary>
/// One notice above the results: its look, its text and, when something can be done about it, the button inside it
/// (the button's text and the command it runs).
/// </summary>
public sealed record NoticeItem(string Text, NoticeKind Kind, string ActionText = "", ICommand? Command = null, string ActionHint = "")
{
    /// <summary>True when the notice has a button.</summary>
    public bool HasAction => ActionText.Length > 0 && Command != null;

    /// <summary>What a screen reader reads for the notice.</summary>
    public override string ToString() => Text;
}
