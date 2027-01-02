using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>What the Tuner shows for one pitch: the note it is measured against, the whole distance from it in cents and whether it is in tune (within 5 cents).</summary>
public sealed record TunerReading(string Note, double Cents, bool IsInTune)
{
    /// <summary>Where the needle stands: the distance, stopped at the needle's ends.</summary>
    public double NeedlePlace => Math.Clamp(Cents, -TunerState.NeedleCents, TunerState.NeedleCents);

    /// <summary>The big line: the note, with the number of its string ("E2, string 6"); far off any aim, the note heard.</summary>
    public string Title { get; init; } = Note;

    /// <summary>The line under it: the distance and what to do, in words.</summary>
    public string Words { get; init; } = "";

    /// <summary>What a screen reader says for a note more than half a semitone off; "" when the note and direction say enough.</summary>
    public string FarSentence { get; init; } = "";
}

/// <summary>One string of the track the Tuner was opened for: its note name and sounding pitch (MIDI number).</summary>
public sealed record TunerString(string Name, int Pitch);

/// <summary>
/// The logic of the Tuner window (Tools, Strings and tuning): the strings of the track under the cursor (lowest first, from its tuning, with no capo), the note and cents of a pitch found by
/// <see cref="Audio.TunerPitch"/> against the nearest string (or against the nearest note in Free tuning), and the short sound of a string at A4 = 440 Hz. The window only shows this.
/// </summary>
public sealed class TunerState
{
    /// <summary>A heard value older than this counts as nothing heard: the microphone gives no new one (it sends one every 50 ms).</summary>
    private const long StaleAfterMilliseconds = 500;

    public static bool IsStale(long heardAtMilliseconds, long nowMilliseconds) => nowMilliseconds - heardAtMilliseconds > StaleAfterMilliseconds;

    /// <summary>The pitch of A4; fixed.</summary>
    public const double ReferenceHertz = 440;

    /// <summary>A pitch within this many cents of its note shows green.</summary>
    public const double InTuneCents = 5;

    /// <summary>The needle's end on each side, in cents (half a semitone: farther off is the next note).</summary>
    public const double NeedleCents = 50;

    private const int ReferenceNote = 69;
    private const double CentsPerSemitone = 100;

    // How long the note of a string button is heard (a half note), and a moment for it to die away.
    private static readonly TimeSpan OwnNoteTime = TimeSpan.FromSeconds(1.5);
    private const int ReferenceNoteTicks = 1920;

    private static readonly TimeSpan SteadyTime = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan TimeBetweenSentences = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan OwnVoiceTime = TimeSpan.FromSeconds(1.5);

    private readonly Track? track;
    private string waiting = "";
    private TimeSpan waitingSince;
    private string said = "";
    private TimeSpan? saidAt;
    private TimeSpan? notePlayedAt;
    private bool isFree;

    public TunerState(Track? track)
    {
        this.track = track;
        var staff = track?.Staves[0];
        Strings = staff is { IsStringed: true, Tuning.Count: > 0 }
            ? [.. staff.Tuning.Select(pitch => (int)pitch).Reverse().Select(pitch => new TunerString(NoteNames.ToName(pitch), pitch))]
            : [];
        IsFree = Strings.Count == 0;
    }

    /// <summary>The strings of the track, the lowest first; none for a track without strings (the Tuner is then in Free tuning).</summary>
    public IReadOnlyList<TunerString> Strings { get; }

    /// <summary>True in Free tuning: any note is tuned to, not only the strings.</summary>
    public bool IsFree
    {
        get => isFree;
        set
        {
            isFree = value;
            Aimed = null;
        }
    }

    /// <summary>The string the person is tuning (a click on its button); null lets the Tuner take the nearest one.</summary>
    public TunerString? Aimed { get; private set; }

    /// <summary>Aims at the string; the same string again goes back to the nearest one.</summary>
    public void Aim(TunerString tuned) => Aimed = Aimed == tuned ? null : tuned;

    /// <summary>The note of a string button has started: the microphone hears it too.</summary>
    public void NoteStarted(TimeSpan now) => notePlayedAt = now;

    /// <summary>True while that note is heard, when a reading would be of the loudspeaker.</summary>
    public bool IsOwnNoteSounding(TimeSpan now) => now - notePlayedAt < OwnNoteTime;

    /// <summary>The reading of a pitch in hertz: against the aimed string, else the nearest one, else (Free tuning) the nearest note.</summary>
    public TunerReading Read(double hertz)
    {
        double notes = ReferenceNote + (12 * Math.Log2(hertz / ReferenceHertz));
        var tuned = Aimed ?? (IsFree ? null : Strings.MinBy(candidate => Math.Abs(notes - candidate.Pitch)));
        int target = tuned?.Pitch ?? (int)Math.Round(notes);
        double cents = (notes - target) * CentsPerSemitone;
        var reading = new TunerReading(NoteNames.ToName(target), cents, Math.Abs(cents) <= InTuneCents);
        if (tuned is not null)
        {
            reading = reading with { Title = $"{tuned.Name}, string {StringNumberOf(tuned)}" };
        }

        if (Math.Abs(cents) <= NeedleCents)
        {
            return reading with { Words = NearWords(reading) };
        }

        return Aimed is null ? FarFromAll(reading, (int)Math.Round(notes)) : FarFromAimed(reading);
    }

    // String 1 is the highest; the list starts with the lowest.
    private int StringNumberOf(TunerString tuned) => Strings.Count - Strings.ToList().IndexOf(tuned);

    private static string NearWords(TunerReading reading)
    {
        string direction = reading.Cents < 0 ? "too low, tighten the string" : "too high, loosen the string";
        string cents = reading.Cents.ToString("+0;-0;0", CultureInfo.InvariantCulture);
        string unit = cents is "+1" or "-1" ? "cent" : "cents";
        return $"{cents} {unit}, {(reading.IsInTune ? "in tune" : direction)}";
    }

    private static TunerReading FarFromAimed(TunerReading reading)
    {
        string distance = SemitoneWords(reading.Cents);
        bool isLow = reading.Cents < 0;
        return reading with
        {
            Words = $"{distance} {(isLow ? "too low, tighten" : "too high, loosen")} the string",
            FarSentence = $"{reading.Note}, {distance} {(isLow ? "too low, tighten" : "too high, loosen")}",
        };
    }

    // So far off, the nearest string may well be the wrong one: no advice to turn a peg, only what was heard.
    private static TunerReading FarFromAll(TunerReading reading, int heard)
    {
        string where = reading.Cents < 0 ? "higher" : "lower";
        string words = $"Heard {NoteNames.ToName(heard)}. Nearest string: {reading.Note}, {SemitoneWords(reading.Cents)} {where}. Click the string you are tuning.";
        return reading with { Title = NoteNames.ToName(heard), Words = words, FarSentence = words };
    }

    private static string SemitoneWords(double cents)
    {
        int count = (int)Math.Round(Math.Abs(cents) / CentsPerSemitone, MidpointRounding.AwayFromZero);
        return count == 1 ? "1 semitone" : $"{count} semitones";
    }

    /// <summary>One sentence naming the strings too low to be heard; "" when every string can be.</summary>
    public string UnheardText
    {
        get
        {
            string[] names = [.. Strings.Where(tuned => HertzOf(tuned.Pitch) < Audio.TunerPitch.LowestHertz).Select(tuned => tuned.Name)];
            return names.Length == 0 ? "" : $"The tuner cannot hear strings below {Audio.TunerPitch.LowestHertz} Hz ({string.Join(", ", names)}).";
        }
    }

    /// <summary>
    /// The short sentence a screen reader is to say now, or null. It is said when the note and direction have held for a second and differ from what was said last, and at most every
    /// three seconds. Readings right after a sentence do not count, because the microphone hears the speech too. <paramref name="now"/> only has to run forward.
    /// </summary>
    public string? SentenceToSay(TunerReading reading, TimeSpan now)
    {
        if (now - saidAt < OwnVoiceTime)
        {
            HearNothing();
            return null;
        }

        string sentence = Spoken(reading);
        if (sentence != waiting)
        {
            waiting = sentence;
            waitingSince = now;
        }

        bool isTooSoon = now - saidAt < TimeBetweenSentences;
        if (now - waitingSince < SteadyTime || sentence == said || isTooSoon)
        {
            return null;
        }

        said = sentence;
        saidAt = now;
        return sentence;
    }

    /// <summary>No note is heard: the next one has to hold for a second again.</summary>
    public void HearNothing() => waiting = "";

    private static string Spoken(TunerReading reading)
    {
        if (reading.FarSentence.Length > 0)
        {
            return reading.FarSentence;
        }

        if (reading.IsInTune)
        {
            return $"{reading.Note}, in tune";
        }

        return reading.Cents < 0 ? $"{reading.Note}, too low, tighten" : $"{reading.Note}, too high, loosen";
    }

    /// <summary>The pitch of a MIDI note at A4 = 440 Hz.</summary>
    public static double HertzOf(int pitch) => ReferenceHertz * Math.Pow(2, (pitch - ReferenceNote) / 12.0);

    /// <summary>The short MIDI of one string's note with the sound of the track; null when there is no such string or its pitch is no MIDI key.</summary>
    public byte[]? ReferenceMidi(TunerString tuned) =>
        track is null ? null : EditorPlayback.PreviewRunMidi(track, [tuned.Pitch], ReferenceNoteTicks, ReferenceNoteTicks, TrackLevels.Of(track));
}

/// <summary>The Tuner tool: its id and group, and the window's state for the track under the cursor.</summary>
public static class TunerTool
{
    /// <summary>The id of the tool; the runner shows the window for it instead of a settings dialog.</summary>
    public const string Id = "tuner";

    public const string Group = TuningTool.Group;
    public const string RecordingRuns = "Stop the recording to use the Tuner.";

    /// <summary>The window's state for the track under the cursor.</summary>
    public static TunerState Open(EditorScreen screen) => new(screen.Score.Tracks[screen.Cursor.Track]);
}
