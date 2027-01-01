using System.Globalization;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Audio;

/// <summary>The three cards of screen 08, in the order they are shown.</summary>
public enum AudioCard
{
    OneInstrument,
    Chords,
    Drums,
}

/// <summary>The texts and small rules of screen 08 (choose the sound file and what is in it): the file types, the length text, the instrument and the Demo line.</summary>
public static class AudioChoice
{
    public const string DropText = "Drop a sound file here";
    public const string NotFound = "That sound file cannot be found.";
    public const string OneInstrumentTitle = "One instrument";
    public const string OneInstrumentText = "Guitar, bass or voice playing single notes only.";
    public const string ChordsTitle = "Chords";
    public const string ChordsText = "Guitar or piano playing chords. Notes are found together; you check them.";
    public const string ChordsDistortionText = "Clean guitar works best; distorted chords find only about a third.";
    public const string StoppedText = "Stopped. No notes were saved.";
    public const string ChordsHelpText = ChordsText + " " + ChordsDistortionText;
    public const string NoSongsFolder = "Choose the folder with your songs first.";
    public const string DrumsTitle = "Drums";
    public const string DrumsText = "Kick, snare and hi-hat. Toms and cymbals are not found yet.";

    /// <summary>The Choose dialog's file filter.</summary>
    public const string FileFilter = "Sound files (*.wav;*.mp3;*.flac;*.m4a)|*.wav;*.mp3;*.flac;*.m4a|All files (*.*)|*.*";

    /// <summary>The sound files that are read: by the Audio page, and by the Editor to play along with.</summary>
    public static IReadOnlyList<string> SoundEndings { get; } = [".wav", ".mp3", ".flac", ".m4a"];

    public static IReadOnlyList<string> InstrumentNames { get; } = ["Guitar", "Bass", "Voice"];

    /// <summary>The Chords card's instrument box: guitar or piano.</summary>
    public static IReadOnlyList<string> ChordInstrumentNames { get; } = ["Guitar", "Piano"];

    /// <summary>Where the songs are saved, as the screen says it.</summary>
    public static string SavePlace { get; } = $"Your songs \\ {EditorFiles.FromAudioFolder}";

    /// <summary>The Demo's line instead: the checks cannot be saved in the Demo, so a song with notes to check never enters a run.</summary>
    public const string DemoCheckLine = "Demo: you can check the notes, but saving the checks needs the full version.";

    /// <summary>What the Demo does with sound files, said where no checking follows (Drums).</summary>
    public const string DemoAudioLine = "The Demo makes songs from audio like the full version, one sound file at a time, without a limit; your checks cannot be saved.";

    /// <summary>The line under the choices: checking comes before any run; in the Demo it says the checks cannot be saved.</summary>
    public static string CheckLine { get; } = ProductInfo.IsDemo
        ? DemoCheckLine
        : "You check the notes in the Editor before the song can go into a run.";

    /// <summary>The same line for Drums: the hits are not checked, so it says to expect wrong ones and to listen first.</summary>
    public static string DrumsCheckLine { get; } = WithDemoLine("The drum hits are not checked. Expect extra and missing hits: listen to the song in the Editor before you use it in a run.");

    /// <summary>The line under the choices for the card that is chosen.</summary>
    public static string CheckLineFor(bool isDrums) => isDrums ? DrumsCheckLine : CheckLine;

    private static string WithDemoLine(string sentence) => ProductInfo.IsDemo ? $"{sentence} {DemoAudioLine}" : sentence;

    /// <summary>True when the path ends in a sound file type the add-on reads (WAV, MP3, FLAC or M4A).</summary>
    public static bool IsSoundFile(string path) =>
        SoundEndings.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public const string StillChosen = "is still chosen.";
    public const string StillPlays = "still plays along.";

    // Above this a channel holds sound; an input with nothing plugged in stays below it.
    public const float SilentChannelLevel = 0.001f;

    /// <summary>
    /// The sentence for a sound file that was not taken: it names the refused file (once) and the earlier file that stays
    /// (<paramref name="stayingPath"/>, "" for none), with <paramref name="stayingEnd"/> behind its name.
    /// </summary>
    public static string Refused(string refusedPath, string sentence, string stayingPath, string stayingEnd)
    {
        string name = Path.GetFileName(refusedPath);
        string named = sentence.Contains(name, StringComparison.OrdinalIgnoreCase) ? sentence : $"{name}: {sentence}";
        string staying = Path.GetFileName(stayingPath);
        if (staying.Length == 0 || stayingPath.Equals(refusedPath, StringComparison.OrdinalIgnoreCase))
        {
            return NoticeNames.WithName(named, name);
        }

        return NoticeNames.WithName(NoticeNames.WithName($"{named} {staying} {stayingEnd}", name), staying);
    }

    /// <summary>What became of a file with more than two channels; "" for one or two.</summary>
    public static string ManyChannelsSentence(int channels) => channels <= 2
        ? ""
        : $"This file has {channels.ToString(CultureInfo.InvariantCulture)} channels; they were mixed into one. For one instrument alone, export its channel as a file of its own.";

    /// <summary>The reading line, with what became of a file with more than two channels.</summary>
    public static string WithChannelsNote(string line, int channels) => channels <= 2 ? line : $"{line}. {ManyChannelsSentence(channels)}";

    /// <summary>The length as a musician reads it: 0:38, 4:05 or 1:02:03.</summary>
    public static string LengthText(TimeSpan length)
    {
        var wholeSeconds = TimeSpan.FromSeconds(Math.Round(length.TotalSeconds));
        return wholeSeconds.TotalHours >= 1
            ? $"{(int)wholeSeconds.TotalHours}:{wholeSeconds.Minutes:00}:{wholeSeconds.Seconds:00}"
            : $"{wholeSeconds.Minutes}:{wholeSeconds.Seconds:00}";
    }

    /// <summary>
    /// The kind the job gets: Drums for the Drums card; Piano or Chords (guitar) for the Chords card by the instrument in its box; else the
    /// instrument named in the One instrument box (Guitar when the name is unknown).
    /// </summary>
    public static AudioKind KindFor(AudioCard card, string instrument)
    {
        if (card == AudioCard.Drums)
        {
            return AudioKind.Drums;
        }

        if (card == AudioCard.Chords)
        {
            return string.Equals(instrument, "Piano", StringComparison.OrdinalIgnoreCase) ? AudioKind.Piano : AudioKind.Chords;
        }

        return Enum.TryParse(instrument, ignoreCase: true, out AudioKind kind) && kind is AudioKind.Guitar or AudioKind.Bass or AudioKind.Voice ? kind : AudioKind.Guitar;
    }
}
