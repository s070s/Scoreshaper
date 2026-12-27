namespace GuitarProWizard.Core.Settings;

/// <summary>
/// What a sign key is called. WPF names it by its place ("Oem1"), which says nothing: the App asks Windows for the character on the keyboard in use.
/// The settings file keeps the WPF name.
/// </summary>
public static class KeyCharacters
{
    private const string SignKey = "Oem";

    /// <summary>The character of a key by its WPF name, or "" when it has none; set by the App at start.</summary>
    public static Func<string, string> OfKeyboard { get; set; } = _ => "";

    /// <summary>The name to show for a key: the character of a sign key when the keyboard has one, else the WPF name.</summary>
    public static string NameOf(string keyName)
    {
        if (!keyName.StartsWith(SignKey, StringComparison.Ordinal))
        {
            return keyName;
        }

        string character = OfKeyboard(keyName);
        return character.Length > 0 ? character : keyName;
    }
}
