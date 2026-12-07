namespace GuitarProWizard.Core.Audio;

/// <summary>What is played in the sound file: one single-note instrument, or drums.</summary>
public enum AudioKind
{
    Guitar,
    Bass,
    Voice,
    Drums,
}

/// <summary>One note heard in the sound file. Pitches are MIDI note numbers; times are seconds from the start of the file.</summary>
/// <param name="Pitch">The note the song gets.</param>
/// <param name="Sure">False when the add-on is unsure, so the user can check the note.</param>
/// <param name="HeardAsPitch">What the first method heard, when it differs from <paramref name="Pitch"/> (the same as Pitch otherwise).</param>
/// <param name="AfterBend">True for a note that follows a bend or slide, which may be an extra note.</param>
public sealed record FoundNote(int Pitch, double StartSeconds, double EndSeconds, bool Sure, int HeardAsPitch, bool AfterBend);

/// <summary>What a finished job returns: the notes (drum hits use General MIDI drum numbers), the beat times and the tempo.</summary>
public sealed record AudioJobResult(IReadOnlyList<FoundNote> Notes, IReadOnlyList<double> BeatSeconds, double TempoBeatsPerMinute);

/// <summary>One line of the job's progress: a step, whether it is done, how long it took, a short result and the time left overall.</summary>
/// <param name="Result">A short result such as "96 bpm, 4/4", or "" while the step runs.</param>
/// <param name="TimeLeft">The estimate for the whole job, or null while it is unknown.</param>
public sealed record AudioStep(string Name, bool Done, TimeSpan Elapsed, string Result, TimeSpan? TimeLeft);

/// <summary>
/// What the app asks of the Audio Add-on. The add-on (a separate download) implements it; the app never references the
/// add-on's code or NAudio, it only loads the add-on and talks through this interface.
/// </summary>
public interface IAudioAddon
{
    /// <summary>The version of this contract the add-on was built for, so the app can refuse an add-on it does not understand.</summary>
    int ContractVersion { get; }

    /// <summary>
    /// Reads the sound file and finds its notes (or drum hits). Problems come as an <see cref="InvalidDataException"/>
    /// whose message is one plain sentence; a cancelled token ends the job with an <see cref="OperationCanceledException"/>.
    /// </summary>
    AudioJobResult Transcribe(string path, AudioKind kind, IProgress<AudioStep> progress, CancellationToken cancellation);
}

/// <summary>The plain sentences a musician reads when a sound file cannot be read.</summary>
public static class AudioFailures
{
    public const string NoMediaFoundation =
        "This Windows cannot read sound files because Media Foundation is missing. Install the Media Feature Pack from Microsoft (Settings > System > Optional features), then try again.";

    public const string Damaged = "This sound file is damaged or empty and cannot be read. Export or download it again.";

    public const string UnknownFormat = "ScoreShaper cannot read this kind of sound file. Use a WAV, MP3, FLAC or M4A file.";
}
