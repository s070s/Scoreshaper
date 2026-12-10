using System.IO;
using System.Windows.Threading;
using GuitarProWizard.Core.Playback;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.Sound;

/// <summary>
/// Plays one MIDI file at a time through the app's playback engine: the notes go straight to Windows' MIDI output, so the
/// sound starts at once and the last notes ring out. When another player of the app starts, this one stops and says it
/// finished. Must be used on the window's thread; <see cref="Finished"/> is raised there too.
/// </summary>
public sealed class SongPlayer : IDisposable
{
    private const string UnreadableSentence = "This sound could not be read. Make the part again and press Play.";

    /// <summary>What <see cref="current"/> holds for a sound made in memory: nothing to delete.</summary>
    private static readonly PlayableMidi NoFile = new("");

    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private PlayableMidi? current;
    private bool isOwner;
    private bool loopsItself;
    private bool isLogged = true;
    private double lineDelay;
    private TimeSpan? loopStart;

    public SongPlayer()
    {
        SoundDevice.Engine.Finished += OnEngineFinished;
    }

    /// <summary>Raised when the sound ended by itself or was taken by another player (""), or could not be played (a plain sentence).</summary>
    public event Action<string>? Finished;

    /// <summary>How much later the play line is drawn than the notes are sent (the sound reaches the ears late); also while playing.</summary>
    public double LineDelayMilliseconds
    {
        get => lineDelay;
        set
        {
            lineDelay = value;
            if (isOwner)
            {
                SoundDevice.Engine.OutputDelayMilliseconds = value;
            }
        }
    }

    /// <summary>True from Play until Stop: a file is loaded (the position means something only then).</summary>
    public bool HasSound => current != null;

    /// <summary>Where the sound is now (what is heard, the output's delay taken into account).</summary>
    public TimeSpan Position => isOwner ? TimeSpan.FromMilliseconds(SoundDevice.Engine.Position) : TimeSpan.Zero;

    /// <summary>
    /// Starts the file at <paramref name="start"/>. With both loop ends the engine plays the loop itself; with only its
    /// start, <see cref="GoBackToLoopStart"/> goes back. The player owns the file until Stop.
    /// </summary>
    public void Play(PlayableMidi midi, TimeSpan start, TimeSpan? loopStart = null, TimeSpan? loopEnd = null, int speedPercent = 100)
    {
        Stop();
        if (ReadTimeline(midi.Path) is not { } timeline)
        {
            midi.Dispose();
            Report(UnreadableSentence);
            return;
        }

        Play(timeline, start, [], loopStart, loopEnd, speedPercent);
        current = midi;
    }

    /// <summary>
    /// Starts a sound made in memory (the Editor's song, a typed note): no file. <paramref name="silentChunks"/> are the MIDI
    /// tracks that stay silent; <see cref="SetSilentChunks"/> changes them while playing.
    /// </summary>
    public void Play(
        SoundTimeline timeline, TimeSpan start, IEnumerable<int> silentChunks, TimeSpan? loopStart = null, TimeSpan? loopEnd = null, int speedPercent = 100,
        TimeSpan? until = null, CountIn? countIn = null)
    {
        Stop();
        current = NoFile;
        this.loopStart = loopStart;
        loopsItself = loopStart is not null && loopEnd is not null;
        if (!SoundDevice.IsAvailable)
        {
            Report(SoundDevice.NoOutputSentence);
            return;
        }

        var engine = SoundDevice.Claim(this, OnTakenAway);
        isOwner = true;
        engine.SetSpeed(speedPercent);
        engine.OutputDelayMilliseconds = lineDelay;
        isLogged = false;
        engine.SetSilentChunks(silentChunks);
        engine.SetLoop(loopsItself ? loopStart!.Value.TotalMilliseconds : null, loopsItself ? loopEnd!.Value.TotalMilliseconds : null);
        engine.Play(timeline, start.TotalMilliseconds, until?.TotalMilliseconds, countIn);
        SoundDevice.Started();
    }

    /// <summary>A new speed (50 to 150 percent) while playing: the music goes on from where it is.</summary>
    public void SetSpeed(int percent)
    {
        if (isOwner)
        {
            SoundDevice.Engine.SetSpeed(percent);
        }
    }

    /// <summary>The same song with or without the metronome's clicks: it goes on at the same time.</summary>
    public void ChangeTimeline(SoundTimeline timeline)
    {
        if (isOwner)
        {
            SoundDevice.Engine.ChangeTimeline(timeline);
        }
    }

    /// <summary>Tracks were muted or soloed while playing: their notes stop or come back at once.</summary>
    public void SetSilentChunks(IEnumerable<int> chunks)
    {
        if (isOwner)
        {
            SoundDevice.Engine.SetSilentChunks(chunks);
        }
    }

    /// <summary>Goes on from another place: the sounding notes end and the settings of the new place are sent first.</summary>
    public void Seek(TimeSpan position)
    {
        if (isOwner)
        {
            SoundDevice.Engine.Seek(position.TotalMilliseconds);
        }
    }

    /// <summary>The loop went round (for a loop whose end the engine does not know): back to its start.</summary>
    public void GoBackToLoopStart()
    {
        if (!loopsItself && loopStart is { } start)
        {
            Seek(start);
        }
    }

    /// <summary>Stops the sound, lets go of the file and deletes it when it was a temporary one.</summary>
    public void Stop()
    {
        if (isOwner)
        {
            WriteSoundLog();
            SoundDevice.Release(this);
        }

        isOwner = false;
        DisposeFile();
    }

    public void Dispose()
    {
        Stop();
        SoundDevice.Engine.Finished -= OnEngineFinished;
    }

    private static SoundTimeline? ReadTimeline(string path)
    {
        try
        {
            return SoundTimeline.From(File.ReadAllBytes(path));
        }
        catch (Exception)
        {
            // A missing or broken file (any reader failure) means this sound cannot be played; the player says so, never a crash.
            return null;
        }
    }

    /// <summary>Another player took the sound: this one stops as if its song had ended.</summary>
    private void OnTakenAway()
    {
        isOwner = false;
        DisposeFile();
        Report("");
    }

    /// <summary>Raised on the sound thread: handled on the window's thread, only by the player whose song it was.</summary>
    private void OnEngineFinished() => dispatcher.BeginInvoke(() =>
    {
        if (isOwner && current != null && !SoundDevice.Engine.IsPlaying)
        {
            WriteSoundLog();
            Finished?.Invoke("");
        }
    });

    private void DisposeFile()
    {
        if (!ReferenceEquals(current, NoFile))
        {
            current?.Dispose();
        }

        current = null;
    }

    /// <summary>One line in the sound log per play, written once when it ends.</summary>
    private void WriteSoundLog()
    {
        if (isLogged)
        {
            return;
        }

        isLogged = true;
        SoundLog.Write(CrashLog.Folder, SoundDevice.Engine.Report, lineDelay);
    }

    private void Report(string problem) => dispatcher.BeginInvoke(() => Finished?.Invoke(problem));
}
