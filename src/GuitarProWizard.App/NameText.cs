using System.Windows;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>A name from the song as the content of a tick box: in a text block, so WPF reads no "_" of it as an access key, and a long name breaks into two lines.</summary>
internal static class NameText
{
    public static TextBlock Of(string name) => new() { Text = name, TextWrapping = TextWrapping.Wrap };
}
