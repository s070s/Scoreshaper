using System.Text;
using System.Text.Json;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings each tool had when it was last used (the tool dialog opens with them), kept as tool-settings.json next to settings.json. It is a
/// file of its own so that settings.json and every older version reading it stay as they are. A file that cannot be read or written only means
/// the dialogs open with their defaults.
/// </summary>
public sealed class ToolSettingsStore
{
    private const string FileName = "tool-settings.json";
    private const string OldSwingKey = "swing";
    private const string NewSwingKey = "swingAmount";
    private static readonly string[] ToolsWithRollSwing = ["arpeggio", "groove-and-swing"];

    private readonly string folder;
    private readonly Dictionary<string, Dictionary<string, string>> saved;

    public ToolSettingsStore(string? folder = null)
    {
        this.folder = folder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);
        saved = Read();
    }

    /// <summary>The tool's saved settings where they still suit its fields; the defaults for a tool never used, or a field that is new.</summary>
    public ToolValues Load(EditorTool tool) => ToolValues.Merge(tool.Fields, WithoutForgotten(tool, saved.GetValueOrDefault(tool.Id)));

    /// <summary>The texts saved under an id that is not a tool (the Print window), or null when none were saved.</summary>
    public ToolValues? Load(string toolId) => saved.TryGetValue(toolId, out var texts) ? new ToolValues(texts) : null;

    /// <summary>Remembers the settings of a tool (also in the file, for the next start); a choice with fixed keys is kept as its key.</summary>
    public void Save(EditorTool tool, ToolValues values)
    {
        saved[tool.Id] = WithoutForgotten(tool, values.SavedTexts(tool.Fields))!;
        Write();
    }

    /// <summary>The saved texts without the fields the tool does not remember (also those an older version saved).</summary>
    private static Dictionary<string, string>? WithoutForgotten(EditorTool tool, Dictionary<string, string>? texts) =>
        texts?.Where(entry => !tool.ForgottenKeys.Contains(entry.Key)).ToDictionary(entry => entry.Key, entry => entry.Value);

    /// <summary>Remembers these texts as they are, for a tool id.</summary>
    public void Save(string toolId, ToolValues values)
    {
        saved[toolId] = new Dictionary<string, string>(values.Texts);
        Write();
    }

    private Dictionary<string, Dictionary<string, string>> Read()
    {
        try
        {
            string path = Path.Combine(folder, FileName);
            var read = File.Exists(path)
                ? JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(File.ReadAllText(path)) ?? []
                : [];
            ConvertOldSwing(read);
            return read;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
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

    private void Write()
    {
        try
        {
            Directory.CreateDirectory(folder);
            SafeFile.WriteAllText(Path.Combine(folder, FileName), JsonSerializer.Serialize(saved), new UTF8Encoding(false));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The settings are still kept for this run; the next start opens the dialogs with their defaults.
            return;
        }
    }
}
