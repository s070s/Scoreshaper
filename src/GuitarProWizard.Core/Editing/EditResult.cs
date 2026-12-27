namespace GuitarProWizard.Core.Editing;

/// <summary>What an edit did. Message is the plain refusal sentence when Success is false; else "", or a warning about the change made.</summary>
public sealed record EditResult(bool Success, string Message, IReadOnlyList<int> ChangedBars)
{
    /// <summary>The change was made; ChangedBars are the bar indexes (0-based) that changed.</summary>
    public static EditResult Done(IReadOnlyList<int> changedBars) => new(true, "", changedBars);

    /// <summary>A tool that changed no bar and has something to tell: the sentence shows in the message line, whichever way the tool was run.</summary>
    public static EditResult DoneSaying(string sentence) => new(true, sentence, []);

    /// <summary>The change was not made and the song is as it was.</summary>
    public static EditResult Refused(string sentence) => new(false, sentence, []);
}

/// <summary>What the Editor's message line says after an edit: the sentence (empty clears the line) and whether it is a failure.</summary>
public sealed record EditMessage(string Text, bool IsError)
{
    /// <summary>A refusal is a failure; an edit that worked can still have something to tell, such as notes now outside the track's range.</summary>
    public static EditMessage Of(EditResult result) => new(result.Message, !result.Success);
}
