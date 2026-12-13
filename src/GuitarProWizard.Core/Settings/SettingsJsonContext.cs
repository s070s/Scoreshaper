using System.Text.Json;
using System.Text.Json.Serialization;

namespace GuitarProWizard.Core.Settings;

/// <summary>
/// The settings file format (settings.json and presets.json) as generated code, so the first load at start does not build reflection
/// metadata for every settings type. The file stays as it was: indented, choices as words, comments and a comma too many allowed.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    // Hand-edited files often have comments or a comma too many; both are harmless.
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(WizardSettings))]
[JsonSerializable(typeof(Dictionary<string, WizardSettings>))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext;

/// <summary>The copy made by WizardSettings.Clone: compact text with the plain default options, never written to a file.</summary>
[JsonSerializable(typeof(WizardSettings))]
internal sealed partial class CloneJsonContext : JsonSerializerContext;
