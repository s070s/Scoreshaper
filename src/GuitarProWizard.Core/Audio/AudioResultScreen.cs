using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Audio;

/// <summary>The tempo the song gets: the half or the double of the one found, or the one found.</summary>
public enum AudioTempo { Half, Found, Double }

/// <summary>
/// The logic of screen 10 (the result of a job): the three numbers, the Half / Double tempo fix, the key to confirm and the one write
/// of the song when the screen is left. The song is built again for each tempo, so nothing is changed over a song that was built; it is
/// written once, with the tempo and key chosen then, and a second leave returns the first result without writing again.
/// </summary>
public sealed class AudioResultScreen
{
    public const string CheckButton = "Check the notes";
    public const string LaterButton = "Later";
    public const string BringInAnotherButton = "Bring in another";

    private readonly AudioJobResult job;
    private readonly AudioKind kind;
    private readonly string soundFilePath;
    private readonly AudioSongSaver saver;

    private AudioSong song;
    private KeyPick? chosenKey;
    private AudioSaveResult? written;

    /// <summary>Builds the song for the tempo found; throws <see cref="InvalidDataException"/> (one plain sentence) when no song can be made.</summary>
    /// <param name="songsFolder">The songs folder; the song goes in its "From audio" folder.</param>
    public AudioResultScreen(AudioJobResult job, AudioKind kind, string soundFilePath, string songsFolder, int? songLimit = null)
    {
        this.job = job;
        this.kind = kind;
        this.soundFilePath = soundFilePath;
        saver = new AudioSongSaver(songsFolder, songLimit);
        song = AudioSongBuilder.Build(job, kind);
    }

    public int NotesFound => job.Notes.Count;

    public int NotesToCheck => job.Notes.Count(note => !note.Sure);

    public int NotesSure => NotesFound - NotesToCheck;

    public AudioTempo Tempo { get; private set; } = AudioTempo.Found;

    /// <summary>The tempo of the song as it is now chosen, such as "96 bpm".</summary>
    public string TempoText => $"{Math.Round(TempoChoiceFor(Tempo).BeatsPerMinute)} bpm";

    /// <summary>The tempo found, as the middle of the Half / Double choice shows it.</summary>
    public string FoundTempoNumber => Math.Round(job.TempoBeatsPerMinute).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Builds the song again with the half, the double or the found tempo; returns "" or the sentence that says why not (the tempo then stays as it was).</summary>
    public string ChooseTempo(AudioTempo tempo)
    {
        if (written is not null || tempo == Tempo)
        {
            return "";
        }

        try
        {
            song = AudioSongBuilder.Build(WithTempo(tempo), kind);
        }
        catch (InvalidDataException error)
        {
            return error.Message;
        }

        Tempo = tempo;
        return "";
    }

    /// <summary>The key the notes suggest by the key rule; a tie is a tie (see <see cref="KeyResult.Text"/>).</summary>
    public KeyResult Suggestion => song.KeySuggestion;

    /// <summary>The key the song gets: the one the user chose, else the suggestion when it is clear; null for a tie nobody has settled.</summary>
    public MusicalKey? Key => chosenKey?.Key ?? Suggestion.Key;

    /// <summary>The key as picked ("E Minor"); a suggestion shows as its major key; null for a tie nobody has settled.</summary>
    public KeyPick? PickedKey => chosenKey ?? (Suggestion.Key is MusicalKey suggested ? KeyPick.Of(suggested.Signature, isMinor: false) : null);

    public bool KeyIsChosen => chosenKey is not null;

    public string KeyText => chosenKey is KeyPick chosen
        ? $"Key: {chosen.Text}"
        : Key is MusicalKey key
        ? $"Key: {key.Text} (suggested)"
        : Suggestion.HasNotes ? "Key: not clear" : "Key: not found";

    public string KeyHint => Key is not null
        ? "From the notes found. You can change it here or in the editor."
        : Suggestion.HasNotes ? $"The song {Suggestion.FitText}. Choose one, or leave it to the editor." : "Choose a key, or leave it to the editor.";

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
            string where = $"Saved in {AudioChoice.SavePlace}, named {name}.gp (a number is added when that name is taken).";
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

    private AudioJobResult WithTempo(AudioTempo tempo)
    {
        var choice = TempoChoiceFor(tempo);
        return job with { BeatSeconds = choice.BeatSeconds, TempoBeatsPerMinute = choice.BeatsPerMinute };
    }
}
