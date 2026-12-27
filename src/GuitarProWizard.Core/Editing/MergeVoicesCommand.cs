using AlphaTab.Model;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Merge voices into chords (Voice menu, on the selected bars): each note beat of voice 2, 3 or 4 that starts and ends together with a beat of voice 1 joins it as
/// a chord, and a rest or empty space of the same time gives way; the voice it left holds a rest there. The text, chord name, lyrics and techniques of the joined
/// beat go along (<see cref="JoinedBeatMarks"/>). A voice 1 the bar does not use first gets the rhythm of the other voice. A beat that does not match in time and
/// length (a longer note stays as it is), is tied, slurred into the next note, has a note on a string voice 1 uses at that time or a text or mark that differs from
/// voice 1's stays in its voice, and the result's message names the bars. The notes keep their frets, so every note sounds at the same time as before. Refused,
/// with nothing changed: nothing selected, no voice 2 to 4 with notes, nothing that can join. Undo puts every beat back as it was.
/// </summary>
public sealed class MergeVoicesCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
    private const int MostNamed = 8;

    private BeatSnapshot? snapshot;
    private List<Bar> bars = [];
    private List<(Voice Voice, List<Beat> Beats)> unusedVoices = [];

    public string Description => "Merge voices into chords";

    public EditResult Apply(Score score)
    {
        snapshot = null;
        bars = [];
        unusedVoices = [];
        string problem = FindBars(score);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        var voiceBeats = bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Where(beat => beat.Notes.Count > 0 || beat.Voice.Index == 0).ToList();
        snapshot = BeatSnapshot.Take(voiceBeats);
        var ids = new IdSource(score);
        var notJoined = new List<int>();
        var tookLoudness = new List<int>();
        int joined = 0;
        var wholeRestBars = bars.Where(bar => bar.Voices[0].Beats.Any(beat => beat.IsFullBarRest && !beat.IsEmpty)).ToList();
        foreach (var bar in bars.Where(bar => bar.Voices.Count > 1))
        {
            joined += JoinBar(bar, ids, notJoined, tookLoudness);
        }

        if (joined == 0)
        {
            snapshot = null;
            return EditResult.Refused(NothingJoined(notJoined));
        }

        AddVoiceCommand.Finish(bars);
        // Only where a whole-bar rest took notes: another odd bar was so before and is no reason to refuse.
        string barProblem = BarRules.Check(wholeRestBars, snapshot.PickupTicks, snapshot.Faults);
        if (barProblem.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(barProblem);
        }

        var result = EditResult.Done([.. bars.Select(bar => (int)bar.Index)]);
        var sentences = new[] { notJoined.Count > 0 ? Warning(notJoined) : "", LoudnessSentence(tookLoudness) };
        return result with { Message = string.Join(" ", sentences.Where(sentence => sentence.Length > 0)) };
    }

    public void Undo(Score score)
    {
        snapshot?.Restore();
        unusedVoices.ForEach(entry => VoiceSlots.Place(entry.Voice, entry.Beats));
        AddVoiceCommand.Finish(bars);
    }

    /// <summary>The bars (each once) the selection touches, in song order; "" or the sentence when nothing usable is selected.</summary>
    private string FindBars(Score score)
    {
        if (items.Count == 0)
        {
            return "Select the bars whose voices are merged.";
        }

        if (BarChoice.Find(score, items) is not { } found)
        {
            return "A selected bar is no longer in the song.";
        }

        bars = found;
        bool hasOtherVoice = bars.Any(bar => bar.Voices.Skip(1).Any(voice => voice.Beats.Any(beat => beat.Notes.Count > 0)));
        return hasOtherVoice ? "" : "The selected bars have no voice 2, 3 or 4 with notes, so there is nothing to merge.";
    }

    /// <summary>Joins what can join in one bar into voice 1; the number of beats joined, and the bar number once for each beat that stays.</summary>
    private int JoinBar(Bar bar, IdSource ids, List<int> notJoined, List<int> tookLoudness)
    {
        var first = bar.Voices[0];
        var model = bar.Voices.Skip(1).FirstOrDefault(voice => voice.Beats.Any(beat => beat.Notes.Count > 0));
        if (model is null || !BarRebuild.IsUnused(first))
        {
            return JoinVoices(bar, ids, notJoined, tookLoudness);
        }

        var standIn = VoiceSlots.Beats(first);
        GiveRhythm(first, model, ids);
        int joined = JoinVoices(bar, ids, notJoined, tookLoudness);
        if (joined == 0)
        {
            VoiceSlots.Place(first, standIn);
        }
        else
        {
            unusedVoices.Add((first, standIn));
        }

        return joined;
    }

    /// <summary>One rest for each beat of the other voice, so its notes find partners; one rest for the whole bar would not join four quarters.</summary>
    private static void GiveRhythm(Voice unused, Voice model, IdSource ids)
    {
        var rests = model.Beats.Where(beat => beat.GraceType == GraceType.None).Select(beat => RestLike(beat, ids)).ToList();
        rests[0].Text = unused.Beats[0].Text;
        BarRebuild.CarrySounds(unused.Beats[0], rests[0]);
        VoiceSlots.Place(unused, rests);
        rests.ForEach(rest => rest.UpdateDurations());
    }

    private static int JoinVoices(Bar bar, IdSource ids, List<int> notJoined, List<int> tookLoudness)
    {
        int joined = 0;
        var first = bar.Voices[0];
        foreach (var voice in bar.Voices.Skip(1))
        {
            // Read before the loop: a rest put into the voice has no length until the bar is finished, so the beats behind it would seem to move.
            var spans = voice.Beats.Select(VoiceSlots.Span).ToList();
            for (int index = 0; index < voice.Beats.Count; index++)
            {
                var beat = voice.Beats[index];
                if (beat.Notes.Count == 0)
                {
                    continue;
                }

                var partner = first.Beats.FirstOrDefault(candidate => CanJoin(beat, spans[index], candidate));
                if (partner is null)
                {
                    notJoined.Add((int)bar.Index + 1);
                    continue;
                }

                JoinedBeatMarks.Give(beat, partner);
                JoinLoudness(beat, partner, tookLoudness);
                NoteCommand.MoveNotes(beat, partner);
                var rest = RestLike(beat, ids);
                // A sound change happens at its time, so it stays there.
                BarRebuild.CarrySounds(beat, rest);
                voice.Beats[index] = rest;
                joined++;
            }
        }

        return joined;
    }

    /// <summary>
    /// The loudness belongs to the beat: a partner without notes takes the one of the joined beat. A partner with notes keeps its own, and each joined
    /// note that plays by it (no exact velocity) is counted with its bar.
    /// </summary>
    private static void JoinLoudness(Beat beat, Beat partner, List<int> tookLoudness)
    {
        if (partner.Notes.Count == 0)
        {
            partner.Dynamics = beat.Dynamics;
            return;
        }

        if (partner.Dynamics != beat.Dynamics)
        {
            int notes = beat.Notes.Count(note => NotePerformances.Get(note)?.Velocity is null);
            tookLoudness.AddRange(Enumerable.Repeat((int)beat.Voice.Bar.Index + 1, notes));
        }
    }

    private static string LoudnessSentence(List<int> tookLoudness)
    {
        if (tookLoudness.Count == 0)
        {
            return "";
        }

        string notes = tookLoudness.Count == 1 ? "1 note" : $"{tookLoudness.Count} notes";
        return $"{notes} took the loudness of voice 1: {Bars(tookLoudness)}.";
    }

    /// <summary>
    /// The beat joins the partner when they start and end together, no grace note is in it, no note of it is tied, slurred or slid into another note, no string
    /// is used twice and the two have no different text or mark.
    /// </summary>
    private static bool CanJoin(Beat beat, (int Start, int End) span, Beat partner)
    {
        // A grace note before the beat would stay behind in its voice, in front of a rest.
        // A dead slap is heard and has no notes: notes on its beat would silence it.
        if (partner.DeadSlapped || GraceNotesBefore.BeatsBefore(beat).Any() || beat.GraceType != GraceType.None || partner.GraceType != GraceType.None || beat.Notes.Any(IsLinked) || JoinedBeatMarks.Differ(beat, partner))
        {
            return false;
        }

        var (start, end) = span;
        var (partnerStart, partnerEnd) = VoiceSlots.Span(partner);
        bool sameTime = Math.Abs(start - partnerStart) <= 1 && Math.Abs(end - partnerEnd) <= 1;
        return sameTime && !beat.Notes.Any(note => partner.Notes.Any(other => SameSpot(note, other)));
    }

    /// <summary>A note that is tied, hammered or pulled, or slid into or out of another note must stay beside it.</summary>
    private static bool IsLinked(Note note) =>
        note.TieOrigin is not null || note.TieDestination is not null || note.IsTieDestination || note.HammerPullOrigin is not null || note.HammerPullDestination is not null
        || note.SlideTarget is not null || note.SlideOrigin is not null;

    /// <summary>The same string (a stringed staff) or the same sound (any other): a chord cannot hold both.</summary>
    private static bool SameSpot(Note note, Note other) =>
        note.IsStringed ? note.String == other.String : (int)note.RealValue == (int)other.RealValue;

    /// <summary>A rest of the same length (and tuplet) as the beat, for the place the notes left.</summary>
    private static Beat RestLike(Beat beat, IdSource ids) => new()
    {
        Voice = beat.Voice,
        Index = beat.Index,
        Duration = beat.Duration,
        Dots = beat.Dots,
        TupletNumerator = beat.TupletNumerator,
        TupletDenominator = beat.TupletDenominator,
        Id = ids.TakeBeatId(),
        Dynamics = beat.Dynamics,
    };

    private static string NothingJoined(List<int> notJoined) =>
        $"No note of voice 2, 3 or 4 starts and ends with a beat of voice 1 (without a tie, the same string or a different text or mark): {Bars(notJoined)}. Nothing was merged.";

    private static string Warning(List<int> notJoined) => notJoined.Count == 1
        ? $"1 beat could not be joined and stays in its voice: {Bars(notJoined)}."
        : $"{notJoined.Count} beats could not be joined and stay in their voices: {Bars(notJoined)}.";

    /// <summary>"bars 1, 3, 4" for up to eight bars; more are written as ranges, at most eight of them, then "and 12 more" bars.</summary>
    private static string Bars(List<int> notJoined)
    {
        var numbers = notJoined.Distinct().Order().ToList();
        if (numbers.Count <= MostNamed)
        {
            return $"bar{(numbers.Count == 1 ? "" : "s")} {string.Join(", ", numbers)}";
        }

        var barIndexes = numbers.Select(number => number - 1).ToList();
        var rangeStarts = Enumerable.Range(0, barIndexes.Count).Where(index => index == 0 || barIndexes[index] != barIndexes[index - 1] + 1).ToList();
        int namedCount = rangeStarts.Count > MostNamed ? rangeStarts[MostNamed] : barIndexes.Count;
        string more = namedCount < barIndexes.Count ? $" and {barIndexes.Count - namedCount} more" : "";
        return BarRanges.Describe(barIndexes.GetRange(0, namedCount)) + more;
    }
}
