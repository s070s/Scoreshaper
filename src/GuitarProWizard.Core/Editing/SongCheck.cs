using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Analyzer;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Core.Editing;

/// <summary>The kinds of problem the Song check lists, in the order the list shows them.</summary>
public enum SongCheckKind
{
    BarLength,
    Tuplet,
    HammerOn,
    HighFret,
    OverlappingNotes,
    OutOfRange,
    TwoFretsOnOneString,
    EmptyTrack,

    // The kinds from here on are unusual, not wrong.
    LoudnessJump,
    FarNote,
}

/// <summary>
/// One line of the Song check: what is wrong, and where (track, staff, bar and voice, all counted from 0). <see cref="IsTooLong"/> and
/// <see cref="NotFixedReason"/> belong to a wrong bar length: a bar that is too long is fixed only when its extra length is rests at its end.
/// </summary>
public sealed record SongCheckProblem(
    SongCheckKind Kind, int TrackIndex, int StaffIndex, int BarIndex, int VoiceIndex, string Detail, bool IsTooLong = false, string NotFixedReason = "")
{
    /// <summary>The words of the kind, as the list names it.</summary>
    public string KindName => SongCheck.NameOf(Kind);

    /// <summary>False for a place that is only unusual and can be meant that way.</summary>
    public bool IsWrong => Kind < SongCheckKind.LoudnessJump;

    /// <summary>The beat's place in its voice; -1 for a line about a whole bar or track.</summary>
    public int BeatIndex { get; init; } = -1;

    /// <summary>The beat's number as the status line counts it.</summary>
    public int BeatNumber { get; init; }

    /// <summary>The string of the note at fault (1 = lowest); 0 when the fault is not one note on a string.</summary>
    public int NoteString { get; init; }

    /// <summary>A wrong bar length only: the voice's length and the bar's, in ticks.</summary>
    public double ActualTicks { get; init; }

    public double ExpectedTicks { get; init; }

    /// <summary>True for a wrong bar length that Fix all can change.</summary>
    public bool IsFixable => Kind == SongCheckKind.BarLength && NotFixedReason.Length == 0;
}

/// <summary>
/// The Song check (Check menu): every problem of the opened song in one list that names its kind. It only reads the song. Bar lengths: a voice that does not fill
/// its time signature, except a short first bar (a pickup), a short bar that ends a repeat, and a voice with empty space (<see cref="BarRules.HasEmptySpace"/>),
/// which is valid. The other kinds: a tuplet that is not complete, a hammer-on that does not go to a higher fret of the same string, a fret above the
/// track's highest fret, notes of the same pitch that sound at once in one staff, notes outside the track's range (the red notes), and a track without a note.
/// Places that are only unusual (<see cref="SongProblems"/>) come last.
/// </summary>
public static class SongCheck
{
    /// <summary>The most lines a check list shows; the window says so when there are more.</summary>
    public const int MostLines = 500;

    private const double TickTolerance = BarRules.TickTolerance;

    /// <summary>The words that name a kind in the list.</summary>
    public static string NameOf(SongCheckKind kind) => kind switch
    {
        SongCheckKind.BarLength => "Bar length",
        SongCheckKind.Tuplet => "Tuplet",
        SongCheckKind.HammerOn => "Hammer-on",
        SongCheckKind.HighFret => "Fret too high",
        SongCheckKind.OverlappingNotes => "Overlapping notes",
        SongCheckKind.TwoFretsOnOneString => "Two frets on one string",
        SongCheckKind.EmptyTrack => "Empty track",
        SongCheckKind.LoudnessJump => "Unusual: loudness",
        SongCheckKind.FarNote => "Unusual: far note",
        _ => "Out of range",
    };

    /// <summary>Every problem of every kind, kind by kind, and after them what is only unusual.</summary>
    public static List<SongCheckProblem> Run(Score score) =>
    [
        .. BarLengths(score),
        .. Tuplets(score),
        .. HammerOns(score),
        .. HighFrets(score),
        .. OverlappingNotes(score),
        .. OutOfRange(score),
        .. TwoFretsOnOneString(score),
        .. EmptyTracks(score),
        .. SongProblems.Unusual(NoteTable.Read(score)),
    ];

    /// <summary>The voices that do not fill their bar and are not allowed to (pickup, repeat end, empty space).</summary>
    public static List<SongCheckProblem> BarLengths(Score score)
    {
        var problems = new List<SongCheckProblem>();
        foreach (var voice in VoicesOf(score))
        {
            if (BarLengthOf(voice) is { } problem)
            {
                problems.Add(problem);
            }
        }

        return problems;
    }

    /// <summary>The voice a problem names; null when the song no longer has it.</summary>
    internal static Voice? VoiceOf(Score score, SongCheckProblem problem)
    {
        bool hasTrack = problem.TrackIndex < score.Tracks.Count && problem.StaffIndex < score.Tracks[problem.TrackIndex].Staves.Count;
        var bars = hasTrack ? score.Tracks[problem.TrackIndex].Staves[problem.StaffIndex].Bars : null;
        bool hasVoice = bars is not null && problem.BarIndex < bars.Count && problem.VoiceIndex < bars[problem.BarIndex].Voices.Count;
        return hasVoice ? bars![problem.BarIndex].Voices[problem.VoiceIndex] : null;
    }

    /// <summary>"3.5" (quarter notes) from ticks.</summary>
    internal static string QuarterNotes(double ticks) => (ticks / MeterGrid.QuarterTicks).ToString("0.##", CultureInfo.InvariantCulture);

    private static IEnumerable<Voice> VoicesOf(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices);

    private static SongCheckProblem? BarLengthOf(Voice voice)
    {
        // A voice that is empty from end to end is an unused voice. Empty space inside a used voice keeps its time, so it is counted like a rest.
        if (voice.IsEmpty)
        {
            return null;
        }

        var bar = voice.Bar;
        double expected = BarRules.LengthOf(bar.MasterBar);
        double actual = BarRules.WrittenLength(voice);
        double difference = actual - expected;
        bool isTooLong = difference > TickTolerance;
        bool isTooShort = difference < -TickTolerance;
        // A short first bar is a pickup of its own length; a bar marked as pickup has that length for every track.
        bool isAllowedShort = (bar.Index == 0 && !bar.MasterBar.IsAnacrusis) || bar.MasterBar.IsRepeatEnd;
        if (!isTooLong && (!isTooShort || isAllowedShort))
        {
            return null;
        }

        string detail = $"{QuarterNotes(actual)} of {QuarterNotes(expected)} quarter notes ({(isTooLong ? "too long, shown as +" : "too short, shown as -")})";
        string notFixed = isTooLong && FixBarLengthsCommand.TrailingRestCount(voice, difference) == 0 ? FixBarLengthsCommand.WhyNotFixed(voice) : "";
        return new SongCheckProblem(SongCheckKind.BarLength, (int)bar.Staff.Track.Index, (int)bar.Staff.Index, (int)bar.Index, (int)voice.Index, detail, isTooLong, notFixed)
        {
            ActualTicks = actual,
            ExpectedTicks = expected,
        };
    }

    private static SongCheckProblem At(SongCheckKind kind, Beat beat, string detail, Note? note = null)
    {
        var bar = beat.Voice.Bar;
        return new SongCheckProblem(kind, (int)bar.Staff.Track.Index, (int)bar.Staff.Index, (int)bar.Index, (int)beat.Voice.Index, detail)
        {
            BeatIndex = (int)beat.Index,
            BeatNumber = EditorToolbar.BeatNumber(beat),
            NoteString = note is { IsStringed: true } ? (int)note.String : 0,
        };
    }

    // ----- Tuplets: the beats of each tuplet group must fill it -----

    private static List<SongCheckProblem> Tuplets(Score score)
    {
        var problems = new List<SongCheckProblem>();
        foreach (var group in VoicesOf(score).SelectMany(voice => TupletGroups.Of(voice.Beats.Where(beat => !beat.IsEmpty))))
        {
            // A grace note takes no time of its own, so it is not one of the group's notes.
            var counted = group.Where(beat => beat.GraceType == GraceType.None).ToList();
            if (!TupletGroups.IsComplete(counted))
            {
                problems.Add(At(SongCheckKind.Tuplet, counted[0], TupletDetail(counted)));
            }
        }

        return problems;
    }

    private static string TupletDetail(List<Beat> group)
    {
        string tuplet = Counts.WithArticle($"{group[0].TupletNumerator}:{group[0].TupletDenominator} tuplet");
        return $"{Counts.Of(group.Count, "beat")} of {tuplet} {(group.Count == 1 ? "does" : "do")} not fill it";
    }

    // ----- Hammer-ons -----

    private static List<SongCheckProblem> HammerOns(Score score)
    {
        var problems = new List<SongCheckProblem>();
        foreach (var note in AllNotes(score).Where(note => note.IsHammerPullOrigin && note.Beat.Voice.Bar.Staff.IsStringed))
        {
            if (IsTappedOnAnotherString(note))
            {
                continue;
            }

            // A note held by ties is left only after its last tied piece.
            var nextBeat = LastOfTie(note).Beat.NextBeat;
            var next = nextBeat?.GetNoteOnString(note.String);
            if (next is null)
            {
                problems.Add(At(SongCheckKind.HammerOn, note.Beat, NothingNextDetail(note, nextBeat), note));
            }
            else if (HammerFrets.GoesToSameFret(note, next))
            {
                // A lower fret is a pull-off, which Guitar Pro's H covers too.
                problems.Add(At(SongCheckKind.HammerOn, note.Beat, $"fret {note.Fret} on string {StringOf(note)} goes to the same fret", note));
            }
        }

        return problems;
    }

    /// <summary>
    /// Why the next beat takes no hammer-on. alphaTab looks further than that beat for the note the mark goes to, so there may well be one later.
    /// </summary>
    private static string NothingNextDetail(Note note, Beat? nextBeat)
    {
        string place = $"fret {note.Fret} on string {StringOf(note)}";
        if (note.HammerPullDestination is { } target && target.String == note.String && HammerFrets.GoesToSameFret(note, target))
        {
            return $"{place} goes to the same fret";
        }

        if (nextBeat is null)
        {
            return $"{place} has no note on the same string after it";
        }

        return nextBeat.Notes.Count > 0 ? $"the next note after {place} is on another string" : $"a rest follows {place}";
    }

    /// <summary>In two-hand tapping the left hand may tap the note a hammer-on goes to on another string.</summary>
    private static bool IsTappedOnAnotherString(Note note) =>
        note.HammerPullDestination is { IsLeftHandTapped: true } target && target.String != note.String && target.Beat == note.Beat.NextBeat;

    /// <summary>The string as Guitar Pro counts it: 1 is the highest.</summary>
    private static int StringOf(Note note) => StaffPitch.Label(note.Beat.Voice.Bar.Staff, (int)note.String);

    // ----- Frets above the track's highest fret -----

    private static List<SongCheckProblem> HighFrets(Score score)
    {
        var problems = new List<SongCheckProblem>();
        // Guitar Pro files give strings to pianos and singers too, but only players of plucked instruments have frets.
        var fretted = AllNotes(score).Where(note => note.Beat.Voice.Bar.Staff.IsStringed && InstrumentFamilies.PlaysOnStrings(note.Beat.Voice.Bar.Staff.Track));
        foreach (var note in fretted)
        {
            int highest = BarRules.HighestFret(note.Beat.Voice.Bar.Staff);
            if (note.Fret > highest)
            {
                problems.Add(At(SongCheckKind.HighFret, note.Beat, $"fret {note.Fret} on string {StringOf(note)}; this track's frets go up to {highest}", note));
            }
        }

        return problems;
    }

    // ----- Two frets of one string at the same time, from two voices -----

    private static IEnumerable<SongCheckProblem> TwoFretsOnOneString(Score score) =>
        score.Tracks.SelectMany(track => track.Staves).SelectMany(SharedStrings.Overlaps)
            .Where(pair => pair.Earlier.Fret != pair.Later.Fret)
            .DistinctBy(pair => pair.Later)
            .Select(pair => At(SongCheckKind.TwoFretsOnOneString, pair.Later.Beat,
                $"string {StringOf(pair.Later)} has fret {pair.Earlier.Fret} and fret {pair.Later.Fret} at the same time", pair.Later));

    // ----- Notes of the same pitch that sound at once in one staff -----

    private static List<SongCheckProblem> OverlappingNotes(Score score)
    {
        var problems = new List<SongCheckProblem>();
        foreach (var staff in score.Tracks.SelectMany(track => track.Staves))
        {
            var byPitch = staff.Bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
                .Where(note => !note.IsPercussion && !note.IsTieDestination).GroupBy(note => (int)note.RealValue);
            foreach (var pitchGroup in byPitch)
            {
                // At the same start the grace note comes first: it sounds before the beat it leads into.
                var inTimeOrder = pitchGroup.OrderBy(StartOf).ThenBy(note => note.Beat.GraceType == GraceType.None).ToList();
                problems.AddRange(OverlapsOfPitch(pitchGroup.Key, staff.IsStringed, inTimeOrder));
            }
        }

        return problems;
    }

    private static IEnumerable<SongCheckProblem> OverlapsOfPitch(int pitch, bool hasStrings, List<Note> inTimeOrder)
    {
        double endOfSounding = double.MinValue;
        double lastStart = double.MinValue;
        var struckStrings = new HashSet<int>();
        bool wasGrace = false;
        foreach (var note in inTimeOrder)
        {
            double start = StartOf(note);
            if (start > lastStart + TickTolerance)
            {
                struckStrings.Clear();
            }

            // A grace note stands at the start of its beat but sounds before it, so the two are not struck at once.
            bool isGrace = note.Beat.GraceType != GraceType.None;
            bool startsTogether = start <= lastStart + TickTolerance && isGrace == wasGrace;

            // A unison: two strings struck together can sound the same pitch.
            bool isUnison = hasStrings && struckStrings.Count > 0 && !struckStrings.Contains((int)note.String);
            if (!isUnison && start < endOfSounding - TickTolerance)
            {
                string fault = startsTogether ? "is written twice at the same time" : "starts while the same note is still sounding";
                yield return At(SongCheckKind.OverlappingNotes, note.Beat, $"{KeySpelling.NameWithOctave(pitch, note.Beat.Voice.Bar)} {fault}", note);
            }

            lastStart = start;
            wasGrace = isGrace;
            struckStrings.Add((int)note.String);
            endOfSounding = Math.Max(endOfSounding, EndOf(note));
        }
    }

    // The written places, not alphaTab's playing ones: those start the note after a 9:8 group a few ticks early.
    private static double StartOf(Note note)
    {
        // A grace note takes no time of its own: it stands at the start of the beat it leads into.
        var beat = note.Beat;
        while (beat.GraceType != GraceType.None && beat.NextBeat is { } next)
        {
            beat = next;
        }

        return beat.Voice.Bar.MasterBar.Start + TupletTime.StartInBar(beat);
    }

    /// <summary>Where the note stops sounding: at the end of the last note tied to it.</summary>
    private static double EndOf(Note note)
    {
        var last = LastOfTie(note);
        return StartOf(last) + TupletTime.ExactDuration(last.Beat);
    }

    private static Note LastOfTie(Note note)
    {
        while (note.TieDestination is { } tied)
        {
            note = tied;
        }

        return note;
    }

    // ----- Notes outside the track's range: the red notes -----

    internal static List<SongCheckProblem> OutOfRange(Score score)
    {
        var names = ShownTrackNames.Of(score);
        return [.. TrackRanges.OutsideNotes(score).Select(note => At(SongCheckKind.OutOfRange, note.Beat,
            $"{KeySpelling.NameWithOctave((int)note.RealValue, note.Beat.Voice.Bar)} is outside the range of {names[(int)note.Beat.Voice.Bar.Staff.Track.Index]} ({TrackRanges.Of(note.Beat.Voice.Bar.Staff.Track)!.Words})", note))];
    }

    /// <summary>The tracks without a note in a song that has notes: a new song is no fault.</summary>
    internal static List<SongCheckProblem> EmptyTracks(Score score)
    {
        var empty = score.Tracks.Where(track => !track.Staves.SelectMany(staff => staff.Bars).SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Any(beat => beat.Notes.Count > 0)).ToList();
        return empty.Count == score.Tracks.Count
            ? []
            : [.. empty.Select(track => new SongCheckProblem(SongCheckKind.EmptyTrack, (int)track.Index, 0, 0, 0, "the track has no notes"))];
    }

    private static IEnumerable<Note> AllNotes(Score score) =>
        VoicesOf(score).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Where(note => !note.IsPercussion);
}
