using AlphaTab.Model;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Adds harmony notes to the selected beats (<see cref="Harmonize"/>): a diatonic third, fourth, fifth, sixth or octave above or below
/// the note, or the triad or seventh chord built on it in the scale. The new notes go on free strings near the hand (on a track without strings
/// they are just written). When one hand cannot hold the chord so, other strings are searched; then the note itself may go to another string too,
/// with the same pitch, unless it is tied or has a harmonic, bend, slide or hammer-on. A beat that is already a chord (more than one note) is left as it is, or with <paramref name="rebuildChords"/> its highest selected
/// note is harmonized and the chord's other notes are taken out. A beat where a new note has no playable string or fret, or a note to take out is
/// tied, is skipped whole and named in the result's message, with the chords that were left; the other beats are changed. A muted hit (dead note) has no
/// pitch: it is never harmonized, and a beat whose selected notes are all muted stays as it is.
/// A note held by a tie gets its harmony note held by a tie too, when the beat before got that harmony note; otherwise the new note is untied.
/// A bent note gets its harmony note with the same bend; a beat whose harmony note would need a bend of another height is skipped and named.
/// </summary>
public sealed class HarmonizeCommand(IReadOnlyList<SelectedItem> items, NoteScales scales, HarmonyKind kind, bool above, OutsideDirection outside, bool rebuildChords) : IEditCommand
{
    /// <summary>A chord over more frets than this is not reached: the note itself changes its string, or the bar is named.</summary>
    private const int WidestStretch = 5;

    private const string OnlyMutedHits = "The selected notes are muted hits (x): they have no pitch to harmonize.";

    private BeatSnapshot? snapshot;
    private List<(Note Note, Note? TieDestination)> tieOrigins = [];
    private readonly HashSet<Beat> otherBendBeats = [];
    private readonly SortedSet<int> wideBars = [];

    /// <summary>The strings of the new notes (in the order of their pitches) and of the harmonized note, and the frets the chord spans.</summary>
    private sealed record HandShape(int Stretch, int SourceString, IReadOnlyList<int> Strings);

    public string Description => "Harmonize";

    public EditResult Apply(Score score)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        if (AreAllMuted(notesByBeat))
        {
            return EditResult.Refused(OnlyMutedHits);
        }

        var (plan, skipped, left) = PlanBeats(notesByBeat);
        string sentence = Sentence(skipped, left);
        if (plan.Count == 0)
        {
            return EditResult.Refused(sentence.Length > 0 ? sentence : "No harmony note is new: the selected notes have them already.");
        }

        var sources = plan.ToDictionary(change => change.Beat, change => change.SoundFrom!);
        // A new note can be tied to a note of a beat that is not written, which the snapshot does not hold.
        tieOrigins = [.. plan.Select(change => change.SoundFrom!.TieOrigin).OfType<Note>().SelectMany(origin => origin.Beat.Notes)
            .Select(note => (note, (Note?)note.TieDestination))];
        var result = ChordWriting.Write(plan, out var before, beat => CopyBends(beat, sources[beat]));
        snapshot = before;
        if (!result.Success)
        {
            RestoreTieOrigins();
        }

        string message = string.Join(" ", new[] { sentence, ShapeSentences(plan) }.Where(part => part.Length > 0));
        return result.Success && message.Length > 0 ? result with { Message = message } : result;
    }

    public void Undo(Score score)
    {
        snapshot!.Restore();
        RestoreTieOrigins();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

    private void RestoreTieOrigins() => tieOrigins.ForEach(entry => entry.Note.TieDestination = entry.TieDestination);

    /// <summary>What a run would do, without changing the song: the beats that get the harmony, the chords left and the sentence about skipped beats.</summary>
    internal (string Problem, int Beats, int Left, string Skipped) Preview(Score score)
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(score, items, notesByBeat);
        if (problem.Length > 0 || AreAllMuted(notesByBeat))
        {
            return (problem.Length > 0 ? problem : OnlyMutedHits, 0, 0, "");
        }

        var (plan, skipped, left) = PlanBeats(notesByBeat);
        return ("", plan.Count, left, Sentence(skipped, 0));
    }

    private (List<BeatChange> Plan, List<Beat> Skipped, int Left) PlanBeats(Dictionary<Beat, List<Note>> notesByBeat)
    {
        var plan = new List<BeatChange>();
        var planned = new Dictionary<Note, IReadOnlyList<ChordPlace>>(ReferenceEqualityComparer.Instance);
        var skipped = new List<Beat>();
        otherBendBeats.Clear();
        wideBars.Clear();
        int left = 0;
        // In the order of the music, not of the clicks: a held harmony note needs the plan of the beat before it.
        var inOrder = notesByBeat.OrderBy(entry => entry.Key.Voice.Bar.Staff.Track.Index).ThenBy(entry => entry.Key.Voice.Bar.Staff.Index)
            .ThenBy(entry => entry.Key.Voice.Bar.Index).ThenBy(entry => entry.Key.Voice.Index).ThenBy(entry => entry.Key.Index);
        foreach (var (beat, notes) in inOrder)
        {
            if (notes.All(note => note.IsDead))
            {
                continue;
            }

            if (beat.Notes.Count > 1 && !rebuildChords)
            {
                left++;
                continue;
            }

            var change = Plan(beat, notes, planned, plan);
            if (change is null)
            {
                skipped.Add(beat);
            }
            else if (change.Add.Count > 0)
            {
                plan.Add(change);
                planned[change.SoundFrom!] = change.Add;
            }
        }

        return (plan, skipped, left);
    }

    /// <summary>Whether this harmony note would need a bend of another height than the note it is built on, anywhere along that note's tie.</summary>
    private bool NeedsOtherBend(Note source, int pitch)
    {
        int sourcePitch = (int)source.RealValue;
        var scale = scales.Of(source);
        int interval = Harmonize.Added(sourcePitch, scale, kind, above, outside).ToList().IndexOf(pitch);
        var rule = new ScaleBendRule(
            reached => Harmonize.Added(reached, scale, kind, above, outside)[interval],
            reached => scale.Scale.Contains(scale.Root, reached));
        return SkipRules.TieOf(source).Any(part => NewBend.Of(part, pitch, rule) is not null);
    }

    /// <summary>The added notes get the source note's bend (its exact curve comes with the sound).</summary>
    private static void CopyBends(Beat beat, Note source)
    {
        if (!BendSlideExclusion.HasGuitarProBend(source))
        {
            return;
        }

        foreach (var added in beat.Notes.Where(note => note != source))
        {
            added.BendType = source.BendType;
            added.BendStyle = source.BendStyle;
            foreach (var point in source.BendPoints!)
            {
                added.AddBendPoint(new BendPoint(point.Offset, point.Value));
            }
        }
    }

    private static bool AreAllMuted(Dictionary<Beat, List<Note>> notesByBeat) => notesByBeat.Values.All(notes => notes.All(note => note.IsDead));

    /// <summary>What the beat gets, or null when it cannot take it (a drum hit, a tied note to take out, a new note with no place).</summary>
    private BeatChange? Plan(Beat beat, List<Note> selected, Dictionary<Note, IReadOnlyList<ChordPlace>> planned, List<BeatChange> plan)
    {
        var staff = beat.Voice.Bar.Staff;
        var source = selected.Where(note => !note.IsDead).OrderByDescending(note => note.RealValue).First();
        var remove = beat.Notes.Where(note => note != source).ToList();
        if (staff.IsPercussion || !remove.All(ChordWriting.IsRemovable))
        {
            return null;
        }

        int sourcePitch = (int)source.RealValue;
        var pitches = Harmonize.Added(sourcePitch, scales.Of(source), kind, above, outside)
            .Where(pitch => pitch != sourcePitch).Distinct().ToList();
        if (pitches.Any(pitch => pitch < MusicLimits.LowestMidiNumber || pitch > MusicLimits.HighestMidiNumber))
        {
            return null;
        }

        // A harmony note the beat before already has on a string is held by a tie when the source note is held, not struck again.
        var tiedStrings = TiedStrings(source, pitches, planned, plan);
        if (!staff.IsStringed)
        {
            return new BeatChange(beat, remove, [.. pitches.Select(pitch => new ChordPlace(pitch, 0, 0, tiedStrings.ContainsKey(pitch)))], source);
        }

        var freePitches = pitches.Where(pitch => !tiedStrings.ContainsKey(pitch)).ToList();
        var shape = ChooseShape(beat, source, freePitches, tiedStrings);
        if (shape is null)
        {
            return null;
        }

        if (pitches.Any(pitch => NeedsOtherBend(source, pitch)))
        {
            otherBendBeats.Add(beat);
            return null;
        }

        var places = new List<ChordPlace>();
        foreach (int pitch in pitches)
        {
            bool isTied = tiedStrings.TryGetValue(pitch, out int stringNumber);
            if (!isTied)
            {
                stringNumber = shape.Strings[freePitches.IndexOf(pitch)];
            }

            places.Add(new ChordPlace(pitch, stringNumber, StaffPitch.FretFor(staff, stringNumber, pitch), isTied));
        }

        if (shape.Stretch > WidestStretch)
        {
            wideBars.Add((int)beat.Voice.Bar.Index + 1);
        }

        var movesTo = shape.SourceString == (int)source.String
            ? null
            : new ChordPlace(sourcePitch, shape.SourceString, StaffPitch.FretFor(staff, shape.SourceString, sourcePitch));
        return new BeatChange(beat, remove, places, source, movesTo);
    }

    /// <summary>
    /// The strings near the hand when one hand can hold them; else the narrowest ones, with the harmonized note on its string; else, for a plain note,
    /// the narrowest ones with that note free too. Null when a new note has no string.
    /// </summary>
    private static HandShape? ChooseShape(Beat beat, Note source, List<int> freePitches, Dictionary<int, int> tiedStrings)
    {
        var staff = beat.Voice.Bar.Staff;
        var tiedFrets = tiedStrings.Select(tied => StaffPitch.FretFor(staff, tied.Value, tied.Key)).ToList();
        var heldFrets = tiedFrets.Append((int)source.Fret).ToList();
        var usedStrings = tiedStrings.Values.Append((int)source.String).ToHashSet();
        var near = StaffPitch.ChooseStrings(staff, freePitches, usedStrings, StaffPitch.HandPositionBefore(beat));
        HandShape? kept = null;
        if (near.All(number => number is not null))
        {
            var numbers = near.Select(number => number!.Value).ToList();
            var frets = numbers.Select((number, index) => StaffPitch.FretFor(staff, number, freePitches[index]));
            kept = new HandShape(ChordSearch.StretchOf(heldFrets.Concat(frets)), (int)source.String, numbers);
        }

        if (kept is { Stretch: <= ChordSearch.HandStretch })
        {
            return kept;
        }

        var narrower = Narrowest(staff, freePitches, usedStrings, heldFrets, null);
        if (narrower is not null && (kept is null || narrower.Value.Stretch < kept.Stretch))
        {
            kept = new HandShape(narrower.Value.Stretch, (int)source.String, narrower.Value.Strings);
        }

        // A pitch without any string beside the note skips the beat: only a chord that is too wide frees the note.
        if (kept is null || kept.Stretch <= WidestStretch || !MayChangeString(source))
        {
            return kept;
        }

        var freed = Narrowest(staff, [(int)source.RealValue, .. freePitches], tiedStrings.Values.ToHashSet(), tiedFrets, source);
        bool isBetter = freed is not null && freed.Value.Stretch < kept.Stretch;
        return isBetter ? new HandShape(freed!.Value.Stretch, freed.Value.Strings[0], freed.Value.Strings[1..]) : kept;
    }

    /// <summary>
    /// A free string for each pitch with the smallest stretch, then the lowest frets; null when one has none. With <paramref name="source"/> the first
    /// pitch is that note's own, which keeps its string when another is no better.
    /// </summary>
    private static (int Stretch, int[] Strings)? Narrowest(Staff staff, List<int> pitches, HashSet<int> usedStrings, List<int> heldFrets, Note? source)
    {
        bool Fits(int index, int number)
        {
            int fret = StaffPitch.FretFor(staff, number, pitches[index]);
            return StaffPitch.FretFits(staff, fret) && (index > 0 || source is null || StaffPitch.TrillFits(source, staff, fret));
        }

        var choices = pitches.Select((_, index) => Enumerable.Range(1, staff.Tuning.Count)
            .Where(number => !usedStrings.Contains(number) && Fits(index, number)).ToList()).ToList();
        var taken = new HashSet<int>();
        var best = ChordSearch.Best(choices, (_, number) => taken.Add(number), (_, number) => taken.Remove(number), strings =>
        {
            var frets = heldFrets.Concat(strings.Select((number, index) => StaffPitch.FretFor(staff, number, pitches[index]))).ToList();
            int moved = source is null ? 0 : Math.Abs(strings[0] - (int)source.String);
            return (Stretch: ChordSearch.StretchOf(frets), Highest: frets.DefaultIfEmpty(0).Max(), Sum: frets.Sum(), Moved: moved);
        });
        return best is { } found ? (found.Cost.Stretch, found.Chosen) : null;
    }

    /// <summary>A tie, a harmonic, a bend, a slide and a hammer-on belong to the string the note is on.</summary>
    private static bool MayChangeString(Note note) =>
        !TieRelease.IsTied(note) && StaffPitch.IsPlain(note) && !note.HasBend && note.SlideInType == SlideInType.None
        && note.SlideOutType == SlideOutType.None && note.SlideOrigin is null && !note.IsHammerPullOrigin && note.HammerPullOrigin is null;

    /// <summary>What the player should know about the strings: how many notes changed theirs, and the bars no hand reaches.</summary>
    private string ShapeSentences(List<BeatChange> plan)
    {
        var sentences = new List<string>();
        int moved = plan.Count(change => change.SoundFromMovesTo is not null);
        if (moved > 0)
        {
            sentences.Add($"{moved} {(moved == 1 ? "note" : "notes")} went to another string so that one hand can reach the chord.");
        }

        if (wideBars.Count > 0)
        {
            sentences.Add($"One hand cannot reach the chord in {(wideBars.Count == 1 ? "bar" : "bars")} {string.Join(", ", wideBars)}.");
        }

        return string.Join(" ", sentences);
    }

    /// <summary>
    /// For a source note that is tied to the note before it: the string of each of these pitches that stands in the beat before, as a note that is there
    /// already and stays, or as one this run adds.
    /// </summary>
    private static Dictionary<int, int> TiedStrings(Note source, List<int> pitches, Dictionary<Note, IReadOnlyList<ChordPlace>> planned, List<BeatChange> plan)
    {
        var tied = new Dictionary<int, int>();
        if (!source.IsTieDestination || source.TieOrigin is not { } origin)
        {
            return tied;
        }

        var takenOut = plan.Where(change => change.Beat == origin.Beat).SelectMany(change => change.Remove).ToHashSet();
        var staying = origin.Beat.Notes.Where(note => note != origin && !takenOut.Contains(note) && note.String != source.String);
        foreach (var note in staying.Where(note => pitches.Contains((int)note.RealValue)))
        {
            tied[(int)note.RealValue] = (int)note.String;
        }

        var added = planned.GetValueOrDefault(origin) ?? [];
        foreach (var place in added.Where(place => pitches.Contains(place.Pitch) && place.String != source.String))
        {
            tied[place.Pitch] = place.String;
        }

        return tied;
    }

    /// <summary>The skipped beats and the left chords in plain words ("" when there are none).</summary>
    private string Sentence(List<Beat> skipped, int left)
    {
        var sentences = new List<string>();
        if (skipped.Count > 0)
        {
            var report = new SkipReport();
            skipped.ForEach(beat => report.Add(beat, otherBendBeats.Contains(beat) ? SkipReason.HarmonyNeedsOtherBend : SkipRules.PitchReasonFor(beat, needsStrings: false)));
            sentences.Add(report.Sentence());
        }

        if (left > 0)
        {
            sentences.Add($"Left {left} {(left == 1 ? "beat" : "beats")} that {(left == 1 ? "is" : "are")} already {(left == 1 ? "a chord" : "chords")}.");
        }

        return string.Join(" ", sentences);
    }
}
