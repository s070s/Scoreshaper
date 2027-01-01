using System.Text.Json;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings each tool had when it was last used (the tool dialog opens with them), kept as tool-settings.json next to settings.json. It is a
/// file of its own so that settings.json and every older version reading it stay as they are. A file that cannot be read or written only means
/// the dialogs open with their defaults at the next start; every change follows <see cref="KeptFile{TList}"/>. It has no version line.
/// </summary>
public sealed class ToolSettingsStore
{
    private const string FileName = "tool-settings.json";
    private const string OldSwingKey = "swing";
    private const string NewSwingKey = "swingAmount";
    private static readonly string[] ToolsWithRollSwing = ["arpeggio", "groove-and-swing"];

    private readonly KeptFile<Dictionary<string, Dictionary<string, string>>> file;
    private Dictionary<string, Dictionary<string, string>> saved;

    public ToolSettingsStore(string? folder = null)
    {
        file = new(folder, FileName, Parse, read => JsonSerializer.Serialize(read), () => []);
        saved = file.Read();
    }

    /// <summary>The tool's saved settings where they still suit its fields; the defaults for a tool never used, or a field that is new.</summary>
    public ToolValues Load(EditorTool tool) => ToolValues.Merge(tool.Fields, WithoutForgotten(tool, saved.GetValueOrDefault(tool.Id)));

    /// <summary>The texts saved under an id that is not a tool (the Print window), or null when none were saved.</summary>
    public ToolValues? Load(string toolId) => saved.TryGetValue(toolId, out var texts) ? new ToolValues(texts) : null;

    /// <summary>Remembers the settings of a tool (also in the file, for the next start); a choice with fixed keys is kept as its key.</summary>
    public void Save(EditorTool tool, ToolValues values) => Keep(tool.Id, WithoutForgotten(tool, values.SavedTexts(tool.Fields))!);

    /// <summary>Reset all settings: every tool (and the Print window) is as never used, also in the file. The files of saved items are others.</summary>
    public void Clear()
    {
        saved = [];
        file.Change(
            read =>
            {
                read.Clear();
                return "";
            },
            read => saved = read);
    }

    /// <summary>The saved texts without the fields the tool does not remember (also those an older version saved).</summary>
    private static Dictionary<string, string>? WithoutForgotten(EditorTool tool, Dictionary<string, string>? texts) =>
        texts?.Where(entry => !tool.ForgottenKeys.Contains(entry.Key)).ToDictionary(entry => entry.Key, entry => entry.Value);

    /// <summary>Remembers these texts as they are, for a tool id.</summary>
    public void Save(string toolId, ToolValues values) => Keep(toolId, new Dictionary<string, string>(values.Texts));

    /// <summary>Kept for this run even when the file cannot be changed; no window waits for an answer.</summary>
    private void Keep(string toolId, Dictionary<string, string> texts)
    {
        saved[toolId] = texts;
        file.Change(
            read =>
            {
                read[toolId] = texts;
                return "";
            },
            read => saved = read);
    }

    private static Dictionary<string, Dictionary<string, string>>? Parse(string json)
    {
        var read = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(json);
        if (read is not null)
        {
            ConvertOldSwing(read);
        }

        return read;
    }

    /// <summary>
    /// Chord to arpeggio and Groove and swing used to keep their swing as 0 (straight) to 66 percent; they now use Apply swing's scale, 50 (straight) to 75.
    /// The old value moves to the new key on the new scale, once: the old key is gone afterwards.
    /// </summary>
    private static void ConvertOldSwing(Dictionary<string, Dictionary<string, string>> read)
    {
        foreach (var texts in ToolsWithRollSwing.Select(id => read.GetValueOrDefault(id)).OfType<Dictionary<string, string>>())
        {
            if (!texts.Remove(OldSwingKey, out string? oldText))
            {
                continue;
            }

            if (int.TryParse(oldText, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int oldPercent) && oldPercent is >= 0 and <= SwingMarks.RollMostPercent)
            {
                texts[NewSwingKey] = SwingMarks.AmountOfRollPercent(oldPercent).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
    }
}
