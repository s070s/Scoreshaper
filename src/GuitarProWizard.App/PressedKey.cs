using System.Windows.Input;

namespace GuitarProWizard.App;

/// <summary>The key that was really pressed: Windows hands Alt combinations and accent keys over under a stand-in.</summary>
internal static class PressedKey
{
    public static Key Of(KeyEventArgs eventArgs) => eventArgs.Key switch
    {
        Key.System => eventArgs.SystemKey,
        Key.DeadCharProcessed => eventArgs.DeadCharProcessedKey,
        _ => eventArgs.Key,
    };
}
