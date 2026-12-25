using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Merge voices into chords (Edit menu, on the selected bars): each note beat of voice 2, 3 or 4 that starts and ends together with a beat of voice 1 joins it as
/// a chord, and a rest or empty space of the same time gives way; the voice it left holds a rest there. The text, chord name, lyrics and techniques of the joined
/// beat go along (<see cref="JoinedBeatMarks"/>). A voice 1 the bar does not use first gets the rhythm of the other voice. A beat that does not match in time and
/// length (a longer note stays as it is), is tied, slurred into the next note, has a note on a string voice 1 uses at that time or a text or mark that differs from
/// voice 1's stays in its voice, and the result's message names the bars. The notes keep their frets, so every note sounds at the same time as before. Refused,
/// with nothing changed: nothing selected, no voice 2 to 4 with notes, nothing that can join. Undo puts every beat back as it was.
/// </summary>
public sealed class MergeVoicesCommand(IReadOnlyList<SelectedItem> items) : IEditCommand
{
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
        int joined = 0;
        foreach (var bar in bars.Where(bar => bar.Voices.Count > 1))
        {
            joined += JoinBar(bar, ids, notJoined);
        }

        if (joined == 0)
        {
            snapshot = null;
            return EditResult.Refused(NothingJoined(notJoined));
        }

        AddVoiceCommand.Finish(bars);
        var result = EditResult.Done([.. bars.Select(bar => (int)bar.Index)]);
        return notJoined.Count == 0 ? result : result with { Message = Warning(notJoined) };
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

        var places = items.Select(item => (item.Position.Track, item.Position.Staff, item.Position.Bar)).Distinct();
        foreach (var (track, staff, bar) in places)
        {
            if (track >= score.Tracks.Count || staff >= score.Tracks[track].Staves.Count || bar >= score.Tracks[track].Staves[staff].Bars.Count)
            {
                return "A selected bar is no longer in the song.";
            }

            bars.Add(score.Tracks[track].Staves[staff].Bars[bar]);
        }

        bars = [.. bars.OrderBy(bar => bar.Staff.Track.Index).ThenBy(bar => bar.Staff.Index).ThenBy(bar => bar.Index)];
        bool hasOtherVoice = bars.Any(bar => bar.Voices.Skip(1).Any(voice => voice.Beats.Any(beat => beat.Notes.Count > 0)));
        return hasOtherVoice ? "" : "The selected bars have no voice 2, 3 or 4 with notes, so there is nothing to merge.";
    }

    /// <summary>Joins what can join in one bar into voice 1; the number of beats joined, and the bar number once for each beat that stays.</summary>
    private int JoinBar(Bar bar, IdSource ids, List<int> notJoined)
    {
        var first = bar.Voices[0];
        var model = bar.Voices.Skip(1).FirstOrDefault(voice => voice.Beats.Any(beat => beat.Notes.Count > 0));
        if (model is null || !BarRebuild.IsUnused(first))
        {
            return JoinVoices(bar, ids, notJoined);
        }

        var standIn = VoiceSlots.Beats(first);
        GiveRhythm(first, model, ids);
        int joined = JoinVoices(bar, ids, notJoined);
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

    private static int JoinVoices(Bar bar, IdSource ids, List<int> notJoined)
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
    /// The beat joins the partner when they start and end together, no grace note is in it, no note of it is tied, slurred or slid into another note, no string
    /// is used twice and the two have no different text or mark.
    /// </summary>
    private static bool CanJoin(Beat beat, (int Start, int End) span, Beat partner)
    {
        if (beat.GraceType != GraceType.None || partner.GraceType != GraceType.None || beat.Notes.Any(IsLinked) || JoinedBeatMarks.Differ(beat, partner))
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

    private static string Bars(List<int> notJoined)
    {
        var numbers = notJoined.Distinct().Order().ToList();
        return $"bar{(numbers.Count == 1 ? "" : "s")} {string.Join(", ", numbers)}";
    }
}
