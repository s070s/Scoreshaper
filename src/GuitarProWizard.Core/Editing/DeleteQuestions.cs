namespace GuitarProWizard.Core.Editing;

/// <summary>The questions before a delete that Undo cannot bring back. Like every such question they end with the sentence that says so.</summary>
public static class DeleteQuestions
{
    private const string NoUndo = "This cannot be undone.";

    public static string SavedPreset(string name) => $"Delete the saved preset {name}?\n\n{NoUndo}";

    /// <summary>A part is only a list of tracks: they stay in the song, but the part itself is gone for good.</summary>
    public static string Part(string name) => $"Delete the part {name}?\n\nThe tracks stay in the song. {NoUndo}";
}
