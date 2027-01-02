using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Maps;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Writes a library note pattern into the song, note by note, from the first selected beat, in that beat's track and voice (the paste machinery of
/// <see cref="PasteCommand"/>: the beats it covers are replaced, time the pattern leaves empty becomes rests, bars are added at the end when the song
/// is too short). The pattern is cut at each bar line, so it follows the bars' own lengths; a note that would pass a bar line, or whose length
/// has no single written value, is shortened (a step with a <see cref="StepTuplet"/> is written as that tuplet note instead, and must end inside its bar). A melodic pattern moves into <paramref name="target"/> (null = as saved) degree by degree from the scale it was
/// saved in (<see cref="ScaleRemap"/>); a drum pattern never moves, and needs a drum track that has the sounds. A pattern note that has no playable string
/// and fret is never written: its time stays a rest and the message names it. A drum the kit lacks is left out and named, the other drums of the beat are
/// written; a pattern of which no hit can be written is refused. Undo is the paste's undo.
/// </summary>
public sealed class InsertPatternCommand(LibraryPattern pattern, IReadOnlyList<SelectedItem> items, ScaleChoice? target) : IEditCommand
{
    private const int ShortestPiece = 30;
    private const int MostBarsNamed = 5;

    private PasteCommand? paste;

    /// <summary>The scale of the song map so many ticks after the place the pattern starts at, which wins over the target; null for a tool that does not follow it.</summary>
    internal Func<MapPlace, int, ScaleChoice?>? MapScaleAt { get; init; }

    public string Description => $"Insert pattern {pattern.Name}";

    public EditResult Apply(Score score)
    {
        paste = null;
        if (pattern.Notes is not { } notes)
        {
            return EditResult.Refused("This pattern holds tool settings, not notes.");
        }

        var first = items.Select(item => item.Position).OrderBy(position => position.Track).ThenBy(position => position.Staff).ThenBy(position => position.Bar)
            .ThenBy(position => position.Voice).ThenBy(position => position.Beat).FirstOrDefault();
        var cursor = first is null ? null : Selection.Find(score, first);
        if (first is null || cursor is null)
        {
            return EditResult.Refused("Select the note or rest where the pattern should start.");
        }

        var staff = cursor.Voice.Bar.Staff;
        if (staff.IsPercussion != notes.IsDrum || (!staff.IsPercussion && !staff.IsStringed))
        {
            return EditResult.Refused(notes.IsDrum ? "A drum pattern goes into a drum track." : "A melodic pattern goes into a track with strings.");
        }

        var builder = new PatternBeats(score, cursor, notes, step => MapScaleAt?.Invoke(HarmonySource.PlaceOf(cursor), step.Start) ?? target);
        string problem = builder.Build(out var groups);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        paste = new PasteCommand(ClipboardContent.FromGroups(groups), first);
        var result = paste.Apply(score);
        if (!result.Success)
        {
            paste = null;
            return result;
        }

        string message = builder.Message(first.Bar);
        return message.Length == 0 ? result : result with { Message = $"{paste.WrittenOutMessage} {message}".Trim() };
    }

    public void Undo(Score score) => paste?.Undo(score);

    /// <summary>Cuts a pattern into the beats of each bar it covers and tells what it had to leave out or shorten.</summary>
    private sealed class PatternBeats(Score score, Beat cursor, PatternNotes notes, Func<PatternStep, ScaleChoice?> targetOf)
    {
        private readonly List<int> skippedBars = [];
        private readonly List<string> missingDrums = [];
        private int missingHits;
        private int writtenHits;
        private int shortened;

        public string Build(out List<ClipGroup> groups)
        {
            groups = [];
            var staff = cursor.Voice.Bar.Staff;
            var source = new ClipStaff(staff.IsStringed, staff.IsPercussion, (int)staff.TranspositionPitch, []);
            var steps = EffectiveSteps(staff);
            int from = 0;
            for (int group = 0; from < notes.LengthTicks; group++)
            {
                int capacity = group == 0 ? BarTicks(0) - (int)Math.Round(PianoRoll.TupletTime.StartInBar(cursor)) : BarTicks(group);
                int to = Math.Min(from + Math.Max(capacity, ShortestPiece), notes.LengthTicks);
                string problem = Segment(steps, from, to, group, out var beats);
                if (problem.Length > 0)
                {
                    return problem;
                }

                groups.Add(new ClipGroup(0, (int)staff.Index, (int)cursor.Voice.Index, group, 0, to - from, source, beats));
                from = to;
            }

            // Nothing is written over the bars when the kit can play none of the hits.
            return missingHits > 0 && writtenHits == 0 ? $"The kit has no {MissingNames()}, so nothing was inserted." : "";
        }

        private string MissingNames() => string.Join(", ", missingDrums.Distinct());

        public string Message(int firstBar)
        {
            var sentences = new List<string>();
            if (missingHits > 0)
            {
                sentences.Add($"The kit has no {MissingNames()}: {Counts.Of(missingHits, "hit", "was", "were")} left out.");
            }

            if (skippedBars.Count > 0)
            {
                string bars = string.Join(", ", skippedBars.Distinct().Take(MostBarsNamed).Select(offset => $"bar {firstBar + offset + 1}"));
                sentences.Add($"Left {skippedBars.Count} pattern {(skippedBars.Count == 1 ? "note" : "notes")} out that this track cannot play ({bars}).");
            }

            if (shortened > 0)
            {
                sentences.Add($"Shortened {shortened} {(shortened == 1 ? "note" : "notes")} that did not fit a bar or a written length.");
            }

            return string.Join(" ", sentences);
        }

        private int BarTicks(int offset) => BarRules.LengthOfBarAt(score, (int)cursor.Voice.Bar.Index + offset);

        /// <summary>The steps with the pitches written for this track (null pitches = cannot be played) and a length that stops where the next step starts.</summary>
        private List<(PatternStep Step, int Length, IReadOnlyList<int>? Pitches)> EffectiveSteps(Staff staff)
        {
            var result = new List<(PatternStep, int, IReadOnlyList<int>?)>();
            for (int index = 0; index < notes.Steps.Count; index++)
            {
                var step = notes.Steps[index];
                int length = index + 1 < notes.Steps.Count ? Math.Min(step.Length, notes.Steps[index + 1].Start - step.Start) : step.Length;
                var (written, pitches) = staff.IsPercussion ? Drums(staff, step) : Melodic(staff, step);
                result.Add((written, length, pitches));
            }

            return result;
        }

        /// <summary>The step as this track takes it, with its pitches (null = it cannot be played).</summary>
        private (PatternStep Step, List<int>? Pitches) Melodic(Staff staff, PatternStep step)
        {
            var pitches = Moved(staff, step);
            if (pitches is not null || step.Pitches.Distinct().Count() == step.Pitches.Count)
            {
                return (step, pitches);
            }

            // A track with only one place for a note that is on two strings takes it once.
            var single = step with { Pitches = [.. step.Pitches.Distinct()] };
            return (single, Moved(staff, single));
        }

        private List<int>? Moved(Staff staff, PatternStep step)
        {
            var scale = ScaleCatalog.Find(notes.Scale);
            var target = targetOf(step);
            bool moves = target is { } key && scale is not null && (key.Root != notes.Root || key.Scale.Name != scale.Name);
            var pitches = step.Pitches.Select(pitch => moves ? ScaleRemap.Map(pitch, new ScaleChoice(scale!, notes.Root), target!.Value, OutOfScaleRule.Keep) : pitch).ToList();
            bool inRange = pitches.All(pitch => pitch is >= 0 and <= 127);
            return inRange && HasPlaces(staff, step, pitches) ? pitches : null;
        }

        /// <summary>True when every note finds a string: first the strings the pattern was saved from, then a free one for each of the others.</summary>
        private static bool HasPlaces(Staff staff, PatternStep step, List<int> pitches)
        {
            var own = OwnStrings(staff, step, pitches);
            var others = pitches.Where((pitch, index) => own[index] is null).ToList();
            var taken = own.OfType<int>().ToHashSet();
            return others.Count == 0 || StaffPitch.ChooseStrings(staff, others, taken, 0).All(stringNumber => stringNumber is not null);
        }

        /// <summary>The string each note keeps on this track, null for a note that has none here.</summary>
        private static int?[] OwnStrings(Staff staff, PatternStep step, IReadOnlyList<int> pitches)
        {
            var strings = new int?[pitches.Count];
            var taken = new HashSet<int>();
            for (int index = 0; index < pitches.Count; index++)
            {
                strings[index] = OwnString(staff, step.EntryAt(index), pitches[index], taken);
                taken.UnionWith(strings.OfType<int>());
            }

            return strings;
        }

        /// <summary>A free string with the same open pitch as the note's own that has the fret, the one at the same place first.</summary>
        private static int? OwnString(Staff staff, StepNote? entry, int pitch, HashSet<int> taken)
        {
            if (entry?.OpenPitch is not { } openPitch)
            {
                return null;
            }

            return Enumerable.Range(1, staff.Tuning.Count)
                .Where(number => !taken.Contains(number) && StaffPitch.OpenPitch(staff, number) == openPitch
                    && StaffPitch.FretFits(staff, StaffPitch.FretFor(staff, number, pitch)))
                .OrderBy(number => StaffPitch.Label(staff, number) == entry.StringFromHighest ? 0 : 1)
                .Cast<int?>()
                .FirstOrDefault();
        }

        /// <summary>
        /// The step with the drums the track has, and their places in the track's drum list (an empty list means the sound number itself is the place); null
        /// when the track has none of them. The drums it lacks are counted for the message.
        /// </summary>
        private (PatternStep Step, List<int>? Pitches) Drums(Staff staff, PatternStep step)
        {
            var kept = new List<int>();
            var places = new List<int>();
            foreach (int sound in step.Pitches)
            {
                int place = DrumIndexOf(staff, sound, step.EntryFor(sound)?.Drum);
                if (place < 0)
                {
                    missingDrums.Add(DrumKit.NameOf(sound).ToLowerInvariant());
                    missingHits++;
                    continue;
                }

                kept.Add(sound);
                places.Add(place);
            }

            writtenHits += kept.Count;
            if (kept.Count == step.Pitches.Count)
            {
                return (step, places);
            }

            var fewer = step with { Pitches = kept, Entries = step.Entries?.Where(entry => kept.Contains(entry.Pitch)).ToList() };
            return (fewer, kept.Count == 0 ? null : places);
        }

        /// <summary>The drum with the saved id and number first (a rim shot), else the plain drum of the number.</summary>
        private static int DrumIndexOf(Staff staff, int sound, int? drum)
        {
            int saved = staff.Track.PercussionArticulations.ToList().FindIndex(entry => (int)entry.Id == drum && (int)entry.OutputMidiNumber == sound);
            return saved >= 0 ? saved : DrumKit.IndexOf(staff, sound);
        }

        private string Segment(List<(PatternStep Step, int Length, IReadOnlyList<int>? Pitches)> steps, int from, int to, int group, out List<ClipBeat> beats)
        {
            beats = [];
            int time = from;
            foreach (var (step, length, pitches) in steps.Where(entry => entry.Step.Start >= from && entry.Step.Start < to))
            {
                string problem = AddRests(beats, step.Start - time);
                int fitting = Math.Min(length, to - step.Start);
                var pieces = BeatChunker.RestPieces(step.Tuplet?.WrittenTicks ?? fitting);
                if (problem.Length > 0 || pieces.Count == 0)
                {
                    return problem.Length > 0 ? problem : "A note of the pattern is too short to be written.";
                }

                bool isPlayable = pitches is not null;
                // A drum hit that is left out is counted by its drum, not by its bar.
                skippedBars.AddRange(isPlayable || notes.IsDrum ? [] : [group]);
                shortened += isPlayable && step.Tuplet is null && pieces[0].Ticks < step.Length ? 1 : 0;
                var beat = isPlayable ? NoteBeat(step, pitches!, pieces[0]) : RestBeat(pieces[0]);
                if (step.Tuplet is { } tuplet)
                {
                    beat.Copy.TupletNumerator = tuplet.Numerator;
                    beat.Copy.TupletDenominator = tuplet.Denominator;
                }

                beats.Add(beat);
                time = step.Start + (step.Tuplet is null ? pieces[0].Ticks : fitting);
            }

            return AddRests(beats, to - time);
        }

        private string AddRests(List<ClipBeat> beats, int ticks)
        {
            var pieces = BeatChunker.RestPieces(ticks);
            if (pieces.Sum(piece => piece.Ticks) != ticks)
            {
                return "A rest of the pattern has a length that cannot be written.";
            }

            beats.AddRange(pieces.Select(RestBeat));
            return "";
        }

        private ClipBeat RestBeat((int Ticks, Duration Duration, int Dots) piece) =>
            new(new Beat { Duration = piece.Duration, Dots = piece.Dots, Dynamics = cursor.Dynamics }, []);

        private ClipBeat NoteBeat(PatternStep step, IReadOnlyList<int> pitches, (int Ticks, Duration Duration, int Dots) piece)
        {
            var loudness = step.Loudness ?? cursor.Dynamics;
            var beat = new Beat { Duration = piece.Duration, Dots = piece.Dots, Dynamics = loudness };
            var staff = cursor.Voice.Bar.Staff;
            var own = staff.IsPercussion ? new int?[pitches.Count] : OwnStrings(staff, step, pitches);
            // The notes with a string of their own go first, so the paste gives no other note that string.
            var order = Enumerable.Range(0, pitches.Count).OrderBy(index => own[index] is null ? 1 : 0).ToList();
            var placeholders = new Queue<int>(Enumerable.Range(1, pitches.Count * 2).Where(number => !own.Contains(number)));
            foreach (int index in order)
            {
                var note = staff.IsPercussion ? new Note { PercussionArticulation = pitches[index] } : NewStringNote(staff, own[index], pitches[index], placeholders);
                note.Dynamics = loudness;
                beat.AddNote(note);
                // The pitches written here are in the order of the step's own pitches, which the marks are found by.
                var entry = step.EntryAt(index);
                GiveMarks(note, entry);
                if ((entry is null ? step.Velocity : entry.Velocity) is { } velocity)
                {
                    NotePerformances.Set(note, new NotePerformance(Velocity: velocity));
                }
            }

            return new ClipBeat(beat, [.. order.Select(index => pitches[index])]);
        }

        /// <summary>A note with its own string and fret, which the paste keeps; without one the paste chooses the place.</summary>
        private static Note NewStringNote(Staff staff, int? ownString, int pitch, Queue<int> placeholders) =>
            ownString is { } number
                ? new Note { String = number, Fret = StaffPitch.FretFor(staff, number, pitch) }
                : new Note { String = placeholders.Dequeue(), Fret = 0 };

        private static void GiveMarks(Note note, StepNote? entry)
        {
            if (entry is null)
            {
                return;
            }

            note.IsGhost = entry.Ghost;
            note.Accentuated = entry.Accent;
            note.IsDead = entry.Muted;
            note.IsPalmMute = entry.PalmMute;
            note.IsLetRing = entry.LetRing;
            note.IsStaccato = entry.Staccato;
        }
    }
}
