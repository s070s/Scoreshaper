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
    public const string OpenButton = "Open in the Editor";
    public const string LaterButton = "Later";
    public const string BringInAnotherButton = "Bring in another";

    private const string CheckSignatureNote = "The bars are not all alike, so check the time signature. The whole song gets the one chosen here.";

    private const string FilledBeatsNote = "Part of the song had no clear beat, so beats were filled in there at the speed around it.";

    // The shortest bar that is another time signature; multiples of 3 or 4 (8, 9, 12) are bars with strong beats missed.
    private const int ShortestOtherBar = 5;

    // Less sound than the file claims is said only when both are passed.
    private const double LeastMissingSeconds = 3;
    private const double LeastMissingShare = 0.05;

    private readonly AudioJobResult job;
    private readonly bool hasFilledBeats;
    private readonly AudioKind kind;
    private readonly string soundFilePath;
    private readonly AudioSongSaver saver;

    private int foundStartTempo;
    private readonly AudioTimeSignature foundSignature;
    private AudioTimeSignature signature;
    private bool hasChosenSignature;
    private AudioSong song;
    private KeyPick? chosenKey;
    private AudioSaveResult? written;

    /// <summary>Builds the song for the tempo found; throws <see cref="InvalidDataException"/> (one plain sentence) when no song can be made.</summary>
    public AudioResultScreen(AudioJobResult job, AudioKind kind, string soundFilePath)
    {
        // Filled before Half or Double is chosen, so both are counted through the whole song.
        this.job = BeatHoles.Fill(job);
        hasFilledBeats = !ReferenceEquals(this.job, job);
        this.kind = kind;
        this.soundFilePath = soundFilePath;
        saver = new AudioSongSaver();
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

    // A drum hit has no second method to check it, and a song can come out with no unsure note.
    private bool HasNothingToCheck => IsDrums || NotesToCheck == 0;

    public string Title => $"{Path.GetFileNameWithoutExtension(soundFilePath)} is ready{(HasNothingToCheck ? "" : " to check")}";

    /// <summary>The text of the button that opens the song.</summary>
    public string OpenButtonText => HasNothingToCheck ? OpenButton : CheckButton;

    /// <summary>The line under the number of the first card.</summary>
    public string FoundLabel => IsDrums ? "drum hits found" : "notes found";

    /// <summary>
    /// What is missing from the song, each on a line of its own: notes with no place on the instrument, and sound the file should
    /// have held. "" when nothing is.
    /// </summary>
    public string LeftOutNotice => string.Join(Environment.NewLine, new[] { CutShortNotice, song.LeftOutNotice }.Where(line => line.Length > 0));

    /// <summary>The line that says less sound could be read than the file claims to hold, or "" when about all of it was.</summary>
    public string CutShortNotice
    {
        get
        {
            double missing = job.ClaimedSeconds - job.SecondsRead;
            // The small padding of MP3 and M4A never reaches both limits.
            if (missing <= LeastMissingSeconds || missing <= LeastMissingShare * job.ClaimedSeconds)
            {
                return "";
            }

            string read = AudioChoice.LengthText(TimeSpan.FromSeconds(job.SecondsRead));
            string claimed = AudioChoice.LengthText(TimeSpan.FromSeconds(job.ClaimedSeconds));
            return $"Only {read} of sound could be read, although the file says {claimed}. If the recording is longer than that, "
                + "it was probably not downloaded or copied completely: bring it in again.";
        }
    }

    /// <summary>The line that says high notes may be missing because of the file's low sample rate, or "" for any other file.</summary>
    public string LowSampleRateNotice
    {
        get
        {
            if (!AudioFailures.IsLowSampleRate(job.SourceSampleRate))
            {
                return "";
            }

            string words = AudioFailures.LowSampleRate(job.SourceSampleRate, IsDrums);
            return $"{char.ToUpperInvariant(words[0])}{words[1..]}.";
        }
    }

    /// <summary>The line that says how a file with more than two channels was read, or "" for one or two.</summary>
    public string ManyChannelsNotice => AudioChoice.ManyChannelsSentence(job.SourceChannels);

    public AudioTempo Tempo { get; private set; } = AudioTempo.Found;

    /// <summary>The tempo the song starts with as it is now chosen, such as "96 bpm": the number the Editor shows for bar 1 (the song's tempos follow the beats, so it can differ from the tempo found).</summary>
    public string TempoText => TempoIsUnknown ? $"unknown ({StartTempoOf(song)} BPM used)" : $"{StartTempoOf(song)} BPM";

    /// <summary>True when no beat was found at all: the tempo is a guess of 120.</summary>
    public bool TempoIsUnknown => job.TempoUnsure && job.BeatSeconds.Count == 0;

    /// <summary>The plain line next to the tempo: the add-on is not sure of it, or beats were filled in ("" when neither).</summary>
    public string TempoNote => TempoIsUnknown
        ? "No steady beat was found, so the tempo is a guess. Change it in the Editor if it sounds wrong."
        : string.Join(" ", new[] { UnsureTempoNote, hasFilledBeats ? FilledBeatsNote : "" }.Where(note => note.Length > 0));

    private string UnsureTempoNote => job.TempoUnsure ? "ScoreShaper is not sure of this tempo, so check it. Half or Double may be the right one." : "";

    public bool HasTempoNote => TempoNote.Length > 0;

    /// <summary>The starting tempo of the song built for the tempo found and the time signature chosen, as the middle of the Half / Double choice shows it.</summary>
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

    /// <summary>
    /// The names of the time signatures the list offers, the one found marked: "4/4", "3/4 (found)", "6/8"; none is marked when the
    /// bars have a length the list does not offer.
    /// </summary>
    public IReadOnlyList<string> TimeSignatureNames =>
        [.. AudioTimeSignature.All.Select(option => option == foundSignature && !HasBarsOfAnotherLength ? $"{option.Text} (found)" : option.Text)];

    // 5, 7, 10 or 11 beats a bar: 4/4 is then only the fallback.
    private bool HasBarsOfAnotherLength => job.CommonBarBeats >= ShortestOtherBar && job.CommonBarBeats % 3 != 0 && job.CommonBarBeats % 4 != 0;

    /// <summary>The place in <see cref="TimeSignatureNames"/> of the time signature now chosen.</summary>
    public int TimeSignatureIndex => IndexOf(signature);

    /// <summary>The place in <see cref="TimeSignatureNames"/> of the time signature the add-on found.</summary>
    public int FoundTimeSignatureIndex => IndexOf(foundSignature);

    /// <summary>
    /// What is wrong with the bars: a length the list does not offer, bars of different lengths, or bar lines that move after one odd
    /// bar ("" when nothing is, or once the user has chosen a time signature).
    /// </summary>
    public string TimeSignatureNote
    {
        get
        {
            if (hasChosenSignature)
            {
                return "";
            }

            if (HasBarsOfAnotherLength)
            {
                return $"Most bars seem to have {job.CommonBarBeats} beats. ScoreShaper writes a recording in 4/4, 3/4 or 6/8 only, so set the time signature in the Editor.";
            }

            return string.Join(" ", new[] { MixedBarsNote, ShiftedBarsNote }.Where(note => note.Length > 0));
        }
    }

    private string MixedBarsNote
    {
        get
        {
            if (!job.TimeSignatureMixed)
            {
                return "";
            }

            // 4/4 is also the choice when unsure, so it is not always the length most bars have.
            bool isOnlyTheFallback = foundSignature == AudioTimeSignature.FourFour && job.CommonBarBeats != foundSignature.Beats;
            return isOnlyTheFallback
                ? CheckSignatureNote
                : $"The bars are not all alike, so {foundSignature.Text}, the most common, is used for the whole song.";
        }
    }

    private string ShiftedBarsNote
    {
        get
        {
            if (job.BarsShiftSeconds is not double shift)
            {
                return "";
            }

            // The bars as the song now has them: Half and Double change how much one bar holds.
            var timeline = AudioTimeline.Build(JobFor(Tempo, signature), job.Notes.Max(note => note.EndSeconds));
            return $"Around bar {timeline.BarNumberAt(shift)} a bar seems to be shorter or longer than the others. From there the bar lines may be off: give that bar its own time signature in the Editor.";
        }
    }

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
            AudioSong rebuilt = AudioSongBuilder.Build(JobFor(Tempo, AudioTimeSignature.All[index]), kind);
            // The button of the tempo found shows the tempo that song would start with in the new time signature.
            AudioSong foundTempoSong = Tempo == AudioTempo.Found ? rebuilt : AudioSongBuilder.Build(JobFor(AudioTempo.Found, AudioTimeSignature.All[index]), kind);
            foundStartTempo = StartTempoOf(foundTempoSong);
            song = rebuilt;
        }
        catch (InvalidDataException error)
        {
            return error.Message;
        }

        signature = AudioTimeSignature.All[index];
        hasChosenSignature = true;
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

    public string KeyHint => KeyIsChosen
        ? "Chosen by you. You can change it here or in the Editor."
        : Key is not null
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
        return $"fits {string.Join(", ", names.Take(names.Count - 1))} and {names[^1]} equally or almost equally well";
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

    /// <summary>The line under the result that says where <see cref="Leave"/> saves the song, and under which name.</summary>
    /// <param name="songsFolder">The songs folder at this moment.</param>
    public string SaveLineFor(string songsFolder)
    {
        string name = AudioSongSaver.PlannedName(songsFolder, soundFilePath);
        string where = $"Later or {OpenButtonText} saves it in {AudioChoice.SavePlace} as {name}.gp (a number is added when that name is taken).";
        string addIt = $"To play the recording along with it, use Add audio file with start {BackingAudioStore.OffsetText(song.RecordingStartSeconds)}.";
        return HasNothingToCheck
            ? $"{TuningSentence}{where} {addIt}"
            : $"{TuningSentence}{where} It stays out of runs until its {NotesToCheck} {(NotesToCheck == 1 ? "note is" : "notes are")} checked. {addIt}";
    }

    // "" for drums, piano and voice, which have no strings.
    private string TuningSentence
    {
        get
        {
            var track = song.Score.Tracks[0];
            var staff = track.Staves[0];
            return staff.IsStringed
                ? $"Tuning: {Tunings.NameOf(Tunings.LowToHigh(staff), Tunings.IsBass(track))} ({staff.Tuning.Count} strings). "
                : "";
        }
    }

    /// <summary>
    /// Writes the song with the chosen tempo and key, once, in the "From audio" folder. A second call returns the first result and
    /// writes nothing. A failed write is not a write: the next call tries again.
    /// </summary>
    /// <param name="songsFolder">The songs folder at this moment; it can have been changed since the notes were found.</param>
    public AudioSaveResult Leave(string songsFolder)
    {
        if (written is not null)
        {
            return written;
        }

        var result = saver.Save(SongWithKey(), soundFilePath, songsFolder);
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
        var tempoBeats = tempo == AudioTempo.Half ? HalfBeatsFromTheDownbeat(choice.BeatSeconds) : choice.BeatSeconds;
        // Always made from the beats found, never from those of the last choice. With no beats the guessed tempo stays.
        var (split, keepEvery) = tempoBeats.Count < 2 ? (1, 1) : BeatChangeFor(chosenSignature);
        return job with
        {
            BeatSeconds = ChangeBeats(tempoBeats, split, keepEvery),
            TempoBeatsPerMinute = choice.BeatsPerMinute * split / keepEvery,
            TimeSignatureBeats = chosenSignature.Beats,
            TimeSignatureUnit = chosenSignature.Unit,
        };
    }

    // Half must keep the beats on which the bars start: an even number of beats from the first downbeat. With no downbeat the add-on's list stays.
    private IReadOnlyList<double> HalfBeatsFromTheDownbeat(IReadOnlyList<double> addOnHalf)
    {
        if (job.FirstBarStartSeconds is null || job.BeatSeconds.Count == 0)
        {
            return addOnHalf;
        }

        int downbeat = DownbeatIn(job.BeatSeconds);
        return [.. job.BeatSeconds.Where((_, index) => (index - downbeat) % 2 == 0)];
    }

    // The place of the beat nearest the first downbeat; 0 when no downbeat is known.
    private int DownbeatIn(IReadOnlyList<double> beats)
    {
        if (job.FirstBarStartSeconds is not double firstBar)
        {
            return 0;
        }

        return Enumerable.Range(0, beats.Count).MinBy(index => Math.Abs(beats[index] - firstBar));
    }

    // How the beats change when the choice goes between quarter-note and eighth-note beats, so a bar keeps its length:
    // each beat is split into so many, then every so many-th one is kept.
    private (int Split, int KeepEvery) BeatChangeFor(AudioTimeSignature chosenSignature)
    {
        if (chosenSignature.Unit == foundSignature.Unit)
        {
            return (1, 1);
        }

        if (foundSignature == AudioTimeSignature.SixEight)
        {
            return chosenSignature == AudioTimeSignature.ThreeFour ? (1, 2) : (1, 3);
        }

        if (foundSignature == AudioTimeSignature.ThreeFour)
        {
            return (2, 1);
        }

        // 4/4 is also the choice when unsure, so the length most bars had says what one beat is. Six beats are eighth notes already.
        return job.CommonBarBeats switch
        {
            2 or 4 or 8 => (3, 1),
            3 or 9 => (2, 1),
            _ => (1, 1),
        };
    }

    // Splits each beat evenly, then keeps every so many-th one, counted from the first downbeat.
    private IReadOnlyList<double> ChangeBeats(IReadOnlyList<double> beats, int split, int keepEvery)
    {
        if (split == 1 && keepEvery == 1)
        {
            return beats;
        }

        var parts = new List<double>();
        for (int index = 0; index + 1 < beats.Count; index++)
        {
            double length = (beats[index + 1] - beats[index]) / split;
            parts.AddRange(Enumerable.Range(0, split).Select(part => beats[index] + length * part));
        }

        parts.Add(beats[^1]);
        int downbeat = DownbeatIn(parts);
        return [.. parts.Where((_, index) => (index - downbeat) % keepEvery == 0)];
    }
}
