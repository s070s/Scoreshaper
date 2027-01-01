namespace GuitarProWizard.Core.Audio;

/// <summary>What is played in the sound file: one single-note instrument, drums, chords or piano (the last two came with contract version 2).</summary>
public enum AudioKind
{
    Guitar,
    Bass,
    Voice,
    Drums,
    Chords,
    Piano,
}

/// <summary>One note heard in the sound file. Pitches are MIDI note numbers; times are seconds from the start of the file.</summary>
/// <param name="Pitch">The note the song gets.</param>
/// <param name="Sure">False when the add-on is unsure, so the user can check the note.</param>
/// <param name="HeardAsPitch">What the first method heard, when it differs from <paramref name="Pitch"/> (the same as Pitch otherwise).</param>
/// <param name="AfterBend">True for a note that follows a bend or slide, which may be an extra note.</param>
/// <param name="Velocity">How strongly the note was played, as a MIDI velocity (1 to 127); 90 where the finder does not measure it.</param>
public sealed record FoundNote(int Pitch, double StartSeconds, double EndSeconds, bool Sure, int HeardAsPitch, bool AfterBend, int Velocity = 90);

/// <summary>One way to count the beats: its tempo and the beat times in seconds.</summary>
public sealed record TempoChoice(double BeatsPerMinute, IReadOnlyList<double> BeatSeconds);

/// <summary>
/// What a finished job returns: the notes (drum hits use General MIDI drum numbers), the beat times and the tempo, and the
/// half and double tempo with their beats as ready alternatives for the Half / Double fix.
/// </summary>
/// <param name="TimeSignatureBeats">The beats in a bar (the 3 of 3/4); 4 when the add-on did not look for the bar length.</param>
/// <param name="TimeSignatureUnit">The note value of one beat (the 4 of 3/4).</param>
/// <param name="TempoUnsure">True when the add-on is not sure of the tempo, so the app can ask the user to check it. With no beat found at all (BeatSeconds empty) the tempo is unknown and 120 is used.</param>
/// <param name="FirstBarStartSeconds">Where the first bar starts (the first downbeat); null when no downbeat was found, so the first beat starts the first bar.</param>
/// <param name="TimeSignatureMixed">True when the bars were not all alike (another of 4/4, 3/4 and 6/8 also showed up).</param>
/// <param name="CommonBarBeats">The most common number of beats from one downbeat to the next, which the 4/4 chosen when unsure does not say; 4 when no bar was found.</param>
/// <param name="SourceSampleRate">The sample rate the sound file had, in hertz; 0 when not known.</param>
/// <param name="BarsShiftSeconds">The first strong beat from which four bars or more stand off the bar lines counted from the first one, as after a single shorter bar; null when none do.</param>
/// <param name="SecondsRead">How much sound was read from the file; 0 when not known.</param>
/// <param name="ClaimedSeconds">The length the head of the file claims, which may be wrong; 0 when it claims none.</param>
/// <param name="SourceChannels">The number of channels the sound file had; 0 when not known.</param>
public sealed record AudioJobResult(
    IReadOnlyList<FoundNote> Notes,
    IReadOnlyList<double> BeatSeconds,
    double TempoBeatsPerMinute,
    TempoChoice HalfTempo,
    TempoChoice DoubleTempo,
    int TimeSignatureBeats = 4,
    int TimeSignatureUnit = 4,
    bool TempoUnsure = false,
    double? FirstBarStartSeconds = null,
    bool TimeSignatureMixed = false,
    int CommonBarBeats = 4,
    int SourceSampleRate = 0,
    double? BarsShiftSeconds = null,
    double SecondsRead = 0,
    double ClaimedSeconds = 0,
    int SourceChannels = 0);

/// <summary>The names of the job's steps, in the order they run, as the progress list shows them.</summary>
public static class AudioStepNames
{
    public const string Reading = "Reading the file";
    public const string Beats = "Finding the beat and tempo";
    public const string Notes = "Finding the notes";
    public const string CrossCheck = "Checking the notes a second way";
    public const string DrumHits = "Finding the drum hits";
}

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
    /// <summary>The version of this contract the add-on was built for (<see cref="AudioContract.Version"/>), so the app can refuse an add-on it does not understand.</summary>
    int ContractVersion { get; }

    /// <summary>
    /// Reads the sound file and finds its notes (or drum hits). Problems come as an <see cref="InvalidDataException"/>
    /// whose message is one plain sentence; a cancelled token ends the job with an <see cref="OperationCanceledException"/>.
    /// </summary>
    AudioJobResult Transcribe(string path, AudioKind kind, IProgress<AudioStep> progress, CancellationToken cancellation);
}

/// <summary>
/// The contract's version: 1 is the first (the job result carries the half and double tempo); 2 adds the Chords and Piano kinds
/// and the time signature and tempo-unsure flag of the result. Raise it with every change. The app accepts only an add-on
/// built for exactly this version (see AddonLocator).
/// </summary>
public static class AudioContract
{
    public const int Version = 3;
}

/// <summary>The plain sentences a musician reads when a sound file cannot be read.</summary>
public static class AudioFailures
{
    public const string NoMediaFoundation =
        "This Windows cannot read sound files because Media Foundation is missing. Install the Media Feature Pack from Microsoft (Windows Settings > System > Optional features), then try again.";

    public const string Damaged = "This sound file is damaged or empty and cannot be read. Export or download it again.";

    public const string UnknownFormat = "ScoreShaper cannot read this kind of sound file. Use a WAV, MP3, FLAC or M4A file.";

    public const string Unexpected = "Something went wrong while listening to this sound file. Try again, or export the file again.";

    public const string NoNotes = "No notes were found in this sound file. Try another file.";

    public const string NoDrumHits = "No drum hits were found in this sound file. Try another file.";

    /// <summary>The longest sound file the add-on reads, in minutes (a 10-minute mono file is about 53 MB of samples); <see cref="TooLong"/> names it.</summary>
    public const int MostMinutes = 10;

    public const string TooLong = "This sound file is longer than 10 minutes. Cut it into parts and run each.";

    public const string OutOfMemory = "This sound file is too big for this PC. Try a shorter part of it.";

    public const string NoMemoryToStart = "This PC has too little free memory to start the Audio Add-on. Close other programs, then try again.";

    public const string NativeBlocked =
        "Windows blocked a file of the Audio Add-on. Allow it (in the file's Properties, or in your security program), then press Check again.";

    public const string RuntimeMissing =
        "The Audio Add-on needs the Microsoft Visual C++ 2015-2022 Redistributable (x64), which does not come with it. Install it from Microsoft, then press Check again.";

    /// <summary>A sound recorded below this rate has no sound above half of it, so high notes can be missing.</summary>
    public const int LowSampleRateHertz = 16000;

    private const string DownloadAgainStart = "Download the add-on again";

    /// <summary>True for a known rate below <see cref="LowSampleRateHertz"/>.</summary>
    public static bool IsLowSampleRate(int sampleRate) => sampleRate > 0 && sampleRate < LowSampleRateHertz;

    /// <summary>The note for a file recorded at a low sample rate, such as "recorded at 8 kHz, so high notes may be missing".</summary>
    public static string LowSampleRate(int sampleRate, bool isDrums = false)
    {
        // At this rate or lower nothing as high as a hi-hat is left in the file.
        const int NoHiHatHertz = 12000;
        string rate = (sampleRate / 1000.0).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        string lost = isDrums && sampleRate <= NoHiHatHertz ? "hi-hats cannot be found" : "high notes may be missing";
        return $"recorded at {rate} kHz, so {lost}";
    }

    /// <summary>True for a sentence about the add-on itself (a blocked or missing file, a missing runtime): the app shows it on the add-on's problem screen, with Check again.</summary>
    public static bool IsAddonProblem(string message) =>
        message is NativeBlocked or RuntimeMissing || message.StartsWith(DownloadAgainStart, StringComparison.Ordinal);
}
