namespace GuitarProWizard.Core.Music;

/// <summary>For the saved lists of named things, where two names that differ only in capitals count as one.</summary>
public static class NamedEntries
{
    /// <summary>
    /// Adds the value under the name, or, when the list has that name already, under the name with the first free number ("my minor 2"), so no
    /// entry of a file that was put together by hand is lost. A numbered name is at most <paramref name="longestName"/> letters, as longer ones
    /// are left out when the file is read the next time.
    /// </summary>
    public static void AddUnderFreeName<T>(this SortedDictionary<string, T> entries, string name, T value, int longestName)
    {
        string freeName = name;
        for (int number = 2; entries.ContainsKey(freeName); number++)
        {
            string ending = $" {number}";
            freeName = TextCut.At(name, longestName - ending.Length).TrimEnd() + ending;
        }

        entries[freeName] = value;
    }
}
