namespace GuitarProWizard.Core.Help;

/// <summary>Splits a question text into the bold title of a dialog and the lighter text under it.</summary>
public static class DialogText
{
    private const string ParagraphBreak = "\n\n";

    /// <summary>
    /// The title is the first paragraph, or the last one when it is a lone question ("Continue?"). A single line is split
    /// after its first question ("Move 2 copies to the Recycle Bin? Kept: a.gp"). The body may be empty.
    /// </summary>
    public static (string Title, string Body) Split(string message)
    {
        string text = message.Replace("\r\n", "\n", StringComparison.Ordinal).Trim();
        string[] paragraphs = text.Split(ParagraphBreak, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (paragraphs.Length >= 2)
        {
            string last = paragraphs[^1];
            return IsLoneQuestion(last)
                ? (last, string.Join(ParagraphBreak, paragraphs[..^1]))
                : (paragraphs[0], string.Join(ParagraphBreak, paragraphs[1..]));
        }

        int questionEnd = text.IndexOf("? ", StringComparison.Ordinal);
        if (questionEnd > 0)
        {
            return (text[..(questionEnd + 1)], text[(questionEnd + 2)..].Trim());
        }

        return (text, "");
    }

    private static bool IsLoneQuestion(string paragraph) =>
        paragraph.EndsWith('?') && !paragraph.Contains('\n', StringComparison.Ordinal) && !paragraph.Contains(". ", StringComparison.Ordinal);
}
