using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>A voice of an opened song whose length is not the bar's length (shown with a red mark, never changed).</summary>
public sealed record BarLengthProblem(int TrackIndex, int StaffIndex, int BarIndex, int VoiceIndex, double ActualTicks, double ExpectedTicks)
{
    public bool IsTooLong => ActualTicks > ExpectedTicks;
}

/// <summary>
/// How odd bars were before a change: an opened song can hold a voice that is too long or a fret that is too high, and a command may leave that
/// as it was. <see cref="BeatSnapshot.Take"/> keeps one for its bars; a command that calls <see cref="BarRules.Check"/> takes its own before the change.
/// </summary>
public sealed class BarFaults
{
    private readonly Dictionary<Voice, double> excess = [];
    private readonly Dictionary<Staff, (double Lowest, double Highest)> frets = [];
    private readonly HashSet<(double NoteId, double Fret)> unplayable = [];

    private BarFaults()
    {
    }

    internal static BarFaults Of(IEnumerable<Bar> bars)
    {
        var faults = new BarFaults();
        foreach (var bar in bars.Distinct())
        {
            double length = BarRules.LengthOf(bar.MasterBar);
            foreach (var voice in bar.Voices)
            {
                faults.Allow(voice, BarRules.WrittenLength(voice) - length);
            }

            if (bar.Staff.IsStringed && !bar.Staff.IsPercussion)
            {
                faults.Remember(bar);
            }
        }

        return faults;
    }

    /// <summary>How many ticks the voice was too long; 0 for a voice that was not, and for a new one.</summary>
    internal double ExcessOf(Voice voice) => excess.GetValueOrDefault(voice);

    /// <summary>The voice may be so many ticks longer than its bar: it now holds the music of a voice that was.</summary>
    internal void Allow(Voice voice, double ticks) => excess[voice] = Math.Max(ticks, 0);

    /// <summary>The voices of <paramref name="target"/> now hold the music of the voices of <paramref name="source"/>, also what was too long there.</summary>
    internal void TakeOver(Bar source, Bar target)
    {
        for (int index = 0; index < Math.Min(source.Voices.Count, target.Voices.Count); index++)
        {
            Allow(target.Voices[index], ExcessOf(source.Voices[index]));
        }

        if (frets.TryGetValue(source.Staff, out var range))
        {
            Widen(target.Staff, range.Lowest, range.Highest);
        }
    }

    /// <summary>The frets of notes that are copied into the staff are allowed there too.</summary>
    internal void AllowFrets(Staff staff, IEnumerable<Note> notes)
    {
        foreach (var note in notes)
        {
            Widen(staff, note.Fret, note.Fret);
        }
    }

    /// <summary>This very note had this fret, which cannot be played, before the change.</summary>
    internal bool HadNote(Note note) => unplayable.Contains((note.Id, note.Fret));

    /// <summary>The staff had a fret this high (or this low) before the change; for commands that copy notes and choose no fret.</summary>
    internal bool HadFretLike(Staff staff, double fret) =>
        frets.TryGetValue(staff, out var range) && fret >= range.Lowest && fret <= range.Highest;

    private void Remember(Bar bar)
    {
        var notes = bar.Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();
        AllowFrets(bar.Staff, notes);
        foreach (var note in notes.Where(note => note.Fret < 0 || note.Fret > BarRules.HighestFret(bar.Staff)))
        {
            unplayable.Add((note.Id, note.Fret));
        }
    }

    private void Widen(Staff staff, double lowest, double highest)
    {
        var range = frets.GetValueOrDefault(staff, (Lowest: lowest, Highest: highest));
        frets[staff] = (Math.Min(range.Lowest, lowest), Math.Max(range.Highest, highest));
    }
}

/// <summary>What a bar must be after every edit: not longer than its time signature, every note playable (or no worse than before, <see cref="BarFaults"/>).</summary>
public static class BarRules
{
    // alphaTab counts time in ticks as whole numbers held in doubles; one tick of slack covers rounding in tuplets.
    internal const double TickTolerance = 1;

    /// <summary>Finishes only the given bars again (voice by voice), so beats, durations and links are right after a change.</summary>
    /// <returns>The bars in which a held note got another fret or pitch from the note it is held from; they are drawn again.</returns>
    public static IReadOnlyList<Bar> Finish(IEnumerable<Bar> bars)
    {
        var settings = ScoreReader.CreateAlphaTabSettings();
        var barList = bars.ToList();
        var voices = barList.SelectMany(bar => bar.Voices).ToList();
        foreach (var voice in voices)
        {
            ChainBeats(voice);
        }

        var retied = LinkTies(barList);
        NoteLinks.DropStale(barList);
        var curves = KeptBendCurves.Of(voices);
        // Finishing only ever adds these marks to a beat, so they start off and come from the notes alone.
        LetRingAndPalmMute.TakeOffBeats(voices);
        foreach (var voice in voices)
        {
            voice.Finish(settings);
        }

        curves.PutBack();
        LetRingAndPalmMute.SetOnRests(voices);
        NoteLinks.RedrawArcs(barList, settings);
        SetPlayLengthsAtBarEnds(voices);

        // A pickup bar is as long as its notes: when they changed, every later bar starts at another tick.
        var pickup = barList.FirstOrDefault(bar => bar.Index == 0 && bar.MasterBar.IsAnacrusis);
        if (pickup is not null)
        {
            BarLayout.SetStarts(pickup.Staff.Track.Score);
        }

        return retied;
    }

    /// <summary>
    /// alphaTab's finishing of whole bars, for the bars' own flags (empty, filled voices), with the same care as <see cref="Finish"/> for bend
    /// curves and for the play lengths before a grace note.
    /// </summary>
    internal static void FinishWholeBars(IReadOnlyList<Bar> bars, AlphaTab.Settings settings)
    {
        var voices = bars.SelectMany(bar => bar.Voices).ToList();
        var curves = KeptBendCurves.Of(voices);
        foreach (var bar in bars)
        {
            bar.Finish(settings);
        }

        curves.PutBack();
        // alphaTab's finishing gives a rest the line of the beat before it, also where the notes after the rest do not have it.
        LetRingAndPalmMute.SetOnRests(voices);
        SetPlayLengthsAtBarEnds(voices);
    }

    /// <summary>For a command that writes a new bend curve: alphaTab names its shape here, as finishing the bars leaves a curve as it is.</summary>
    internal static void ShapeCurve(Note note) => note.Finish(ScoreReader.CreateAlphaTabSettings());

    /// <summary>
    /// A grace note takes its time from a beat beside it, and each finishing of its bar takes it again, also from the last beat of the bar before. So the
    /// last beats of the finished bars and of the bars before them get their play lengths set anew, never shortened step by step.
    /// </summary>
    private static void SetPlayLengthsAtBarEnds(IReadOnlyList<Voice> voices)
    {
        var lastBeats = voices.SelectMany(voice => new[] { voice, SameVoice(voice.Bar.PreviousBar, voice) })
            .Select(voice => voice?.Beats.LastOrDefault()).OfType<Beat>().Distinct();
        foreach (var last in lastBeats)
        {
            last.UpdateDurations();
            last.PlaybackDuration -= GraceTimeTakenFrom(last);
        }
    }

    /// <summary>The time the grace notes before the beat that open the next bar, and those on the beat right before this one, take from it.</summary>
    private static double GraceTimeTakenFrom(Beat last)
    {
        if (last.GraceType != GraceType.None)
        {
            return 0;
        }

        var next = SameVoice(last.Voice.Bar.NextBar, last.Voice)?.Beats ?? [];
        var opening = next.TakeWhile(beat => beat.GraceType != GraceType.None).ToList();
        var own = last.Voice.Beats.Take((int)last.Index).Reverse().TakeWhile(beat => beat.GraceType != GraceType.None).Reverse().ToList();
        double before = opening.FirstOrDefault()?.GraceType == GraceType.BeforeBeat ? opening.Sum(beat => beat.PlaybackDuration) : 0;
        double onBeat = own.FirstOrDefault()?.GraceType == GraceType.OnBeat ? own.Sum(beat => beat.PlaybackDuration) : 0;
        return before + onBeat;
    }

    private static Voice? SameVoice(Bar? bar, Voice voice) => bar is not null && voice.Index < bar.Voices.Count ? bar.Voices[(int)voice.Index] : null;

    /// <summary>
    /// Links the beats of the voice to each other in their order, and its first and last beat to the beats of the same voice in the bars
    /// around it. alphaTab walks these links while it finishes a beat (back over the rests before it) and does not set them all again itself,
    /// so the old links of beats a command put in a new order could form a loop that never ends.
    /// </summary>
    internal static void ChainBeats(Voice voice)
    {
        var beats = voice.Beats;
        if (beats.Count == 0)
        {
            return;
        }

        for (int index = 0; index < beats.Count; index++)
        {
            beats[index].PreviousBeat = index > 0 ? beats[index - 1] : null;
            beats[index].NextBeat = index < beats.Count - 1 ? beats[index + 1] : null;
        }

        if (LastBeatBefore(voice) is { } before)
        {
            beats[0].PreviousBeat = before;
            before.NextBeat = beats[0];
        }

        if (FirstBeatAfter(voice) is { } after)
        {
            beats[^1].NextBeat = after;
            after.PreviousBeat = beats[^1];
        }
    }

    private static Beat? LastBeatBefore(Voice voice)
    {
        var barBefore = voice.Bar.PreviousBar;
        bool hasVoice = barBefore is not null && voice.Index < barBefore.Voices.Count;
        return hasVoice ? barBefore!.Voices[(int)voice.Index].Beats.LastOrDefault() : null;
    }

    private static Beat? FirstBeatAfter(Voice voice)
    {
        var barAfter = voice.Bar.NextBar;
        bool hasVoice = barAfter is not null && voice.Index < barAfter.Voices.Count;
        return hasVoice ? barAfter!.Voices[(int)voice.Index].Beats.FirstOrDefault() : null;
    }

    /// <summary>The beat before in the same voice, in the bar before when this is the first beat (alphaTab links this only when it finishes).</summary>
    internal static Beat? BeatBefore(Beat beat)
    {
        if (beat.Index > 0)
        {
            return beat.Voice.Beats[(int)beat.Index - 1];
        }

        var barBefore = beat.Voice.Bar.PreviousBar;
        bool hasVoice = barBefore is not null && beat.Voice.Index < barBefore.Voices.Count;
        return hasVoice ? barBefore!.Voices[(int)beat.Voice.Index].Beats.LastOrDefault() : null;
    }

    /// <summary>The beat after in the same voice, in the bar after when this is the last beat.</summary>
    internal static Beat? BeatAfter(Beat beat) =>
        beat.Index < beat.Voice.Beats.Count - 1 ? beat.Voice.Beats[(int)beat.Index + 1] : FirstBeatAfter(beat.Voice);

    /// <summary>
    /// Links every tied note of the bars (and of the bars after each that a tie can reach, whose notes may be tied to them) to the note
    /// before it, as alphaTab does when it opens a file. Its own finishing does not link without a file's shared data,
    /// and a copy of a beat (undo) has lost its links. A tie without a note before it is dropped, as alphaTab does. The link to the bend that a held note
    /// goes on from follows its tie (<see cref="LinkBend"/>).
    /// </summary>
    private static List<Bar> LinkTies(List<Bar> bars)
    {
        var retied = new HashSet<Bar>();
        var linked = bars.SelectMany(bar => bar.Staff.Bars.Skip((int)bar.Index).Take(NoteLinks.ReachInBars + 1)).Distinct();
        var notes = linked.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).ToList();
        foreach (var note in notes.Where(note => note.IsTieDestination))
        {
            var origin = TieOriginOf(note);
            // A start that loses its note must not still point at it: it would sound on to that note's end.
            if (note.TieOrigin is { } oldOrigin && oldOrigin != origin && oldOrigin.TieDestination == note)
            {
                oldOrigin.TieDestination = null;
            }

            note.IsTieDestination = origin is not null;
            note.TieOrigin = origin;
            if (origin is null)
            {
                continue;
            }

            origin.TieDestination = note;
            if (TakePlaceOf(origin, note))
            {
                retied.Add(note.Beat.Voice.Bar);
                FollowTie(note, retied);
            }
        }

        // A tie that was just made or linked again also holds on the harmonic and the x of its first note.
        foreach (var note in notes.Where(note => note.IsTieDestination))
        {
            if (HeldNoteFixer.HandOn(MusicReader.TieStart(note), note))
            {
                retied.Add(note.Beat.Voice.Bar);
            }
        }

        notes.ForEach(LinkBend);
        return [.. retied];
    }

    /// <summary>A held note can go on far past the bars that are linked again: every later part gets the new place too.</summary>
    private static void FollowTie(Note note, HashSet<Bar> retied)
    {
        for (var next = note.TieDestination; next is { IsTieDestination: true } && next.TieOrigin == note; next = next.TieDestination)
        {
            if (!TakePlaceOf(note, next))
            {
                return;
            }

            retied.Add(next.Beat.Voice.Bar);
            note = next;
        }
    }

    /// <summary>Gives a held note the fret and pitch of the note it is held from; true when that changed something.</summary>
    private static bool TakePlaceOf(Note origin, Note held)
    {
        bool isOtherPlace = held.Fret != origin.Fret || held.Octave != origin.Octave || held.Tone != origin.Tone;
        held.Fret = origin.Fret;
        held.Octave = origin.Octave;
        held.Tone = origin.Tone;
        return isOtherPlace;
    }

    /// <summary>
    /// A held note goes on from the bend of the note it is held from, and any other note from none. A link left from before the edit would draw the note at
    /// the height of a bend it no longer belongs to, and alphaTab fails on it once that bend is taken off.
    /// </summary>
    private static void LinkBend(Note note)
    {
        if (note.IsTieDestination && note.TieOrigin is { HasBend: true } bent)
        {
            note.BendOrigin = bent;
            return;
        }

        note.BendOrigin = null;
        note.IsContinuedBend = false;
    }

    /// <summary>The note a tied note continues: the one in the beat before, or the one further back that it is held from already.</summary>
    private static Note? TieOriginOf(Note note)
    {
        var before = BeatBefore(note.Beat);
        return (before is null ? null : NoteContinuedIn(before, note)) ?? FarTieStartOf(note) ?? OpenedDrumTieStartOf(note);
    }

    /// <summary>On a stringed staff the note on the same string, else (a keyboard) the note of the same pitch.</summary>
    private static Note? NoteContinuedIn(Beat beat, Note note)
    {
        // A guitar note without a string is found by its pitch, as a keyboard's.
        bool isStringed = note.Beat.Voice.Bar.Staff.IsStringed && (note.IsStringed || !note.IsPiano);
        return isStringed ? beat.GetNoteOnString(note.String) : beat.Notes.FirstOrDefault(candidate => candidate.RealValue == note.RealValue);
    }

    /// <summary>
    /// An opened song can hold a note over rests, from up to three bars back. The note stays held from there while that note is still the last one on its
    /// line and the command put nothing new right after it and no new bar between (a beat that was never finished has no play length).
    /// </summary>
    private static Note? FarTieStartOf(Note note)
    {
        if (note.TieOrigin is not { } start)
        {
            return null;
        }

        double earliestBar = note.Beat.Voice.Bar.Index - NoteLinks.ReachInBars;
        for (var beat = BeatBefore(note.Beat); beat is not null && beat.Voice.Bar.Index >= earliestBar; beat = BeatBefore(beat))
        {
            if (NoteContinuedIn(beat, note) is { } found)
            {
                return found == start && BeatAfter(beat)!.PlaybackDuration > 0 ? start : null;
            }

            if (beat.Index == 0 && beat.PlaybackDuration == 0)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// The start a held drum hit had in the opened song, where no rule finds it (<see cref="OpenedDrumTies"/>): kept while it still stands before the hit,
    /// within the same reach, and the command put nothing new right after it and no new bar between.
    /// </summary>
    private static Note? OpenedDrumTieStartOf(Note note)
    {
        if (OpenedDrumTies.StartOf(note) is not { } start)
        {
            return null;
        }

        double earliestBar = note.Beat.Voice.Bar.Index - NoteLinks.ReachInBars;
        for (var beat = BeatBefore(note.Beat); beat is not null && beat.Voice.Bar.Index >= earliestBar; beat = BeatBefore(beat))
        {
            if (beat == start.Beat)
            {
                return beat.Notes.Contains(start) && BeatAfter(beat)!.PlaybackDuration > 0 ? start : null;
            }

            if (beat.Index == 0 && beat.PlaybackDuration == 0)
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>
    /// The last step of every command's Apply: finish and check the changed bars. A failed check puts the beats of the
    /// snapshot back and returns the refusal sentence.
    /// </summary>
    public static EditResult FinishAndCheck(BeatSnapshot snapshot) => FinishAndCheck(snapshot, null);

    /// <summary>The same for a command that placed notes by its own fret limit: a fret up to <paramref name="highestFret"/> passes.</summary>
    internal static EditResult FinishAndCheck(BeatSnapshot snapshot, int? highestFret)
    {
        var bars = snapshot.Bars;
        var retied = Finish(bars);
        // A command that ends here keeps its notes, so only the very notes that were unplayable before are let through.
        string problem = FirstProblem(bars, snapshot.PickupTicks, snapshot.Faults, keepsNotes: true, highestFret);
        if (problem.Length == 0)
        {
            return EditResult.Done([.. snapshot.BarIndexes.Concat(retied.Select(bar => (int)bar.Index)).Distinct().Order()]);
        }

        snapshot.Restore();
        Finish(bars);
        return EditResult.Refused(problem);
    }

    /// <summary>
    /// "" when every bar is fine, else one plain sentence about the first problem. <paramref name="pickupTicks"/> is the length the pickup bar had before the change:
    /// a pickup is as long as its notes, so without it a longer note would make the bar longer instead of being too much for it.
    /// With <paramref name="before"/> a voice may stay as long as it was, and a fret may be as high as the highest the staff had.
    /// </summary>
    public static string Check(IEnumerable<Bar> bars, double? pickupTicks = null, BarFaults? before = null) =>
        FirstProblem(bars, pickupTicks, before, keepsNotes: false, highestFret: null);

    private static string FirstProblem(IEnumerable<Bar> bars, double? pickupTicks, BarFaults? before, bool keepsNotes, int? highestFret)
    {
        foreach (var bar in bars)
        {
            string problem = CheckLength(bar, pickupTicks, before);
            if (problem.Length == 0)
            {
                problem = CheckNotes(bar, before, keepsNotes, highestFret);
            }

            if (problem.Length > 0)
            {
                return problem;
            }
        }

        return "";
    }

    /// <summary>
    /// The highest fret a newly written note may use: the song-wide highest fret, less the capo. Unlike Repitcher.FretLimit it does not rise with the
    /// frets in use; a note that was higher before the change is let through by <see cref="BarFaults"/>.
    /// </summary>
    internal static int HighestFret(Staff staff) => MusicLimits.HighestFret - (int)staff.Capo;

    /// <summary>
    /// True when a voice of the bar keeps empty space (an empty beat left by Delete on a rest) between or after its other beats. A voice that is empty
    /// from end to end (an unused voice 2 to 4) is no empty space.
    /// </summary>
    public static bool HasEmptySpace(Bar bar) =>
        bar.Voices.Any(voice => voice.Beats.Any(beat => beat.IsEmpty) && voice.Beats.Any(beat => !beat.IsEmpty));

    /// <summary>Every voice of the song that is shorter or longer than its bar. For opened songs: reports only.</summary>
    public static List<BarLengthProblem> FindLengthProblems(Score score)
    {
        var problems = new List<BarLengthProblem>();
        foreach (var track in score.Tracks)
        {
            foreach (var staff in track.Staves)
            {
                problems.AddRange(staff.Bars.SelectMany(bar => LengthProblems(bar)));
            }
        }

        return problems;
    }

    /// <summary>
    /// The written length of a beat. A grace note has none: alphaTab plays it in the time of the beats around it, so their played lengths do not tell how full
    /// a bar is. A tuplet beat counts exactly (alphaTab cuts it to whole ticks).
    /// </summary>
    internal static double WrittenLength(Beat beat) => beat.GraceType == GraceType.None ? TupletTime.ExactDuration(beat) : 0;

    /// <summary>The written length of a voice; 0 for an unused voice.</summary>
    internal static double WrittenLength(Voice voice) => voice.IsEmpty ? 0 : voice.Beats.Sum(WrittenLength);

    /// <summary>The length the voices of the bar must have: the time signature's, or for a pickup bar that of the longest voice of any track.</summary>
    internal static double LengthOf(MasterBar masterBar)
    {
        if (!masterBar.IsAnacrusis)
        {
            return masterBar.CalculateDuration();
        }

        int index = (int)masterBar.Index;
        var staves = masterBar.Score.Tracks.SelectMany(track => track.Staves).Where(staff => index < staff.Bars.Count);
        // Rounded to whole ticks: the exact parts of a septuplet add up to a hair under their sum, which a cast would cut to a tick less.
        return Math.Round(staves.SelectMany(staff => staff.Bars[index].Voices).Select(voice => WrittenLength(voice)).DefaultIfEmpty(0).Max());
    }

    /// <summary>The length of the pickup bar as it is now; null when the song has none.</summary>
    internal static double? PickupLength(Score score) =>
        score.MasterBars.Count > 0 && score.MasterBars[0].IsAnacrusis ? LengthOf(score.MasterBars[0]) : null;

    /// <summary>The length of bar <paramref name="index"/> in ticks; a bar still to be added after the last one gets the last one's time signature, also after a pickup.</summary>
    internal static int LengthOfBarAt(Score score, int index) => index < score.MasterBars.Count
        ? (int)LengthOf(score.MasterBars[index])
        : (int)score.MasterBars[^1].CalculateDuration(respectAnacrusis: false);

    private static IEnumerable<BarLengthProblem> LengthProblems(Bar bar, double? pickupTicks = null)
    {
        double expected = bar.Index == 0 && pickupTicks > 0 ? pickupTicks.Value : LengthOf(bar.MasterBar);
        foreach (var voice in bar.Voices.Where(voice => !voice.IsEmpty))
        {
            double actual = WrittenLength(voice);
            if (Math.Abs(actual - expected) > TickTolerance)
            {
                yield return new BarLengthProblem(
                    (int)bar.Staff.Track.Index, (int)bar.Staff.Index, (int)bar.Index, (int)voice.Index, actual, expected);
            }
        }
    }

    private static string CheckLength(Bar bar, double? pickupTicks, BarFaults? before)
    {
        bool tooLong = LengthProblems(bar, pickupTicks).Any(problem =>
            problem.ActualTicks - problem.ExpectedTicks - (before?.ExcessOf(bar.Voices[problem.VoiceIndex]) ?? 0) > TickTolerance);
        return tooLong ? $"Bar {bar.Index + 1} is full: shorten a note first." : "";
    }

    private static string CheckNotes(Bar bar, BarFaults? before, bool keepsNotes, int? highestFret)
    {
        var staff = bar.Staff;
        var notes = bar.Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Where(note => !note.IsPercussion);
        foreach (var note in notes)
        {
            bool wasSo = before is not null && (keepsNotes ? before.HadNote(note) : before.HadFretLike(staff, note.Fret));
            string problem = NoteProblem(note, staff, wasSo, highestFret ?? HighestFret(staff));
            if (problem.Length > 0)
            {
                return $"Bar {bar.Index + 1}: {problem}";
            }
        }

        return "";
    }

    private static string NoteProblem(Note note, Staff staff, bool fretWasSo, int highestFret)
    {
        // A note that fits on no string has a name and octave only, and is left as it is.
        if (!staff.IsStringed || (!note.IsStringed && note.IsPiano))
        {
            return "";
        }

        int stringCount = staff.Tuning.Count;
        if (note.String < 1 || note.String > stringCount)
        {
            return $"this track has no string {note.String}.";
        }

        if (!fretWasSo && (note.Fret < 0 || note.Fret > highestFret))
        {
            return $"fret {note.Fret} cannot be played; frets go from 0 to {highestFret}.";
        }

        bool inRange = note.RealValue >= MusicLimits.LowestMidiNumber && note.RealValue <= MusicLimits.HighestMidiNumber;
        return inRange ? "" : $"a note is outside the pitch range {MusicLimits.LowestMidiNumber}-{MusicLimits.HighestMidiNumber}.";
    }
}
