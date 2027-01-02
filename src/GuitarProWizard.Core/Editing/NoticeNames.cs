namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The bold first sentence of a notice ends at the first full stop with a space behind it, and a name such as "Gtr. 1" has one. The space behind a dot of a
/// name is therefore made a no-break space: it looks the same and ends no sentence.
/// </summary>
public static class NoticeNames
{
    private const char NoBreakSpace = '\u00A0';

    /// <summary>A sentence about a file where no row shows its name: the name stands in front, unless the sentence has it already.</summary>
    public static string About(string path, string sentence)
    {
        string name = Path.GetFileName(path);
        return WithName(sentence.Contains(name, StringComparison.OrdinalIgnoreCase) ? sentence : $"{name}: {sentence}", name);
    }

    /// <summary><see cref="WithName"/> for each name of a track; the longest first, so a name inside a longer one does not hide it.</summary>
    public static string WithTrackNames(string sentence, IEnumerable<string> names) =>
        names.OrderByDescending(name => name.Length).Aggregate(sentence, WithName);

    /// <summary>The sentence with a no-break space behind each dot of the name (a track name or a file name) that a space follows, wherever the name stands.</summary>
    public static string WithName(string sentence, string name)
    {
        // A name of signs alone, such as ".", would take away the real full stops.
        if (!name.Any(char.IsLetterOrDigit))
        {
            return sentence;
        }

        var letters = sentence.ToCharArray();
        for (int start = sentence.IndexOf(name, StringComparison.Ordinal); start >= 0; start = sentence.IndexOf(name, start + 1, StringComparison.Ordinal))
        {
            KeepTogether(letters, start, name.Length);
        }

        return new string(letters);
    }

    private static void KeepTogether(char[] letters, int start, int length)
    {
        for (int at = start; at < start + length; at++)
        {
            if (letters[at] == '.' && at + 1 < letters.Length && letters[at + 1] == ' ')
            {
                letters[at + 1] = NoBreakSpace;
            }
        }
    }
}
