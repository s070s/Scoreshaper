using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Adds harmony notes to the selected beats (<see cref="Harmonize"/>): a diatonic third, fourth, fifth, sixth or octave above or below
/// the note, or the triad or seventh chord built on it in the scale. The note stays where it is and the new notes go on free strings
/// near the hand (on a track without strings they are just written). A beat that is already a chord (more than one note) is left as it is, or with <paramref name="rebuildChords"/> its highest selected
/// note is harmonized and the chord's other notes are taken out. A beat where a new note has no playable string or fret, or a note to take out is
/// tied, is skipped whole and named in the result's message, with the chords that were left; the other beats are changed. A muted hit (dead note) has no
/// pitch: it is never harmonized, and a beat whose selected notes are all muted stays as it is.
/// A note held by a tie gets its harmony note held by a tie too, when the beat before got that harmony note; otherwise the new note is untied.
/// A bent note gets its harmony note with the same bend; a beat whose harmony note would need a bend of another height is skipped and named.
/// </summary>
public sealed class HarmonizeCommand(IReadOnlyList<SelectedItem> items, ScaleChoice scale, HarmonyKind kind, bool above, OutsideDirection outside, bool rebuildChords) : IEditCommand
{
    private const string OnlyMutedHits = "The selected notes are muted hits (x): they have no pitch to harmonize.";

    private BeatSnapshot? snapshot;
    private readonly HashSet<Beat> otherBendBeats = [];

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
        var result = ChordWriting.Write(plan, out var before, beat => CopyBends(beat, sources[beat]));
        snapshot = before;
        return result.Success && sentence.Length > 0 ? result with { Message = sentence } : result;
    }

    public void Undo(Score score)
    {
        snapshot!.Restore();
        BarRules.Finish(snapshot.Bars);
        NoteCommand.RefreshBars(snapshot.Bars);
    }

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
        int left = 0;
        foreach (var (beat, notes) in notesByBeat)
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

            var change = Plan(beat, notes, planned);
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
    private BeatChange? Plan(Beat beat, List<Note> selected, Dictionary<Note, IReadOnlyList<ChordPlace>> planned)
    {
        var staff = beat.Voice.Bar.Staff;
        var source = selected.Where(note => !note.IsDead).OrderByDescending(note => note.RealValue).First();
        var remove = beat.Notes.Where(note => note != source).ToList();
        if (staff.IsPercussion || !remove.All(ChordWriting.IsRemovable))
        {
            return null;
        }

        int sourcePitch = (int)source.RealValue;
        var pitches = Harmonize.Added(sourcePitch, scale, kind, above, outside)
            .Where(pitch => pitch != sourcePitch).Distinct().ToList();
        if (pitches.Any(pitch => pitch < MusicLimits.LowestMidiNumber || pitch > MusicLimits.HighestMidiNumber))
        {
            return null;
        }

        // A harmony note the beat before already has on a string is held by a tie when the source note is held, not struck again.
        var tiedStrings = TiedStrings(source, pitches, planned);
        if (!staff.IsStringed)
        {
            return new BeatChange(beat, remove, [.. pitches.Select(pitch => new ChordPlace(pitch, 0, 0, tiedStrings.ContainsKey(pitch)))], source);
        }

        var freePitches = pitches.Where(pitch => !tiedStrings.ContainsKey(pitch)).ToList();
        var usedStrings = tiedStrings.Values.Append((int)source.String).ToHashSet();
        var strings = StaffPitch.ChooseStrings(staff, freePitches, usedStrings, StaffPitch.HandPositionBefore(beat));
        if (strings.Any(stringNumber => stringNumber is null))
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
                stringNumber = strings[freePitches.IndexOf(pitch)]!.Value;
            }

            places.Add(new ChordPlace(pitch, stringNumber, StaffPitch.FretFor(staff, stringNumber, pitch), isTied));
        }

        return new BeatChange(beat, remove, places, source);
    }

    /// <summary>For a source note that is tied to the note before it: the string of each of these pitches that note got in the beat before (none when that beat was not harmonized).</summary>
    private static Dictionary<int, int> TiedStrings(Note source, List<int> pitches, Dictionary<Note, IReadOnlyList<ChordPlace>> planned)
    {
        var tied = new Dictionary<int, int>();
        if (!source.IsTieDestination || source.TieOrigin is null || !planned.TryGetValue(source.TieOrigin, out var before))
        {
            return tied;
        }

        foreach (var place in before.Where(place => pitches.Contains(place.Pitch) && place.String != source.String))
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
