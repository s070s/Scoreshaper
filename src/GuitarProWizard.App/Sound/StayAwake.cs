using System.Runtime.InteropServices;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// Keeps Windows from turning the screen off or going to sleep (see <see cref="StayAwakeWishes"/>). A request belongs to the thread that made it, so
/// call this from the window's thread only.
/// </summary>
internal static class StayAwake
{
    public static StayAwakeWishes Wishes { get; } = new(flags => _ = SetThreadExecutionState(flags));

    [DllImport("kernel32.dll")]
    private static extern uint SetThreadExecutionState(uint flags);
}
