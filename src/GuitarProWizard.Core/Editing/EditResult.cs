namespace GuitarProWizard.Core.Editing;

/// <summary>What an edit did. Message is the plain refusal sentence when Success is false, else "".</summary>
public sealed record EditResult(bool Success, string Message, IReadOnlyList<int> ChangedBars)
{
    /// <summary>The change was made; ChangedBars are the bar indexes (0-based) that changed.</summary>
    public static EditResult Done(IReadOnlyList<int> changedBars) => new(true, "", changedBars);

    /// <summary>The change was not made and the song is as it was.</summary>
    public static EditResult Refused(string sentence) => new(false, sentence, []);
}
