using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Writes a library note pattern into the song, note by note, from the first selected beat, in that beat's track and voice (the paste machinery of
/// <see cref="PasteCommand"/>: the beats it covers are replaced, time the pattern leaves empty becomes rests, bars are added at the end when the song
/// is too short). The pattern is cut at each bar line, so it follows the bars' own lengths; a note that would pass a bar line, or whose length
/// has no single written value, is shortened (a step with a <see cref="StepTuplet"/> is written as that tuplet note instead, and must end inside its bar). A melodic pattern moves into <paramref name="target"/> (null = as saved) degree by degree from the scale it was
/// saved in (<see cref="ScaleRemap"/>); a drum pattern never moves, and needs a drum track that has the sounds. A pattern note that has no playable string
/// and fret (or no such drum sound) is never written: its time stays a rest and the message names it. Undo is the paste's undo.
/// </summary>
public sealed class InsertPatternCommand(LibraryPattern pattern, IReadOnlyList<SelectedItem> items, ScaleChoice? target) : IEditCommand
{
    private const int ShortestPiece = 30;
    private const int MostBarsNamed = 5;

    private PasteCommand? paste;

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

        var builder = new PatternBeats(score, cursor, notes, target);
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
    private sealed class PatternBeats(Score score, Beat cursor, PatternNotes notes, ScaleChoice? target)
    {
        private readonly List<int> skippedBars = [];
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

            return "";
        }

        public string Message(int firstBar)
        {
            var sentences = new List<string>();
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
                var pitches = staff.IsPercussion ? DrumArticulations(staff, step) : Moved(staff, step);
                result.Add((step, length, pitches));
            }

            return result;
        }

        private List<int>? Moved(Staff staff, PatternStep step)
        {
            var scale = ScaleCatalog.Find(notes.Scale);
            bool moves = target is { } key && scale is not null && (key.Root != notes.Root || key.Scale.Name != scale.Name);
            var pitches = step.Pitches.Select(pitch => moves ? ScaleRemap.Map(pitch, new ScaleChoice(scale!, notes.Root), target!.Value, OutOfScaleRule.Keep) : pitch).ToList();
            bool inRange = pitches.All(pitch => pitch is >= 0 and <= 127);
            return inRange && StaffPitch.ChooseStrings(staff, pitches, new HashSet<int>(), 0).All(stringNumber => stringNumber is not null) ? pitches : null;
        }

        /// <summary>The drum track's list index of each drum sound of the step, or null when the track has no such sound. An empty list means the sound number itself is the index.</summary>
        private static List<int>? DrumArticulations(Staff staff, PatternStep step)
        {
            var indexes = new List<int>();
            foreach (int sound in step.Pitches)
            {
                int index = DrumIndexOf(staff, sound, step.EntryFor(sound)?.Drum);
                if (index < 0)
                {
                    return null;
                }

                indexes.Add(index);
            }

            return indexes;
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
                skippedBars.AddRange(isPlayable ? [] : [group]);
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
            for (int index = 0; index < pitches.Count; index++)
            {
                var note = cursor.Voice.Bar.Staff.IsPercussion ? new Note { PercussionArticulation = pitches[index] } : new Note { String = index + 1, Fret = 0 };
                note.Dynamics = loudness;
                beat.AddNote(note);
                // The pitches written here are in the order of the step's own pitches, which the marks are found by.
                var entry = step.EntryFor(step.Pitches[index]);
                GiveMarks(note, entry);
                if ((entry is null ? step.Velocity : entry.Velocity) is { } velocity)
                {
                    NotePerformances.Set(note, new NotePerformance(Velocity: velocity));
                }
            }

            return new ClipBeat(beat, [.. pitches]);
        }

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
