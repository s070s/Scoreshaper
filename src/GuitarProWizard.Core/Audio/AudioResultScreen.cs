using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Audio;

/// <summary>The tempo the song gets: the half or the double of the one found, or the one found.</summary>
public enum AudioTempo { Half, Found, Double }

/// <summary>One of the time signatures the add-on writes: 4/4, 3/4 or 6/8 (a beat is an eighth note in 6/8).</summary>
public sealed record AudioTimeSignature(int Beats, int Unit)
{
    public static readonly AudioTimeSignature FourFour = new(4, 4);
    public static readonly AudioTimeSignature ThreeFour = new(3, 4);
    public static readonly AudioTimeSignature SixEight = new(6, 8);

    /// <summary>The choices, in the order the list shows them.</summary>
    public static IReadOnlyList<AudioTimeSignature> All { get; } = [FourFour, ThreeFour, SixEight];

    public string Text => $"{Beats}/{Unit}";
}

/// <summary>
/// The logic of screen 10 (the result of a job): the three numbers, the Half / Double tempo fix, the time signature to confirm, the key to
/// confirm and the one write of the song when the screen is left. The song is built again for each tempo or time signature, so nothing is
/// changed over a song that was built; it is written once, with the tempo, time signature and key chosen then, and a second leave returns the
/// first result without writing again.
/// </summary>
public sealed class AudioResultScreen
{
    public const string CheckButton = "Check the notes";
    public const string LaterButton = "Later";
    public const string BringInAnotherButton = "Bring in another";

    private const string FilledBeatsNote = "Part of the song had no clear beat, so beats were filled in there at the speed around it.";

    private readonly AudioJobResult job;
    private readonly bool hasFilledBeats;
    private readonly AudioKind kind;
    private readonly string soundFilePath;
    private readonly AudioSongSaver saver;

    private readonly int foundStartTempo;
    private readonly AudioTimeSignature foundSignature;
    private AudioTimeSignature signature;
    private AudioSong song;
    private KeyPick? chosenKey;
    private AudioSaveResult? written;

    /// <summary>Builds the song for the tempo found; throws <see cref="InvalidDataException"/> (one plain sentence) when no song can be made.</summary>
    /// <param name="songsFolder">The songs folder; the song goes in its "From audio" folder.</param>
    public AudioResultScreen(AudioJobResult job, AudioKind kind, string soundFilePath, string songsFolder, int? songLimit = null)
    {
        // Filled before Half or Double is chosen, so both are counted through the whole song.
        this.job = BeatHoles.Fill(job);
        hasFilledBeats = !ReferenceEquals(this.job, job);
        this.kind = kind;
        this.soundFilePath = soundFilePath;
        saver = new AudioSongSaver(songsFolder, songLimit);
        foundSignature = AudioTimeSignature.All.FirstOrDefault(known => known.Beats == job.TimeSignatureBeats && known.Unit == job.TimeSignatureUnit)
            ?? AudioTimeSignature.FourFour;
        signature = foundSignature;
        song = AudioSongBuilder.Build(this.job, kind);
        foundStartTempo = StartTempoOf(song);
    }

    // The numbers count the notes of the built song (the ones the editor will show), not the raw found notes: a notes found
    // together on one song note count once, and a note left out of the song is not counted.
    public int NotesFound => song.Marks.Count;

    public int NotesToCheck => song.UnsureMarks.Count();

    public int NotesSure => NotesFound - NotesToCheck;

    /// <summary>True for the Drums kind: one count of hits, with no sure / to check split (a drum hit has no second method to check it).</summary>
    public bool IsDrums => kind == AudioKind.Drums;

    /// <summary>The sure and to-check cards show for notes only (Drums gives one count).</summary>
    public bool ShowsCheckCards => !IsDrums;

    /// <summary>The line under the number of the first card.</summary>
    public string FoundLabel => IsDrums ? "drum hits found" : "notes found";

    /// <summary>The sentence about found notes that have no place on the instrument and were left out, or "" when none were.</summary>
    public string LeftOutNotice => song.LeftOutNotice;

    public AudioTempo Tempo { get; private set; } = AudioTempo.Found;

    /// <summary>The tempo the song starts with as it is now chosen, such as "96 bpm": the number the Editor shows for bar 1 (the song's tempos follow the beats, so it can differ from the tempo found).</summary>
    public string TempoText => TempoIsUnknown ? $"unknown ({StartTempoOf(song)} BPM used)" : $"{StartTempoOf(song)} BPM";

    /// <summary>True when no beat was found at all: the tempo is a guess of 120.</summary>
    public bool TempoIsUnknown => job.TempoUnsure && job.BeatSeconds.Count == 0;

    /// <summary>The plain line next to the tempo: the add-on is not sure of it, or beats were filled in ("" when neither).</summary>
    public string TempoNote => TempoIsUnknown
        ? "No steady beat was found, so the tempo is a guess. Change it in the Editor if it sounds wrong."
        : string.Join(" ", new[] { UnsureTempoNote, hasFilledBeats ? FilledBeatsNote : "" }.Where(note => note.Length > 0));

    private string UnsureTempoNote => job.TempoUnsure ? "The two ways of finding the tempo disagree, so check it. Half or Double may be the right one." : "";

    public bool HasTempoNote => TempoNote.Length > 0;

    /// <summary>The starting tempo of the song built for the tempo found, as the middle of the Half / Double choice shows it.</summary>
    public string FoundTempoNumber => foundStartTempo.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Builds the song again with the half, the double or the found tempo; returns "" or the sentence that says why not (the tempo then stays as it was).</summary>
    public string ChooseTempo(AudioTempo tempo)
    {
        if (written is not null || tempo == Tempo)
        {
            return "";
        }

        try
        {
            song = AudioSongBuilder.Build(JobFor(tempo, signature), kind);
        }
        catch (InvalidDataException error)
        {
            return error.Message;
        }

        Tempo = tempo;
        return "";
    }

    /// <summary>The same as <see cref="ChooseTempo"/>, built on another thread so the window stays free; the caller keeps the tempo buttons disabled until it returns.</summary>
    public Task<string> ChooseTempoAsync(AudioTempo tempo) => Task.Run(() => ChooseTempo(tempo));

    /// <summary>The names of the time signatures the list offers, the one found marked: "4/4", "3/4 (found)", "6/8".</summary>
    public IReadOnlyList<string> TimeSignatureNames =>
        [.. AudioTimeSignature.All.Select(option => option == foundSignature ? $"{option.Text} (found)" : option.Text)];

    /// <summary>The place in <see cref="TimeSignatureNames"/> of the time signature now chosen.</summary>
    public int TimeSignatureIndex => IndexOf(signature);

    /// <summary>The place in <see cref="TimeSignatureNames"/> of the time signature the add-on found.</summary>
    public int FoundTimeSignatureIndex => IndexOf(foundSignature);

    /// <summary>The sentence that says the song has bars of different lengths and the most common one is used throughout ("" when they are alike).</summary>
    public string TimeSignatureNote => job.TimeSignatureMixed
        ? $"The bars are not all alike, so {foundSignature.Text}, the most common, is used for the whole song."
        : "";

    public bool HasTimeSignatureNote => TimeSignatureNote.Length > 0;

    /// <summary>Builds the song again in another time signature (the place in the list); returns "" or the sentence that says why not (it then stays as it was).</summary>
    public string ChooseTimeSignature(int index)
    {
        if (written is not null || index < 0 || index >= AudioTimeSignature.All.Count || index == IndexOf(signature))
        {
            return "";
        }

        try
        {
            song = AudioSongBuilder.Build(JobFor(Tempo, AudioTimeSignature.All[index]), kind);
        }
        catch (InvalidDataException error)
        {
            return error.Message;
        }

        signature = AudioTimeSignature.All[index];
        return "";
    }

    /// <summary>The same as <see cref="ChooseTimeSignature"/>, built on another thread so the window stays free.</summary>
    public Task<string> ChooseTimeSignatureAsync(int index) => Task.Run(() => ChooseTimeSignature(index));

    private static int IndexOf(AudioTimeSignature value) => AudioTimeSignature.All.ToList().IndexOf(value);

    private static int StartTempoOf(AudioSong built) => (int)Math.Round(RollPlayLine.TempoAt(built.Score, 0));

    /// <summary>The key the notes suggest by the key rule; a tie is a tie (see <see cref="KeyResult.Text"/>).</summary>
    public KeyResult Suggestion => song.KeySuggestion;

    /// <summary>The key the song gets: the one the user chose, else the suggestion when it is clear; null for a tie nobody has settled.</summary>
    public MusicalKey? Key => chosenKey?.Key ?? Suggestion.Key;

    /// <summary>The key as picked ("E Minor"); null while only a suggestion or a tie stands, so keeping a suggestion does not quietly pick the major key.</summary>
    public KeyPick? PickedKey => chosenKey;

    public bool KeyIsChosen => chosenKey is not null;

    public string KeyText => chosenKey is KeyPick chosen
        ? $"Key: {chosen.Text}"
        : Key is MusicalKey key
        ? $"Key: {KeyPhrase(key)} (suggested)"
        : Suggestion.HasNotes ? "Key: not clear" : "Key: not found";

    public string KeyHint => Key is not null
        ? "From the notes found. You can change it here or in the Editor."
        : Suggestion.HasNotes ? $"The song {TiedKeysText()}. Choose one, or leave it to the Editor." : "Choose a key, or leave it to the Editor.";

    /// <summary>A key as the key picker names it: "G major / E minor".</summary>
    private static string KeyPhrase(MusicalKey key) => key.SentenceText;

    private string TiedKeysText()
    {
        if (Suggestion.Candidates.Count == KeyNames.KeyCount)
        {
            return Suggestion.FitText;
        }

        var names = Suggestion.Candidates.Select(KeyPhrase).ToList();
        return $"fits {string.Join(", ", names.Take(names.Count - 1))} and {names[^1]} equally";
    }

    /// <summary>Takes the key the user chose ("E Minor", or the older "G/Em"); false when the text is no key.</summary>
    public bool ChooseKey(string? text)
    {
        if (written is not null || KeyPick.Parse(text) is not KeyPick key)
        {
            return false;
        }

        chosenKey = key;
        return true;
    }

    public string SaveLine
    {
        get
        {
            string name = Path.GetFileNameWithoutExtension(soundFilePath);
            string where = $"Later or {CheckButton} saves it in {AudioChoice.SavePlace} as {name}.gp (a number is added when that name is taken).";
            return NotesToCheck == 0
                ? where
                : $"{where} It stays out of runs until its {NotesToCheck} {(NotesToCheck == 1 ? "note is" : "notes are")} checked.";
        }
    }

    /// <summary>
    /// Writes the song with the chosen tempo and key, once, in the "From audio" folder. A second call returns the first result and
    /// writes nothing. A failed write is not a write: the next call tries again.
    /// </summary>
    public AudioSaveResult Leave()
    {
        if (written is not null)
        {
            return written;
        }

        var result = saver.Save(SongWithKey(), soundFilePath);
        if (result.Saved)
        {
            written = result;
        }

        return result;
    }

    private AudioSong SongWithKey()
    {
        var first = song.Score.MasterBars[0];
        bool isMinor = chosenKey?.IsMinor == true;
        bool typeChanges = isMinor != (first.KeySignatureType == KeySignatureType.Minor);
        if (Key is MusicalKey key && ((int)first.KeySignature != key.Signature || typeChanges))
        {
            new KeySignatureCommand(0, key, isMinor).Apply(song.Score);
        }

        return song;
    }

    private TempoChoice TempoChoiceFor(AudioTempo tempo) => tempo switch
    {
        AudioTempo.Half => job.HalfTempo,
        AudioTempo.Double => job.DoubleTempo,
        _ => new TempoChoice(job.TempoBeatsPerMinute, job.BeatSeconds),
    };

    private AudioJobResult JobFor(AudioTempo tempo, AudioTimeSignature chosenSignature)
    {
        var choice = TempoChoiceFor(tempo);
        return job with
        {
            BeatSeconds = choice.BeatSeconds,
            TempoBeatsPerMinute = choice.BeatsPerMinute,
            TimeSignatureBeats = chosenSignature.Beats,
            TimeSignatureUnit = chosenSignature.Unit,
        };
    }
}
