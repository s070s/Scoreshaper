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

    public PartPlayer()
    {
        player.MediaEnded += (_, _) => Finished?.Invoke("");
        player.MediaFailed += (_, eventArgs) =>
            Finished?.Invoke($"This part cannot be played: {eventArgs.ErrorException?.Message ?? "Windows could not open the sound."}");
    }

    /// <summary>Raised when the sound ended by itself ("") or could not be played (a plain sentence).</summary>
    public event Action<string>? Finished;

    /// <summary>Starts the file; the previous one must have been stopped. The player owns the file until Stop.</summary>
    public void Play(PlayableMidi midi)
    {
        current = midi;
        player.Open(new Uri(midi.Path));
        player.Play();
    }

    /// <summary>Stops the sound, lets go of the file and deletes it when it was a temporary one.</summary>
    public void Stop()
    {
        player.Stop();
        player.Close();
        current?.Dispose();
        current = null;
    }

    public void Dispose() => Stop();
}
