namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The audio file that is being read (where it starts, and whether the person has just added it), with what the Editor does while and after it is read.
/// A file that is not new is read again: for a song that was just opened, for other speakers, or after a new file could not be read.
/// </summary>
public sealed record BackingAudioRead(string Path, double OffsetSeconds, bool IsNew)
{
    private const int NormalSpeedPercent = 100;

    private string Reading => BackingAudioText.Reading(System.IO.Path.GetFileName(Path));

    /// <summary>Only a file the person has just added starts a playing song again; reading one again starts nothing.</summary>
    public bool RestartsSong => IsNew;

    /// <summary>The start the file is used with: one that is only read again keeps the present start, which may have been changed while it was read.</summary>
    public double StartToUse(BackingAudioEntry? present) => !IsNew && present?.Path == Path ? present.OffsetSeconds : OffsetSeconds;

    /// <summary>The message line when the reading starts, or null to leave it: a file read again never covers another sentence.</summary>
    public string? LineAtStart(string line) => IsNew || line.Length == 0 ? Reading : null;

    /// <summary>The message line when the reading is done or stopped: the "Reading" sentence of an opened song goes, anything written meanwhile stays.</summary>
    public string LineAfter(string line) => !IsNew && line == Reading ? "" : line;

    /// <summary>What Play says about the audio file it cannot use yet; "" when the audio is ready or nothing is read.</summary>
    public static string SentenceAtPlay(BackingAudioRead? running, bool isReady)
    {
        if (running is null || isReady)
        {
            return "";
        }

        return running.IsNew ? running.Reading : BackingAudioText.StillReading;
    }

    /// <summary>The audio a song saved under a new name keeps: the one in use, else the remembered one that is still being read (a new file only once it was read).</summary>
    public static BackingAudioEntry? EntryToKeep(BackingAudioEntry? present, BackingAudioRead? running)
    {
        if (present is not null)
        {
            return present;
        }

        return running is { IsNew: false } ? new BackingAudioEntry(running.Path, running.OffsetSeconds) : null;
    }

    /// <summary>After a new file could not be read with no audio in use, the file remembered for the song is read once more; null otherwise.</summary>
    public BackingAudioRead? AfterFailure(BackingAudioEntry? present, BackingAudioEntry? remembered, Func<string, bool> fileExists)
    {
        // Only after a new file: a remembered file that fails would otherwise be read for ever.
        if (!IsNew || present is not null || remembered is null || !fileExists(remembered.Path))
        {
            return null;
        }

        return new BackingAudioRead(remembered.Path, remembered.OffsetSeconds, IsNew: false);
    }

    /// <summary>
    /// The speed the Editor shows and plays at: 100 with an audio file, which keeps its pitch only there. A play that started before the audio was there
    /// keeps the chosen speed until it ends.
    /// </summary>
    public static int ShownSpeed(bool hasAudio, bool playStartedBeforeAudio, int chosenPercent) => hasAudio && !playStartedBeforeAudio ? NormalSpeedPercent : chosenPercent;
}
