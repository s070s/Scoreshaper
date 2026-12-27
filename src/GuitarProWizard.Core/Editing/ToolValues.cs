using System.Globalization;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings of one tool run: a text for each <see cref="ToolField"/> key. A tool reads them with <see cref="Int"/>, <see cref="Text"/> and
/// <see cref="Flag"/>; every value was checked against its field before the tool runs, so these reads cannot fail.
/// </summary>
public sealed class ToolValues
{
    private readonly Dictionary<string, string> texts;

    public ToolValues(IReadOnlyDictionary<string, string>? texts = null) => this.texts = new Dictionary<string, string>(texts ?? new Dictionary<string, string>());

    /// <summary>The default of every field.</summary>
    public static ToolValues Defaults(IEnumerable<ToolField> fields) => new(fields.ToDictionary(field => field.Key, field => field.Default));

    /// <summary>These saved texts where they still suit the fields (a field that is new, or whose saved text no longer fits, gets its default); keys no field knows are dropped.</summary>
    public static ToolValues Merge(IEnumerable<ToolField> fields, IReadOnlyDictionary<string, string>? saved)
    {
        var merged = new Dictionary<string, string>();
        foreach (var field in fields)
        {
            // A saved choice key becomes the shown text, and so does a word that an older version showed for the choice.
            string shown = saved is not null && saved.TryGetValue(field.Key, out string? text) ? field.ShownTextOf(text) : "";
            bool isSavedGood = saved is not null && saved.ContainsKey(field.Key) && field.Problem(shown).Length == 0;
            bool isOlderThanField = saved is not null && !saved.ContainsKey(field.Key);
            string fallback = isOlderThanField ? field.ValueWhenMissing ?? field.Default : field.Default;
            merged[field.Key] = isSavedGood ? shown : fallback;
        }

        return new ToolValues(merged);
    }

    /// <summary>These values as the settings file keeps them: a choice with fixed keys as its key, everything else as it is.</summary>
    public Dictionary<string, string> SavedTexts(IEnumerable<ToolField> fields)
    {
        var result = new Dictionary<string, string>(texts);
        foreach (var field in fields.Where(field => texts.ContainsKey(field.Key)))
        {
            result[field.Key] = field.SavedTextOf(texts[field.Key]);
        }

        return result;
    }

    public IReadOnlyDictionary<string, string> Texts => texts;

    public string Text(string key) => texts.TryGetValue(key, out string? text) ? text : "";

    public int Int(string key) => int.TryParse(Text(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : 0;

    /// <summary>The MIDI pitch of a note-name setting such as E3 (0 for a text that is no note name, which a checked value never is).</summary>
    public int Pitch(string key) => NoteNames.TryParse(Text(key), out int pitch) ? pitch : 0;

    public bool Flag(string key) => Text(key) == ToolField.ToggleText(true);

    public ToolValues With(string key, string text)
    {
        var copy = new ToolValues(texts);
        copy.texts[key] = text;
        return copy;
    }

    /// <summary>
    /// These values with the default for every hidden setting whose text does not suit its field: OK lets such a setting pass, a saved item must not
    /// keep it.
    /// </summary>
    public ToolValues WithDefaultsForHiddenFaults(IEnumerable<ToolField> fields)
    {
        var copy = new ToolValues(texts);
        foreach (var field in fields.Where(field => !field.IsShown(this) && field.Problem(Text(field.Key)).Length > 0))
        {
            copy.texts[field.Key] = field.Default;
        }

        return copy;
    }

    /// <summary>The first plain sentence of a field whose text does not suit it, or "" when all do.</summary>
    public string Problem(IEnumerable<ToolField> fields) =>
        fields.Where(field => field.IsShown(this)).Select(field => field.Problem(Text(field.Key))).FirstOrDefault(problem => problem.Length > 0) ?? "";
}
