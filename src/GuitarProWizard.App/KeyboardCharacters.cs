using System.Runtime.InteropServices;
using System.Windows.Input;

namespace GuitarProWizard.App;

/// <summary>Asks Windows which character a key has on the keyboard in use.</summary>
internal static class KeyboardCharacters
{
    private const uint VirtualKeyToCharacter = 2;

    /// <summary>The high bits only mark an accent key; the character is in the low ones.</summary>
    private const uint CharacterBits = 0xFFFF;

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint code, uint mapType);

    /// <summary>The character of the key with this WPF name, or "" when it has none.</summary>
    public static string Of(string keyName)
    {
        if (!Enum.TryParse(keyName, out Key key))
        {
            return "";
        }

        uint mapped = MapVirtualKey((uint)KeyInterop.VirtualKeyFromKey(key), VirtualKeyToCharacter);
        char character = (char)(mapped & CharacterBits);
        bool isShown = character != 0 && !char.IsControl(character) && !char.IsWhiteSpace(character);
        return isShown ? character.ToString() : "";
    }
}
