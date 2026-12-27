using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Settings;

/// <summary>Saves last settings and user presets as JSON in %AppData%\ScoreShaper\.</summary>
public sealed class SettingsStore
{
    private const string LastSettingsFileName = "settings.json";
    private const string PresetsFileName = "presets.json";
    internal const string DamagedCopyLabel = "damaged";
    internal const string NewerVersionCopyLabel = "from-newer-version";
    private const string SavedCopyLabel = "saved";
    private const string UnreadCopyLabel = "unread";

    // Antivirus, backup and cloud programs hold a file for a moment only.
    private const int ReadTries = 5;
    private const int MillisecondsBetweenReadTries = 100;

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    // Settings sections hold single values and lists, so two levels (file, section) reach every setting.
    private const int SalvageDepth = 2;

    // Only the salvage of a damaged file reads a value by its run-time type, so only that path uses reflection;
    // loading and saving use the generated code of SettingsJsonContext (no reflection metadata is built at start).
    private static readonly JsonSerializerOptions SalvageOptions = new()
    {
        WriteIndented = true,
        // Hand-edited files often have comments or a comma too many; both are harmless.
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    // The same leniency for the first look at a file as for reading its values.
    private static readonly JsonDocumentOptions HandEditedJson = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    private const string DamagedNotice = "Some of your settings could not be read and are back to the defaults. The old file is kept in the settings folder.";
    private const string NewerVersionNotice =
        "These settings were saved by a newer ScoreShaper. This version uses all it knows; the full file is kept in the settings folder.";

    private readonly string folder;

    /// <summary>Why this store made new copies of settings files it could not fully use.</summary>
    private readonly HashSet<string> newCopyLabels = [];

    /// <summary>settings.json was there but could not be read, so what is on screen did not come from it.</summary>
    private bool isLastSettingsUnread;

    public SettingsStore(string? folder = null)
    {
        this.folder = folder ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), ProductInfo.Name);
    }

    /// <summary>The folder that holds settings.json, presets.json and the other files the app keeps for the person (%AppData%\ScoreShaper).</summary>
    public string Folder => folder;

    /// <summary>One sentence when the last <see cref="LoadLast"/> could not read the settings file, else "".</summary>
    public string LoadProblem { get; private set; } = "";

    /// <summary>
    /// What to tell the person when reading made a new copy of a settings or presets file, else "". A file whose content was
    /// kept before brings no word again.
    /// </summary>
    public string ResetNotice
    {
        get
        {
            if (newCopyLabels.Contains(NewerVersionCopyLabel))
            {
                return NewerVersionNotice;
            }

            return newCopyLabels.Contains(DamagedCopyLabel) ? DamagedNotice : "";
        }
    }

    public WizardSettings LoadLast()
    {
        string path = Path.Combine(folder, LastSettingsFileName);
        string? json = ReadText(path, out Exception? readError);
        isLastSettingsUnread = readError != null;
        LoadProblem = isLastSettingsUnread
            ? $"Your settings could not be read (another program may have \"{path}\" open), so the default settings are shown. Your file is copied before it is written again."
            : "";
        if (json == null)
        {
            return new WizardSettings();
        }

        WizardSettings? settings = ReadSettings(json, path, KeepAndNote);
        if (settings == null || !settings.HasAllParts())
        {
            // A file with a missing section would stop the app at start, so it is treated like a damaged file.
            KeepAndNote(path, DamagedCopyLabel);
            return new WizardSettings();
        }

        return settings;
    }

    public void SaveLast(WizardSettings settings, bool flushToDisk = true)
    {
        string path = Path.Combine(folder, LastSettingsFileName);
        if (isLastSettingsUnread)
        {
            KeepUnreadSettings(path);
        }

        WriteJson(path, Stamped(settings), SettingsJsonContext.Default.WizardSettings, flushToDisk);
    }

    /// <summary>A file that was never read is copied before it is replaced; while no copy can be made it stays as it is.</summary>
    private void KeepUnreadSettings(string path)
    {
        if (File.Exists(path) && !KeepCopy(path, UnreadCopyLabel))
        {
            throw new IOException($"\"{path}\" could not be read at the start and cannot be copied yet, so it was not changed.");
        }

        isLastSettingsUnread = false;
    }

    public Dictionary<string, WizardSettings> LoadUserPresets() => ReadUserPresets(out _);

    /// <summary>
    /// A saved preset with the name a built-in preset has now (Convert only since 2.9.0) is written to presets.json under its new name, once, so a
    /// built-in one chosen later is never taken for it. When <paramref name="start"/>, the settings the app starts with, are that preset's own, they
    /// take the new name too and are saved. A file that cannot be written leaves everything as it was.
    /// </summary>
    public void KeepRenamedPresets(WizardSettings start)
    {
        string path = Path.Combine(folder, PresetsFileName);
        string? json = ReadText(path, out _);
        JsonObject? root = json == null ? null : ParsePresets(json);
        if (root == null)
        {
            return;
        }

        var renamed = new Dictionary<string, string>();
        var presets = ReadUserPresets(out _, renamed);
        if (renamed.Count == 0)
        {
            return;
        }

        try
        {
            // Only the key changes: writing the presets as they were read would lose those this version cannot read.
            var kept = new JsonObject();
            foreach (var (name, preset) in root)
            {
                kept[renamed.GetValueOrDefault(name, name)] = preset?.DeepClone();
            }

            SafeFile.WriteAllText(path, kept.ToJsonString(Indented), new UTF8Encoding(false), flushToDisk: true);
            if (renamed.TryGetValue(start.PresetName, out string? newName) && AreSettingsOf(start, presets[newName], newName))
            {
                start.PresetName = newName;
                SaveLast(start);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The names are shown as before, and the next start tries again.
        }
    }

    /// <summary>True when choosing the preset would change nothing in these settings but their preset name.</summary>
    private static bool AreSettingsOf(WizardSettings settings, WizardSettings preset, string presetName)
    {
        var chosen = preset.Clone();
        PersonalSettings.CarryIntoPreset(chosen, settings, settings, presetName);
        chosen.PresetName = settings.PresetName;
        return TextOf(Stamped(chosen)) == TextOf(Stamped(settings));
    }

    private static string TextOf(WizardSettings settings) => JsonSerializer.Serialize(settings, SettingsJsonContext.Default.WizardSettings);

    /// <summary>The saved presets before a change. A file that cannot be read stops the change, so it is never written over.</summary>
    private Dictionary<string, WizardSettings> LoadPresetsToChange()
    {
        var presets = ReadUserPresets(out Exception? readError);
        if (readError != null)
        {
            // The path lets the window's sentence name the file.
            readError.Data[ErrorText.PathKey] = Path.Combine(folder, PresetsFileName);
            throw readError;
        }

        return presets;
    }

    /// <param name="renamed">Takes the old and the new name of every preset that had to be read under another one.</param>
    private Dictionary<string, WizardSettings> ReadUserPresets(out Exception? readError, Dictionary<string, string>? renamed = null)
    {
        string path = Path.Combine(folder, PresetsFileName);
        string? json = ReadText(path, out readError);
        if (json == null)
        {
            return [];
        }

        JsonObject? root = ParsePresets(json);
        if (root == null)
        {
            KeepAndNote(path, DamagedCopyLabel);
            return [];
        }

        // Each preset is read on its own, so one preset that cannot be read does not lose the others.
        var presets = new Dictionary<string, WizardSettings>();
        foreach (var (name, presetJson) in root)
        {
            WizardSettings? preset = presetJson == null ? null : ReadSettings(presetJson.ToJsonString(), path, KeepAndNote);
            if (preset != null && preset.HasAllParts())
            {
                // A name a built-in preset has now (renamed in 1.2.2 or new) would hide the saved one: keep it under another name.
                string keptName = BuiltInPresets.IsReservedName(name) ? FreeSavedName(name, root, presets) : name;
                preset.PresetName = keptName;
                presets[keptName] = preset;
                if (keptName != name)
                {
                    renamed?.Add(name, keptName);
                }
                continue;
            }

            // Several bad presets make one copy: content that is kept already is not copied again.
            KeepAndNote(path, DamagedCopyLabel);
        }

        return presets;
    }

    /// <summary>"name (saved)", numbered ("name (saved) 2") when that is taken by another saved preset.</summary>
    private static string FreeSavedName(string name, JsonObject root, Dictionary<string, WizardSettings> presets)
    {
        string candidate = $"{name} ({SavedCopyLabel})";
        for (int number = 2; root.ContainsKey(candidate) || presets.ContainsKey(candidate); number++)
        {
            candidate = $"{name} ({SavedCopyLabel}) {number}";
        }

        return candidate;
    }

    public void SaveUserPreset(string name, WizardSettings settings)
    {
        var presets = LoadPresetsToChange();
        var copy = Stamped(settings);
        copy.PresetName = name;
        if (PresetNameRules.SavedNameLike(presets.Keys, name) is { } replaced)
        {
            presets.Remove(replaced);
        }

        presets[name] = copy;
        WritePresets(presets);
    }

    /// <summary>Gives a saved preset another name. False when there is no preset with the old name or the new name is already taken.</summary>
    public bool RenameUserPreset(string oldName, string newName)
    {
        var presets = LoadPresetsToChange();
        // A change of capitals only is allowed: the name that is taken is then the preset's own.
        string? taken = PresetNameRules.SavedNameLike(presets.Keys, newName);
        if ((taken != null && taken != oldName) || !presets.Remove(oldName, out WizardSettings? preset))
        {
            return false;
        }

        preset.PresetName = newName;
        presets[newName] = preset;
        WritePresets(presets);
        return true;
    }

    /// <summary>Removes a saved preset. False when there is no preset with that name.</summary>
    public bool DeleteUserPreset(string name)
    {
        var presets = LoadPresetsToChange();
        if (!presets.Remove(name))
        {
            return false;
        }

        WritePresets(presets);
        return true;
    }

    /// <summary>
    /// Every preset written now lost what only a newer version knew, so each gets this version's number: else each later change would
    /// make the copy and show the notice again.
    /// </summary>
    private void WritePresets(Dictionary<string, WizardSettings> presets)
    {
        foreach (WizardSettings preset in presets.Values)
        {
            preset.AppVersion = RunningVersion;
        }

        WriteJson(Path.Combine(folder, PresetsFileName), presets, SettingsJsonContext.Default.DictionaryStringWizardSettings);
    }

    /// <summary>A settings file given to the command line tool; never changed or copied.</summary>
    public static WizardSettings? LoadFile(string path) => LoadFile(path, out _);

    /// <summary>As <see cref="LoadFile(string)"/>; when it gives null, <paramref name="problem"/> says why: not found, could not be read, or not a settings file.</summary>
    public static WizardSettings? LoadFile(string path, out string problem) => LoadFile(path, out problem, out _);

    /// <summary>As <see cref="LoadFile(string, out string)"/>; <paramref name="note"/> says when values that could not be read were replaced by defaults, else "".</summary>
    public static WizardSettings? LoadFile(string path, out string problem, out string note)
    {
        problem = "";
        note = "";
        if (!File.Exists(path))
        {
            problem = $"The settings file \"{path}\" was not found.";
            return null;
        }

        string? json = ReadText(path, out _);
        if (json == null)
        {
            problem = $"The settings file \"{path}\" could not be read.";
            return null;
        }

        bool hasReplacedValues = false;
        WizardSettings? settings = ReadSettings(json, path, (_, label) => hasReplacedValues |= label == DamagedCopyLabel);
        if (settings == null || !settings.HasAllParts() || !HasASettingsName(json))
        {
            problem = $"\"{path}\" is not a ScoreShaper settings file.";
            return null;
        }

        note = hasReplacedValues ? $"Some values in \"{path}\" could not be read, so their defaults are used." : "";
        return settings;
    }

    /// <summary>
    /// Reads settings from any app version. Values this version cannot read (a choice added by a newer version, or a
    /// hand-edited mistake) keep their defaults, and everything else is kept; the original file is kept as a copy.
    /// </summary>
    private static WizardSettings? ReadSettings(string json, string path, Action<string, string>? keepCopy)
    {
        WizardSettings? settings = TryDeserialize(json);
        if (settings == null)
        {
            JsonObject? root = ParseObject(json);
            if (root == null)
            {
                return null;
            }

            settings = new WizardSettings();
            SalvageInto(settings, root, SalvageDepth);
            keepCopy?.Invoke(path, DamagedCopyLabel);
        }

        if (settings.FormatVersion > WizardSettings.CurrentFormatVersion || IsFromANewerProgram(settings.AppVersion))
        {
            // The next save writes this version's format, so the newer file is kept for when the newer app is back.
            keepCopy?.Invoke(path, NewerVersionCopyLabel);
        }

        return Upgrade(settings);
    }

    /// <summary>
    /// Brings settings saved by an older version to the current format. The 1.2.2 preset renames are handled here by
    /// name (no saved value changed its meaning); when a value does get a new meaning, raise
    /// WizardSettings.CurrentFormatVersion and add a step here, e.g. "if (settings.FormatVersion &lt; 2) { ... }".
    /// </summary>
    private static WizardSettings Upgrade(WizardSettings settings)
    {
        // Capella was offered up to 2.10 but never readable. An empty entry of a damaged list goes with it; the check after reading handles a missing list.
        settings.Input?.FileTypes?.RemoveAll(fileType => fileType is null || ReadFailures.IsCapellaEnding(fileType));
        UseDefaultsForUnknownChoices(settings);

        // A preset renamed in 1.2.2: the saved values are kept, only the name shown in the list is the new one.
        // A hand-edited file may have no name at all; the file check after reading handles that.
        if (settings.PresetName is not { } presetName)
        {
            return settings;
        }

        // The preset between repeat signs cut with 4 bars before, which joined short blocks. A value changed by hand made the name "Custom".
        if ((BuiltInPresets.RenamedTo(presetName) ?? presetName) == BuiltInPresets.RepeatSignPartsPresetName
            && settings.Split?.MinimumBarsPerPart == BuiltInPresets.EarlierShortestRepeatSignPart)
        {
            settings.Split.MinimumBarsPerPart = 1;
        }

        // The whole-song presets cut silent bars off the start and end before. A value changed by hand made the name "Custom".
        if (BuiltInPresets.KeepsSilentEnds(BuiltInPresets.RenamedTo(presetName) ?? presetName) && settings.Split is { LeaveOutEmptyBars: true })
        {
            settings.Split.LeaveOutEmptyBars = false;
            settings.Split.LeaveOutSilentParts = true;
        }

        // The presets with files per family wrote silent parts before. A value changed by hand made the name "Custom".
        if (BuiltInPresets.NowLeavesOutSilentParts(BuiltInPresets.RenamedTo(presetName) ?? presetName) && settings.Split is not null)
        {
            settings.Split.LeaveOutSilentParts = true;
        }

        if (BuiltInPresets.KeepsOldSettings(presetName))
        {
            // The saved values differ from the merged preset, and values that differ from a preset show as Custom.
            settings.PresetName = BuiltInPresets.CustomPresetName;
        }
        else if (BuiltInPresets.RenamedTo(presetName) is { } newName)
        {
            settings.PresetName = newName;
        }

        return settings;
    }

    /// <summary>A number no choice has (a row of buttons left with nothing chosen saved -1) loads the default.</summary>
    private static void UseDefaultsForUnknownChoices(WizardSettings settings)
    {
        var defaults = new WizardSettings();
        if (settings.Look is { } look)
        {
            look.Theme = Known(look.Theme, defaults.Look.Theme);
            look.MainColour = Known(look.MainColour, defaults.Look.MainColour);
            look.Motion = Known(look.Motion, defaults.Look.Motion);
        }

        if (settings.Sound is { } sound)
        {
            sound.Engine = Known(sound.Engine, defaults.Sound.Engine);
        }
    }

    private static T Known<T>(T value, T fallback) where T : struct, Enum => Enum.IsDefined(value) ? value : fallback;

    /// <summary>Copies every value that can be read into the object, one property at a time; the others keep their defaults.</summary>
    private static void SalvageInto(object target, JsonObject json, int depth)
    {
        foreach (PropertyInfo property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanWrite || !json.TryGetPropertyValue(property.Name, out JsonNode? node) || node == null)
            {
                continue;
            }

            object? value = TryDeserialize(node, property.PropertyType);
            if (value != null)
            {
                property.SetValue(target, value);
                continue;
            }

            // A whole section could not be read: read its values one by one into the section's defaults.
            object? section = property.GetValue(target);
            if (depth > 1 && section != null && node is JsonObject sectionJson)
            {
                SalvageInto(section, sectionJson, depth - 1);
            }
        }
    }

    private static WizardSettings Stamped(WizardSettings settings)
    {
        var copy = settings.Clone();
        copy.FormatVersion = WizardSettings.CurrentFormatVersion;
        copy.AppVersion = RunningVersion;
        return copy;
    }

    private static string RunningVersion { get; } = typeof(SettingsStore).Assembly.GetName().Version?.ToString(3) ?? "";

    /// <summary>A newer program may know settings this one leaves out when it saves, also while the format number is the same.</summary>
    private static bool IsFromANewerProgram(string? savedVersion) =>
        Version.TryParse(savedVersion, out Version? saved) && Version.TryParse(RunningVersion, out Version? running) && saved > running;

    /// <summary>The file's text; null when there is no file, or when it cannot be read (then <paramref name="readError"/> says why).</summary>
    private static string? ReadText(string path, out Exception? readError)
    {
        readError = null;
        for (int attempt = 1; File.Exists(path); attempt++)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A locked or unreadable file falls back to defaults instead of blocking the start.
                if (attempt == ReadTries)
                {
                    readError = error;
                    break;
                }

                Thread.Sleep(MillisecondsBetweenReadTries);
            }
        }

        return null;
    }

    private static WizardSettings? TryDeserialize(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, SettingsJsonContext.Default.WizardSettings);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static object? TryDeserialize(JsonNode node, Type type)
    {
        try
        {
            return node.Deserialize(type, SalvageOptions);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>False for {} or another program's file (a presets file too), which would otherwise load as all defaults.</summary>
    private static bool HasASettingsName(string json) =>
        ParseObject(json) is { } root && typeof(WizardSettings).GetProperties().Any(property => root.ContainsKey(property.Name));

    /// <summary>
    /// The text as an object; null when it is not one. It is built name by name, also inside: a name that is there twice takes its last
    /// value, as in normal reading, instead of failing later when the names are used.
    /// </summary>
    private static JsonObject? ParseObject(string json) => ParseObject(json, ObjectOf);

    /// <summary>presets.json: a preset name that is there twice keeps both presets, the later one under the next free "name (saved)".</summary>
    private static JsonObject? ParsePresets(string json) => ParseObject(json, PresetsOf);

    private static JsonObject? ParseObject(string json, Func<JsonElement, JsonObject> build)
    {
        try
        {
            using var document = JsonDocument.Parse(json, HandEditedJson);
            return document.RootElement.ValueKind == JsonValueKind.Object ? build(document.RootElement) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonObject PresetsOf(JsonElement element)
    {
        var presets = new JsonObject();
        foreach (JsonProperty property in element.EnumerateObject())
        {
            string name = presets.ContainsKey(property.Name) ? FreeSavedName(property.Name, presets, []) : property.Name;
            presets[name] = NodeOf(property.Value);
        }

        return presets;
    }

    private static JsonObject ObjectOf(JsonElement element)
    {
        var result = new JsonObject();
        foreach (JsonProperty property in element.EnumerateObject())
        {
            result[property.Name] = NodeOf(property.Value);
        }

        return result;
    }

    private static JsonNode? NodeOf(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Object => ObjectOf(value),
        JsonValueKind.Array => new JsonArray(value.EnumerateArray().Select(NodeOf).ToArray()),
        // The value outlives the document it was read from.
        _ => JsonValue.Create(value.Clone()),
    };

    private void KeepAndNote(string path, string label)
    {
        if (KeepCopy(path, label, out bool isNew) && isNew)
        {
            newCopyLabels.Add(label);
        }
    }

    /// <summary>The next save replaces the file, so a dated copy keeps its content for recovery. False when there is no copy.</summary>
    internal static bool KeepCopy(string path, string label) => KeepCopy(path, label, out _);

    /// <summary>As <see cref="KeepCopy(string, string)"/>; <paramref name="isNew"/> is false when the newest copy holds this content already.</summary>
    private static bool KeepCopy(string path, string label, out bool isNew)
    {
        isNew = false;
        if (IsKeptAlready(path, label))
        {
            return true;
        }

        string copyName = $"{Path.GetFileNameWithoutExtension(path)}.{label}-{Music.FileDates.Text(DateTime.Now, "yyyy-MM-dd_HH-mm-ss")}.json";
        string copyPath = Path.Combine(Path.GetDirectoryName(path)!, copyName);
        try
        {
            File.Copy(path, copyPath, overwrite: false);
            isNew = true;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Loading must still work; a copy from the same second may already exist.
            return File.Exists(copyPath);
        }
    }

    /// <summary>True when the newest copy with this label holds the same bytes as the file.</summary>
    private static bool IsKeptAlready(string path, string label)
    {
        string pattern = $"{Path.GetFileNameWithoutExtension(path)}.{label}-*.json";
        try
        {
            // The date in the name sorts by age.
            string? newest = Directory.GetFiles(Path.GetDirectoryName(path)!, pattern).Order(StringComparer.OrdinalIgnoreCase).LastOrDefault();
            return newest != null && File.ReadAllBytes(newest).AsSpan().SequenceEqual(File.ReadAllBytes(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private void WriteJson<T>(string path, T value, JsonTypeInfo<T> typeInfo, bool flushToDisk = true)
    {
        Directory.CreateDirectory(folder);
        SafeFile.WriteAllText(path, JsonSerializer.Serialize(value, typeInfo), new UTF8Encoding(false), flushToDisk);
    }
}
