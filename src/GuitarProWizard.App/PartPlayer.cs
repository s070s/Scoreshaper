using System.Windows.Media;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.App;

/// <summary>
/// Plays one MIDI file at a time through Windows' own player (MediaPlayer uses the built-in General MIDI synthesizer,
/// so no sound bank or package is needed). Must be used on the window's thread.
/// </summary>
public sealed class PartPlayer : IDisposable
{
    private const string SoundFailedSentence = "Windows could not play the sound. Check the sound output and press Play again.";

    private MediaPlayer player = new();
    private PlayableMidi? current;

    /// <summary>Where the sound starts once Windows has opened the file (it opens asynchronously).</summary>
    private TimeSpan startAt;
    private bool isOpened;

    /// <summary>
    /// A second player that has the same file open and waits, silent, at the loop's start: opening a file takes Windows
    /// about half a second, so the loop swaps to this player instead of opening the file again at its end.
    /// </summary>
    private MediaPlayer? spare;
    private TimeSpan? loopStart;
    private bool spareIsReady;

    public PartPlayer()
    {
        Wire(player);
    }

    /// <summary>Raised when the sound ended by itself ("") or could not be played (a plain sentence).</summary>
    public event Action<string>? Finished;

    /// <summary>True from Play until Stop: a file is loaded (the position means something only then).</summary>
    public bool HasSound => current != null;

    /// <summary>Where the sound is now; the place it was moved to while Windows is still opening the file.</summary>
    public TimeSpan Position => isOpened ? player.Position : startAt;

    /// <summary>Starts the file at the given place (and, for a loop, goes back to its start with GoBackToLoopStart); the previous one must have been stopped. The player owns the file until Stop.</summary>
    public void Play(PlayableMidi midi, TimeSpan start, TimeSpan? loopStart = null)
    {
        current = midi;
        this.loopStart = loopStart;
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

    /// <summary>Opens the second player at the loop's start, so GoBackToLoopStart has no waiting to do.</summary>
    private void PrepareLoopStart()
    {
        if (current == null || loopStart == null)
        {
            return;
        }

        CloseSpare();
        spare = new MediaPlayer();
        Wire(spare);
        spare.Open(new Uri(current.Path));
    }

    /// <summary>
    /// The loop went round: the ready second player takes over at the loop's start with no gap for opening. When it is
    /// not ready yet (a very short loop), the file is opened again at the start like Seek does.
    /// </summary>
    public void GoBackToLoopStart()
    {
        if (current == null || loopStart == null)
        {
            return;
        }

        if (spare == null || !spareIsReady)
        {
            Seek(loopStart.Value);
            return;
        }

        MediaPlayer finished = player;
        player = spare;
        spare = null;
        spareIsReady = false;
        isOpened = true;
        player.Play();
        finished.Stop();
        finished.Close();
        PrepareLoopStart();
    }

    /// <summary>Stops the sound, lets go of the file and deletes it when it was a temporary one.</summary>
    public void Stop()
    {
        player.Stop();
        player.Close();
        CloseSpare();
        current?.Dispose();
        current = null;
        startAt = TimeSpan.Zero;
        isOpened = false;
    }

    public void Dispose() => Stop();

    private void Wire(MediaPlayer wired)
    {
        wired.MediaOpened += (_, _) => OnOpened(wired);
        wired.MediaEnded += (_, _) => RaiseFinished(wired, "");
        wired.MediaFailed += (_, _) => RaiseFinished(wired, SoundFailedSentence);
    }

    /// <summary>Only the player that sounds reports an end or a failure; a spare that fails just stays unready (the loop then seeks).</summary>
    private void RaiseFinished(MediaPlayer source, string problem)
    {
        if (source == player)
        {
            Finished?.Invoke(problem);
        }
    }

    private void CloseSpare()
    {
        spare?.Stop();
        spare?.Close();
        spare = null;
        spareIsReady = false;
    }

    private void Start(TimeSpan start)
    {
        startAt = start;
        isOpened = false;
        player.Open(new Uri(current!.Path));
    }

    private void OnOpened(MediaPlayer opened)
    {
        if (opened == spare)
        {
            opened.Position = loopStart ?? TimeSpan.Zero;
            spareIsReady = true;
            return;
        }

        if (opened != player)
        {
            return;
        }

        if (startAt > TimeSpan.Zero)
        {
            player.Position = startAt;
        }

        isOpened = true;
        player.Play();
        if (spare == null)
        {
            PrepareLoopStart();
        }
    }
}
