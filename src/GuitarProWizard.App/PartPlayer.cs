using System.Windows.Media;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App;

/// <summary>
/// Plays one MIDI file at a time through Windows' own player (MediaPlayer uses the built-in General MIDI synthesizer,
/// so no sound bank or package is needed). Must be used on the window's thread.
/// </summary>
public sealed class PartPlayer : IDisposable
{
    private readonly MediaPlayer player = new();
    private PlayableMidi? current;

    /// <summary>Where the sound starts once Windows has opened the file (it opens asynchronously).</summary>
    private TimeSpan startAt;
    private bool isOpened;

    public PartPlayer()
    {
        player.MediaOpened += (_, _) => OnOpened();
        player.MediaEnded += (_, _) => Finished?.Invoke("");
        player.MediaFailed += (_, eventArgs) =>
            Finished?.Invoke($"This part cannot be played: {eventArgs.ErrorException?.Message ?? "Windows could not open the sound."}");
    }

    /// <summary>Raised when the sound ended by itself ("") or could not be played (a plain sentence).</summary>
    public event Action<string>? Finished;

    /// <summary>True from Play until Stop: a file is loaded (the position means something only then).</summary>
    public bool HasSound => current != null;

    /// <summary>Where the sound is now; the place it was moved to while Windows is still opening the file.</summary>
    public TimeSpan Position => isOpened ? player.Position : startAt;

    /// <summary>Starts the file at the given place; the previous one must have been stopped. The player owns the file until Stop.</summary>
    public void Play(PlayableMidi midi, TimeSpan start)
    {
        current = midi;
        Start(start);
    }

    /// <summary>
    /// Moves the sound to a place by stopping and starting the same file there: Windows' MIDI player then never leaves a
    /// note hanging, which setting its position in the middle of a note could.
    /// </summary>
    public void Seek(TimeSpan position)
    {
        if (current == null)
        {
            return;
        }

        player.Stop();
        player.Close();
        Start(position);
    }

    /// <summary>Stops the sound, lets go of the file and deletes it when it was a temporary one.</summary>
    public void Stop()
    {
        player.Stop();
        player.Close();
        current?.Dispose();
        current = null;
        startAt = TimeSpan.Zero;
        isOpened = false;
    }

    public void Dispose() => Stop();

    private void Start(TimeSpan start)
    {
        startAt = start;
        isOpened = false;
        player.Open(new Uri(current!.Path));
    }

    private void OnOpened()
    {
        if (startAt > TimeSpan.Zero)
        {
            player.Position = startAt;
        }

        isOpened = true;
        player.Play();
    }
}
