using System.Globalization;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>What kind of control a tool setting has in the tool dialog.</summary>
public enum ToolFieldKind
{
    /// <summary>A whole number between Min and Max (a text box).</summary>
    Number,

    /// <summary>One of a list of words (a drop-down).</summary>
    Choice,

    /// <summary>On or off (a check box).</summary>
    Toggle,

    /// <summary>A note name such as E3 or C#4 (a text box); middle C is C4.</summary>
    Pitch,

    /// <summary>Free text (a text box); the field's own check says whether it is good.</summary>
    Text,
}

/// <summary>
/// One setting of a tool, shown as one row of the tool dialog. Every value is kept as text (<see cref="ToolValues"/>), so the same
/// settings can be remembered, shown and replayed. Make one with <see cref="Number"/>, <see cref="Choice"/> or <see cref="Toggle"/>.
/// </summary>
public sealed record ToolField(string Key, string Label, ToolFieldKind Kind, string Default, int Min = 0, int Max = 0, IReadOnlyList<string>? Choices = null, Func<string, string>? Check = null)
{
    private const string On = "true";
    private const string Off = "false";

    public static ToolField Number(string key, string label, int defaultValue, int min, int max) =>
        new(key, label, ToolFieldKind.Number, defaultValue.ToString(CultureInfo.InvariantCulture), min, max);

    public static ToolField Choice(string key, string label, string defaultChoice, params string[] choices) =>
        new(key, label, ToolFieldKind.Choice, defaultChoice, Choices: choices);

    /// <summary>A drop-down whose choices may change while the program runs (a live list, such as the scale names with the saved scales).</summary>
    public static ToolField Choice(string key, string label, string defaultChoice, IReadOnlyList<string> choices) =>
        new(key, label, ToolFieldKind.Choice, defaultChoice, Choices: choices);

    public static ToolField Toggle(string key, string label, bool defaultValue) =>
        new(key, label, ToolFieldKind.Toggle, defaultValue ? On : Off);

    public static ToolField Pitch(string key, string label, string defaultName) =>
        new(key, label, ToolFieldKind.Pitch, defaultName);

    public static ToolField Text(string key, string label, string defaultText, Func<string, string>? check = null) =>
        new(key, label, ToolFieldKind.Text, defaultText, Check: check);

    /// <summary>"" when the text is a good value of this setting, else a plain sentence that says what to type.</summary>
    public string Problem(string text) => Kind switch
    {
        ToolFieldKind.Number when !int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) || number < Min || number > Max =>
            $"{Label}: type a whole number from {Min} to {Max}.",
        ToolFieldKind.Choice when Choices is null || !Choices.Contains(text) => $"{Label}: pick one of the choices.",
        ToolFieldKind.Toggle when text != On && text != Off => $"{Label}: choose on or off.",
        ToolFieldKind.Pitch when !NoteNames.TryParse(text, out _) => $"{Label}: type a note name such as E3 or C#4.",
        ToolFieldKind.Text => Check?.Invoke(text) ?? "",
        _ => "",
    };

    /// <summary>The text of a toggle's state, as <see cref="ToolValues"/> keeps it.</summary>
    public static string ToggleText(bool isOn) => isOn ? On : Off;
}
