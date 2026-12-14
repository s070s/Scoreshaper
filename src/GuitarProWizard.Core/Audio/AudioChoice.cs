using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Audio;

/// <summary>The texts and small rules of screen 08 (choose the sound file and what is in it): the file types, the length text, the instrument and the Demo line.</summary>
public static class AudioChoice
{
    public const string DropText = "Drop a sound file here";
    public const string NotFound = "That sound file cannot be found.";
    public const string OneInstrumentTitle = "One instrument";
    public const string OneInstrumentText = "Guitar, bass or voice playing single notes. Chords are not found yet.";
    public const string NoSongsFolder = "Choose the folder with your songs first.";
    public const string DrumsTitle = "Drums";
    public const string DrumsText = "Kick, snare and hi-hat. Toms and cymbals are not found yet.";

    /// <summary>The Choose dialog's file filter.</summary>
    public const string FileFilter = "Sound files (*.wav;*.mp3;*.flac;*.m4a)|*.wav;*.mp3;*.flac;*.m4a|All files (*.*)|*.*";

    private static readonly string[] SoundEndings = [".wav", ".mp3", ".flac", ".m4a"];

    public static IReadOnlyList<string> InstrumentNames { get; } = ["Guitar", "Bass", "Voice"];

    /// <summary>Where the songs are saved, as the screen says it.</summary>
    public static string SavePlace { get; } = $"Your songs \\ {EditorFiles.FromAudioFolder}";

    /// <summary>The line under the choices: checking comes before any run, and the Demo's limit when this is the Demo.</summary>
    public static string CheckLine { get; } = ProductInfo.SongsPerRunLimit is int limit
        ? $"You check the notes in the editor before the song can go into a run. Demo: up to {limit} songs per run, as with files."
        : "You check the notes in the editor before the song can go into a run.";

    /// <summary>True when the path ends in a sound file type the add-on reads (WAV, MP3, FLAC or M4A).</summary>
    public static bool IsSoundFile(string path) =>
        SoundEndings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>The length as a musician reads it: 0:38, 4:05 or 1:02:03.</summary>
    public static string LengthText(TimeSpan length)
    {
        var wholeSeconds = TimeSpan.FromSeconds(Math.Round(length.TotalSeconds));
        return wholeSeconds.TotalHours >= 1
            ? $"{(int)wholeSeconds.TotalHours}:{wholeSeconds.Minutes:00}:{wholeSeconds.Seconds:00}"
            : $"{wholeSeconds.Minutes}:{wholeSeconds.Seconds:00}";
    }

    /// <summary>The kind the job gets: Drums for the Drums card, else the instrument named in the box (Guitar when the name is unknown).</summary>
    public static AudioKind KindFor(bool isDrums, string instrument)
    {
        if (isDrums)
        {
            return AudioKind.Drums;
        }

        return Enum.TryParse(instrument, ignoreCase: true, out AudioKind kind) && kind != AudioKind.Drums ? kind : AudioKind.Guitar;
    }
}
