using System.Windows.Threading;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>The window's timer for a <see cref="DelayedSave"/>. Closing the window saves all settings anyway, so nothing waiting is lost.</summary>
internal static class SaveTimer
{
    public static DelayedSave For(Action write)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(DelayedSave.WaitMilliseconds) };
        var save = new DelayedSave(write, Restart, timer.Stop);
        timer.Tick += (_, _) => save.WriteWaiting();
        return save;

        void Restart()
        {
            timer.Stop();
            timer.Start();
        }
    }
}
