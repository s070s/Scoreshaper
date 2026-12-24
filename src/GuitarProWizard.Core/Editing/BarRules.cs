using AlphaTab.Model;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>A voice of an opened song whose length is not the bar's length (shown with a red mark, never changed).</summary>
public sealed record BarLengthProblem(int TrackIndex, int StaffIndex, int BarIndex, int VoiceIndex, double ActualTicks, double ExpectedTicks)
{
    public bool IsTooLong => ActualTicks > ExpectedTicks;
}

/// <summary>What a bar must be after every edit: not longer than its time signature, every note playable.</summary>
public static class BarRules
{
    // alphaTab counts time in ticks as whole numbers held in doubles; one tick of slack covers rounding in tuplets.
    internal const double TickTolerance = 1;

    /// <summary>Finishes only the given bars again (voice by voice), so beats, durations and links are right after a change.</summary>
    public static void Finish(IEnumerable<Bar> bars)
    {
        var settings = ScoreReader.CreateAlphaTabSettings();
        var barList = bars.ToList();
        foreach (var voice in barList.SelectMany(bar => bar.Voices))
        {
            ChainBeats(voice);
        }

        LinkTies(barList);
        foreach (var voice in barList.SelectMany(bar => bar.Voices))
        {
            voice.Finish(settings);
        }

        // A pickup bar is as long as its notes: when they changed, every later bar starts at another tick.
        var pickup = barList.FirstOrDefault(bar => bar.Index == 0 && bar.MasterBar.IsAnacrusis);
        if (pickup is not null)
        {
            BarLayout.SetStarts(pickup.Staff.Track.Score);
        }
    }

    /// <summary>
    /// Links the beats of the voice to each other in their order, and its first and last beat to the beats of the same voice in the bars
    /// around it. alphaTab walks these links while it finishes a beat (back over the rests before it) and does not set them all again itself,
    /// so the old links of beats a command put in a new order could form a loop that never ends.
    /// </summary>
    private static void ChainBeats(Voice voice)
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

    /// <summary>
    /// Links every tied note of the bars (and of the bar after each, whose first notes may be tied to them) to the note
    /// before it, as alphaTab does when it opens a file. Its own finishing does not link without a file's shared data,
    /// and a copy of a beat (undo) has lost its links. A tie without a note before it is dropped, as alphaTab does.
    /// </summary>
    private static void LinkTies(List<Bar> bars)
    {
        var linked = bars.Concat(bars.Select(bar => bar.NextBar).OfType<Bar>()).Distinct();
        var tied = linked.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(note => note.IsTieDestination);
        foreach (var note in tied)
        {
            var origin = TieOriginOf(note);
            note.IsTieDestination = origin is not null;
            note.TieOrigin = origin;
            if (origin is null)
            {
                continue;
            }

            origin.TieDestination = note;
            note.Fret = origin.Fret;
            note.Octave = origin.Octave;
            note.Tone = origin.Tone;
        }
    }

    /// <summary>The note a tied note continues: on a stringed staff the note on the same string in the beat before, else (a keyboard) the note of the same pitch.</summary>
    private static Note? TieOriginOf(Note note)
    {
        var before = BeatBefore(note.Beat);
        if (before is null)
        {
            return null;
        }

        bool isStringed = note.Beat.Voice.Bar.Staff.IsStringed;
        return isStringed ? before.GetNoteOnString(note.String) : before.Notes.FirstOrDefault(candidate => candidate.RealValue == note.RealValue);
    }

    /// <summary>
    /// The last step of every command's Apply: finish and check the changed bars. A failed check puts the beats of the
    /// snapshot back and returns the refusal sentence.
    /// </summary>
    public static EditResult FinishAndCheck(BeatSnapshot snapshot)
    {
        var bars = snapshot.Bars;
        Finish(bars);
        string problem = Check(bars);
        if (problem.Length == 0)
        {
            return EditResult.Done(snapshot.BarIndexes);
        }

        snapshot.Restore();
        Finish(bars);
        return EditResult.Refused(problem);
    }

    /// <summary>"" when every bar is fine, else one plain sentence about the first problem.</summary>
    public static string Check(IEnumerable<Bar> bars)
    {
        foreach (var bar in bars)
        {
            string problem = CheckLength(bar);
            if (problem.Length == 0)
            {
                problem = CheckNotes(bar);
            }

            if (problem.Length > 0)
            {
                return problem;
            }
        }

        return "";
    }

    /// <summary>The staff's fret count: the song-wide highest fret, less the capo (as Repitcher.FretLimit counts it).</summary>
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

    private static IEnumerable<BarLengthProblem> LengthProblems(Bar bar)
    {
        double expected = bar.MasterBar.CalculateDuration();
        foreach (var voice in bar.Voices.Where(voice => !voice.IsEmpty))
        {
            double actual = voice.CalculateDuration();
            if (Math.Abs(actual - expected) > TickTolerance)
            {
                yield return new BarLengthProblem(
                    (int)bar.Staff.Track.Index, (int)bar.Staff.Index, (int)bar.Index, (int)voice.Index, actual, expected);
            }
        }
    }

    private static string CheckLength(Bar bar)
    {
        bool tooLong = LengthProblems(bar).Any(problem => problem.IsTooLong);
        return tooLong ? $"Bar {bar.Index + 1} is full: shorten a note first." : "";
    }

    private static string CheckNotes(Bar bar)
    {
        var staff = bar.Staff;
        var notes = bar.Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Where(note => !note.IsPercussion);
        foreach (var note in notes)
        {
            string problem = NoteProblem(note, staff);
            if (problem.Length > 0)
            {
                return $"Bar {bar.Index + 1}: {problem}";
            }
        }

        return "";
    }

    private static string NoteProblem(Note note, Staff staff)
    {
        if (!staff.IsStringed)
        {
            return "";
        }

        int stringCount = staff.Tuning.Count;
        if (note.String < 1 || note.String > stringCount)
        {
            return $"this track has no string {note.String}.";
        }

        int highestFret = HighestFret(staff);
        if (note.Fret < 0 || note.Fret > highestFret)
        {
            return $"fret {note.Fret} cannot be played; frets go from 0 to {highestFret}.";
        }

        bool inRange = note.RealValue >= MusicLimits.LowestMidiNumber && note.RealValue <= MusicLimits.HighestMidiNumber;
        return inRange ? "" : $"a note is outside the pitch range {MusicLimits.LowestMidiNumber}-{MusicLimits.HighestMidiNumber}.";
    }
}
