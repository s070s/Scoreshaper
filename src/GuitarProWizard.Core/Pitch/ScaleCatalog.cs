using System.Collections;

namespace GuitarProWizard.Core.Pitch;

/// <summary>
/// The scales every scale list offers (tool dialogs and the Fretboard pane): the built-in scales of <see cref="ScaleTable.All"/>,
/// then the saved ones of "My scales" (<see cref="CustomScaleStore"/>, set by the program at start; none until then). The lists are
/// read again each time they are shown, so a scale saved or deleted while the program runs is listed at once.
/// </summary>
public static class ScaleCatalog
{
    /// <summary>The words some scale lists offer beside the scales; no saved scale may take one of them as its name.</summary>
    public const string OffWord = "Off";

    public const string SongKeyWord = "Song key";
    public const string SelectedNotesWord = "Selected notes";

    /// <summary>The last line of every scale list: it opens the My scales window.</summary>
    public const string MyScalesLine = "My scales…";

    private static CustomScaleStore? customScales;

    public static IReadOnlyList<string> BuiltInNames { get; } = [.. ScaleTable.All.Select(scale => scale.Name)];

    /// <summary>The built-in names, then the saved scales.</summary>
    public static IReadOnlyList<string> Names { get; } = Listed([], []);

    /// <summary>The saved scales of "My scales", or null before the program sets them.</summary>
    public static CustomScaleStore? CustomScales => customScales;

    public static void UseCustomScales(CustomScaleStore? store) => customScales = store;

    /// <summary>The built-in scale or the saved scale with this name (capitals ignored), or null.</summary>
    public static Scale? Find(string? name) => ScaleTable.Find(name) ?? customScales?.Find(name);

    /// <summary>A live list: the words before, every scale name, then the words after ("Custom").</summary>
    public static IReadOnlyList<string> Listed(string[] before, string[] after) =>
        new LiveList(() => [.. before, .. BuiltInNames, .. customScales?.Names ?? [], .. after]);

    /// <summary>Whether these choices are scales. One name alone does not say it: "Major" is a chord too.</summary>
    public static bool IsScaleList(IReadOnlyList<string> choices) => ScaleTable.All.All(scale => choices.Contains(scale.Name));

    /// <summary>The choices as a drop-down shows them: a scale list ends with <see cref="MyScalesLine"/>, every other list stays as it is.</summary>
    public static IReadOnlyList<string> WithMyScalesLine(IReadOnlyList<string> choices) => IsScaleList(choices) ? [.. choices, MyScalesLine] : choices;

    /// <summary>
    /// The choice of a scale list after the My scales window: the scale saved there, else the one chosen before; the first of the list when that one was deleted.
    /// </summary>
    public static string ChoiceAfterMyScales(IReadOnlyList<string> choices, string? savedScale, string before)
    {
        string? Listed(string? name) => choices.FirstOrDefault(choice => string.Equals(choice, name, StringComparison.OrdinalIgnoreCase));
        return Listed(savedScale) ?? Listed(before) ?? choices[0];
    }

    /// <summary>A list whose items are read again on every use.</summary>
    private sealed class LiveList(Func<IReadOnlyList<string>> read) : IReadOnlyList<string>
    {
        public int Count => read().Count;

        public string this[int index] => read()[index];

        public IEnumerator<string> GetEnumerator() => read().GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
