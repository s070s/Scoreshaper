using System.Windows.Media;

namespace GuitarProWizard.App;

/// <summary>Reads how long a sound file is with Windows' own media player (it plays nothing). Call it on the window's thread.</summary>
public static class SoundLength
{
    private static readonly TimeSpan WaitLimit = TimeSpan.FromSeconds(3);

    /// <summary>The length, or null when Windows cannot read the file in time.</summary>
    public static async Task<TimeSpan?> ReadAsync(string path)
    {
        var player = new MediaPlayer();
        var opened = new TaskCompletionSource<TimeSpan?>();
        player.MediaOpened += (_, _) => opened.TrySetResult(player.NaturalDuration.HasTimeSpan ? player.NaturalDuration.TimeSpan : null);
        player.MediaFailed += (_, _) => opened.TrySetResult(null);

        try
        {
            player.Open(new Uri(path));
            Task finished = await Task.WhenAny(opened.Task, Task.Delay(WaitLimit));
            return finished == opened.Task ? opened.Task.Result : null;
        }
        catch (UriFormatException)
        {
            return null;
        }
        finally
        {
            player.Close();
        }
    }
}
