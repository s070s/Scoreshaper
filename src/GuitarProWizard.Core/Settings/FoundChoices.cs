using System.Collections.ObjectModel;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Core.Settings;

/// <summary>The ticked lists of the Library page (the tunings and keys found in the songs), which grow while the songs are read.</summary>
public static class FoundChoices
{
    /// <summary>
    /// After the call <paramref name="shown"/> holds one entry for each of <paramref name="texts"/>, in that order. The entry of a text that is there
    /// already stays the same object; <paramref name="make"/> is called only for a new text.
    /// </summary>
    public static void Sync<T>(ObservableCollection<T> shown, IReadOnlyList<string> texts, Func<T, string> textOf, Func<string, T> make)
        where T : class
    {
        var entries = new Dictionary<string, T>(shown.Count, StringComparer.Ordinal);
        foreach (T entry in shown)
        {
            entries.TryAdd(textOf(entry), entry);
        }

        List<T> wanted = texts.Select(text => entries.TryGetValue(text, out T? entry) ? entry : make(text)).ToList();
        ListMerge.Sync(shown, wanted, textOf, (_, _) => { });
    }
}
