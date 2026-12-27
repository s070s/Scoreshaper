using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using SheetLength = GuitarProWizard.Core.Sheets.NoteLength;

namespace GuitarProWizard.Core.Editing.PianoRoll;

/// <summary>
/// The piano roll's operations on the selected notes, each made as ONE <see cref="RollChangeCommand"/> (one undo step) or a refusal sentence. They
/// work on the selected notes of the edited voice (D-multi, D-chord: each note on its own); a tie chain is one note (D-ties); faint notes are ignored.
/// Nothing selected is refused with "Select notes first" (D-none). Tuplets and grace notes are left as they are and named (D-skip). The notes the
/// operation changes are the notes of <see cref="RollChangeCommand.Placed"/> (D-after); a same-pitch note the change makes overlap is
/// shortened (D-overlap) and is not among them. The pieces that need no selection (paste, note underneath) are in the other parts of this class.
/// </summary>
public static partial class RollOperations
{
    private const int HighestPitch = 127;

    /// <summary>
    /// Duplicate after (FR-E09): copies of the selected notes after the selection (<see cref="CopyShifts"/>), the originals kept (GL17: refused when the
    /// copies do not fit).
    /// </summary>
    public static RollOperationResult DuplicateAfter(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int stepTicks, GridTuplet tripletGrid = default)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model, keepsWholeTuplets: true);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        long shift = CopyShifts(model.Time, chosen.Selected, 1, tripletGrid.ExactStepTicks(stepTicks))[0];
        long copiesEnd = WrittenEnd(chosen.Notes) + shift;
        if (copiesEnd > model.Time.SongEnd)
        {
            return RollOperationResult.Refused(RollOperationSupport.PastSongEnd(model, copiesEnd));
        }

        var copies = chosen.Notes.Select(note => new RollNoteChange(note.Start + shift, note.WrittenTicks, note.SoundTicks, note.Pitch, note.Item, WrittenStart: note.WrittenStart + shift)).ToList();
        return MakeCopies(model, chosen, copies, "Duplicate after", stepTicks, tripletGrid);
    }

    /// <summary>Join notes (FR-E24): notes of the same pitch that touch or overlap, in the sound or where they are written, become one note, from the first start to the last end.</summary>
    public static RollOperationResult Join(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var removals = new List<SelectedItem>();
        var joined = new List<RollNoteChange>();
        var report = new JoinReport();
        var voice = RollOperationSupport.EditedNotes(model);
        foreach (var samePitch in chosen.Notes.GroupBy(note => note.Pitch))
        {
            foreach (var group in TouchingGroups(samePitch.OrderBy(note => note.Start).ToList()).Where(group => group.Count > 1))
            {
                if (NoteInTheWay(voice, group) is { } blocking)
                {
                    int bar = model.Time.BarAt(blocking.WrittenStart) + 1;
                    return RollOperationResult.Refused($"Nothing was changed. Another note on the same string stands between the notes to join, in bar {bar}. Move it to another string first, or join fewer notes.");
                }

                removals.AddRange(group.Select(note => note.Item));
                joined.Add(JoinedNote(score, model.Time, group, report));
            }
        }

        if (joined.Count == 0)
        {
            return RollOperationResult.Refused("Nothing to join. Select two or more notes of the same pitch that touch or overlap.");
        }

        var made = RollOperationSupport.Make(model, chosen, removals, joined, "Join notes");
        return made with { Skipped = string.Join(" ", report.Sentences().Prepend(made.Skipped).Where(sentence => sentence.Length > 0)) };
    }

    /// <summary>Set pitch (FR-E26): every selected note gets the pitch; its string is chosen again by the fret choice. Not on a drum track.</summary>
    public static RollOperationResult SetPitch(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int pitch)
    {
        if (pitch < 0 || pitch > HighestPitch)
        {
            return RollOperationResult.Refused($"A pitch must be 0 to {HighestPitch}: {pitch} is not.");
        }

        var chosen = RollOperationSupport.Choose(score, selection, model, (beat, note) => note.IsMuted ? null : ReasonNotToSetPitch(beat, note, pitch), keepsTupletNotes: true);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var changing = chosen.Notes.Where(note => note.Pitch != pitch).ToList();
        changing.RemoveAll(note => note.IsMuted);
        if (chosen.Notes.All(note => note.IsMuted))
        {
            return RollOperationResult.Refused(MovePlanner.DeadNotesSentence);
        }

        if (changing.Count == 0)
        {
            return RollOperationResult.Refused("The selected notes already have that pitch.");
        }

        var removals = changing.Select(note => note.Item).ToList();
        var changes = changing.Select(note => new RollNoteChange(note.Start, note.WrittenTicks, note.SoundTicks, pitch, note.Item, WrittenStart: note.WrittenStart)).ToList();
        return RollOperationSupport.Make(model, chosen, removals, changes, "Set pitch");
    }

    /// <summary>Split notes at the grid (FR-E39): each selected note is cut at every grid step line it crosses (counted from bar starts).</summary>
    public static RollOperationResult SplitAtGrid(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int stepTicks, GridTuplet tripletGrid = default)
    {
        if (stepTicks <= 0)
        {
            return RollOperationResult.Refused("Choose a grid step first.");
        }

        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var removals = new List<SelectedItem>();
        var pieces = new List<RollNoteChange>();
        foreach (var note in chosen.Notes)
        {
            var cutPoints = CutPoints(model.Time, note, tripletGrid.ExactStepTicks(stepTicks));
            if (cutPoints.Count < 3)
            {
                continue;
            }

            removals.Add(note.Item);
            pieces.AddRange(PiecesOf(note, cutPoints));
        }

        if (pieces.Count == 0)
        {
            return RollOperationResult.Refused("Nothing to split. No selected note crosses a grid line.");
        }

        return RollOperationSupport.Make(model, chosen, removals, pieces, "Split notes at the grid", stepTicks, tripletGrid);
    }

    /// <summary>
    /// Legato (FR-E40): each selected note is lengthened to the start of the next note of the voice (any pitch), but never past the end of the bar
    /// the last selected note is written in; the last note of the voice is lengthened to that bar end, never past the end of the song. A note that
    /// already sounds that far is left. The written length is never made shorter.
    /// </summary>
    public static RollOperationResult Legato(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var voiceNotes = RollOperationSupport.EditedNotes(model);
        var removals = new List<SelectedItem>();
        var lengthened = new List<RollNoteChange>();
        long mostTick = Math.Min(model.Time.BarEnd(model.Time.BarAt(chosen.Notes.Select(note => note.WrittenStart).DefaultIfEmpty(0).Max())), model.Time.SongEnd);
        foreach (var note in chosen.Notes)
        {
            var next = RollOperationSupport.FirstInLaterBeat(voiceNotes, note);
            long soundEnd = Math.Min(next?.Start ?? mostTick, mostTick);
            if (note.Start + note.SoundTicks >= soundEnd)
            {
                continue;
            }

            long writtenEnd = Math.Max(note.WrittenStart + note.WrittenTicks, Math.Min(next?.WrittenStart ?? mostTick, mostTick));
            removals.Add(note.Item);
            lengthened.Add(RollOperationSupport.Resized(note, note.Start, soundEnd, note.WrittenStart, writtenEnd));
        }

        if (lengthened.Count == 0)
        {
            return RollOperationResult.Refused("Nothing to lengthen. The selected notes already reach the next note.");
        }

        return RollOperationSupport.Make(model, chosen, removals, lengthened, "Legato");
    }

    /// <summary>
    /// Shorten overlaps (FR-E41): a selected note that runs into the next note of the same pitch ends where that note starts, in sound and as
    /// written. The next note is the next one written; notes written together never shorten each other.
    /// </summary>
    public static RollOperationResult ShortenOverlaps(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var voiceNotes = RollOperationSupport.EditedNotes(model);
        var removals = new List<SelectedItem>();
        var shortened = new List<RollNoteChange>();
        foreach (var note in chosen.Notes)
        {
            var next = voiceNotes.FirstOrDefault(other => other.Pitch == note.Pitch && other.WrittenStart > note.WrittenStart);
            long soundEnd = note.Start + note.SoundTicks;
            long writtenEnd = note.WrittenStart + note.WrittenTicks;
            if (next is null || (soundEnd <= next.Start && writtenEnd <= next.WrittenStart))
            {
                continue;
            }

            removals.Add(note.Item);
            shortened.Add(RollOperationSupport.Resized(note, note.Start, Math.Min(soundEnd, next.Start), note.WrittenStart, Math.Min(writtenEnd, next.WrittenStart)));
        }

        if (shortened.Count == 0)
        {
            return RollOperationResult.Refused("Nothing to shorten. No selected note overlaps the next note of its pitch.");
        }

        return RollOperationSupport.Make(model, chosen, removals, shortened, "Shorten overlaps");
    }

    /// <summary>
    /// Set length (FR-E42): every selected note gets this written and sound length. A length that no written note can show is kept exactly for
    /// playback and written as the notes that add up to it (D-odd, <see cref="VoiceLayout"/>). A tuplet step (<paramref name="isTriplet"/>, 3:2 for true) is written as a tuplet of that ratio.
    /// </summary>
    public static RollOperationResult SetLength(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, int ticks, GridTuplet isTriplet = default)
    {
        if (ticks <= 0)
        {
            return RollOperationResult.Refused("A note length must be more than 0.");
        }

        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var changing = chosen.Notes.Where(note => note.WrittenTicks != ticks || note.SoundTicks != ticks).ToList();
        if (changing.Count == 0)
        {
            return RollOperationResult.Refused("The selected notes already have that length.");
        }

        var removals = changing.Select(note => note.Item).ToList();
        var changes = changing.Select(note => new RollNoteChange(note.Start, ticks, ticks, note.Pitch, note.Item, note.StringNumber, WrittenStart: note.WrittenStart)).ToList();
        return RollOperationSupport.Make(model, chosen, removals, changes, "Set length", ticks, isTriplet);
    }

    /// <summary>
    /// Shorten by and Lengthen by: every selected note gets its own sound length less or more the amount (<see cref="LengthByCommand.TicksAfter"/>), as Set length
    /// writes it, so an odd length is kept exactly for playback. <paramref name="gridTicks"/> and <paramref name="isTriplet"/> are the grid of a step amount: on a
    /// triplet grid a result of a triplet length is written as a tuplet, as in Set length.
    /// </summary>
    public static RollOperationResult LengthBy(
        Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection, bool longer, LengthByUnit unit, int amount, int gridTicks = 0, GridTuplet isTriplet = default)
    {
        var chosen = RollOperationSupport.Choose(score, selection, model);
        if (chosen.Refusal.Length > 0)
        {
            return RollOperationResult.Refused(chosen.Refusal);
        }

        var removals = new List<SelectedItem>();
        var changes = new List<RollNoteChange>();
        var tempos = new TempoCurve(score);
        foreach (var note in chosen.Notes)
        {
            double tempo = tempos.At(note.WrittenStart);
            int ticks = LengthByCommand.TicksAfter(note.SoundTicks, longer, unit, amount, tempo);
            // Shorten by goes by the sound alone: a clipped note must not get a new written length for nothing.
            bool keepsLength = note.SoundTicks == ticks && (!longer || note.WrittenTicks == ticks);
            if (keepsLength)
            {
                continue;
            }

            removals.Add(note.Item);
            changes.Add(new RollNoteChange(note.Start, ticks, ticks, note.Pitch, note.Item, note.StringNumber, WrittenStart: note.WrittenStart));
        }

        if (changes.Count == 0)
        {
            return RollOperationResult.Refused("No selected note changes with this amount.");
        }

        string description = longer ? "Lengthen by" : "Shorten by";
        return RollOperationSupport.Make(model, chosen, removals, changes, description, gridTicks, isTriplet);
    }

    /// <summary>
    /// Remove duplicate notes (FR-C17, GL14, GL60): of the notes with the same pitch and the same start (within 2 ticks) one is kept
    /// (<see cref="KeepRank"/>). Works on the selected notes, or on the whole track when nothing is selected (the description says which).
    /// </summary>
    public static RollOperationResult RemoveDuplicates(Score score, RollModel model, IReadOnlyCollection<SelectedItem> selection)
    {
        var selected = RollOperationSupport.SelectedNotes(score, model, selection);
        bool isWholeTrack = selection.Count == 0;
        // Two equal hits share one item, so the selection names both of them.
        var selectedItems = selected.Select(note => note.Item).ToHashSet();
        var candidates = RollOperationSupport.EditedNotes(model).Where(note => isWholeTrack || selectedItems.Contains(note.Item)).ToList();
        if (candidates.Count == 0)
        {
            return RollOperationResult.Refused(isWholeTrack ? "This track has no notes." : RollOperationSupport.NoneSelected);
        }

        var chosen = RollOperationSupport.SplitSkipped(score, candidates);
        bool isDrum = score.Tracks[model.TrackIndex].Staves[model.StaffIndex].IsPercussion;
        var removals = DuplicatesToRemove(chosen.Notes, isDrum).Select(note => note.Item).ToList();
        if (removals.Count == 0)
        {
            string where = isWholeTrack ? "on this track" : "in the selection";
            return RollOperationResult.Refused($"No duplicate notes {where}. {chosen.Skips.Sentence()}".Trim());
        }

        string description = isWholeTrack ? "Remove duplicate notes (whole track)" : "Remove duplicate notes (selected notes)";
        return RollOperationSupport.Make(model, chosen, removals, [], description);
    }

    /// <summary>
    /// Select the note underneath (FR-C16): for notes stacked on each other (same pitch, overlapping in time), the next note down from the given one,
    /// so a repeated click goes down the stack and, after the lowest, back to the top. Null when no other note lies under it.
    /// </summary>
    public static SelectedItem? NoteUnderneath(RollModel model, SelectedItem item)
    {
        var top = model.Find(item);
        if (top is null || top.IsFaint)
        {
            return null;
        }

        var stack = RollOperationSupport.EditedNotes(model).Where(note => note.Pitch == top.Pitch && Overlap(note, top)).ToList();
        if (stack.Count < 2)
        {
            return null;
        }

        int position = stack.FindIndex(note => note.Item == top.Item);
        return stack[(position - 1 + stack.Count) % stack.Count].Item;
    }

    // ----- Helpers -----

    private static bool Overlap(RollNote first, RollNote second) =>
        first.Start < second.Start + second.SoundTicks && second.Start < first.Start + first.SoundTicks;

    /// <summary>Why Set pitch leaves the note: a drum sound, a harmonic, or a pitch no string of the track can play.</summary>
    private static SkipReason? ReasonNotToSetPitch(Beat beat, RollNote note, int pitch)
    {
        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion)
        {
            return SkipReason.Drum;
        }

        if (note.IsHarmonic)
        {
            return SkipReason.Harmonic;
        }

        return staff.IsStringed && !GeneratorSpan.IsPlayable(staff, pitch) ? SkipReason.NoPlayablePlace : null;
    }

    /// <summary>
    /// The notes (sorted by start) in runs where each note starts at or before the end of the run so far, in the sound or on the page: notes written side by
    /// side belong together also when the first stops a hair early.
    /// </summary>
    private static List<List<RollNote>> TouchingGroups(List<RollNote> sortedNotes)
    {
        var groups = new List<List<RollNote>>();
        long soundEnd = long.MinValue;
        long writtenEnd = long.MinValue;
        foreach (var note in sortedNotes)
        {
            if (groups.Count == 0 || (note.Start > soundEnd && note.WrittenStart > writtenEnd))
            {
                groups.Add([]);
                soundEnd = long.MinValue;
                writtenEnd = long.MinValue;
            }

            groups[^1].Add(note);
            soundEnd = Math.Max(soundEnd, note.Start + note.SoundTicks);
            writtenEnd = Math.Max(writtenEnd, note.WrittenStart + note.WrittenTicks);
        }

        return groups;
    }

    /// <summary>A note outside the group on the string of its first note that starts while the joined note would be held; null when there is none.</summary>
    private static RollNote? NoteInTheWay(List<RollNote> voice, List<RollNote> group)
    {
        var first = group[0];
        if (first.StringNumber is null)
        {
            return null;
        }

        long end = group.Max(note => note.WrittenStart + note.WrittenTicks);
        return voice.FirstOrDefault(note => note.StringNumber == first.StringNumber && !note.IsGrace
            && note.WrittenStart > first.WrittenStart && note.WrittenStart < end && !group.Contains(note));
    }

    /// <summary>
    /// One note from the first start to the last end of the group. It comes from the first note, so it keeps that note's techniques; the slide
    /// or hammer-on to the next note is the one of the note that ends last, and bend, whammy bar and vibrato follow the rule of <see cref="JoinedMarks"/>.
    /// </summary>
    private static RollNoteChange JoinedNote(Score score, RollTimeMap time, List<RollNote> group, JoinReport report)
    {
        var first = group[0];
        long writtenEnd = group.Max(note => note.WrittenStart + note.WrittenTicks);
        long soundEnd = group.Max(note => note.Start + note.SoundTicks);
        var last = group.MaxBy(note => (note.WrittenStart + note.WrittenTicks, note.WrittenStart))!;
        var change = RollOperationSupport.Resized(first, first.Start, soundEnd, first.WrittenStart, writtenEnd) with { MayStayHeld = true, EndsAs = last.Item };
        var chains = group.Select(note => WrittenChain(score, note.Item)).ToList();
        if (chains.Any(chain => chain.Count == 0))
        {
            return change;
        }

        List<(int Start, SheetLength Value)> values = first.InTuplet ? [] : WrittenValues(time, first.WrittenStart, change.WrittenTicks);
        return change with { Reshape = JoinedMarksOf(values, chains, change.WrittenTicks, report) };
    }

    /// <summary>The written notes of a note of the roll: the note and the notes tied on from it.</summary>
    private static List<Note> WrittenChain(Score score, SelectedItem item) =>
        item.NoteKey is { } key && Selection.Find(score, item.Position) is { } beat && Selection.NoteByKey(beat, key) is { } note ? SkipRules.TieOf(note) : [];

    /// <summary>
    /// What the joined note gets from the notes it replaces; null when the first note's own marks say it all. Each later note of the roll is struck
    /// again, so its bend and whammy bar cannot be kept and are counted in <paramref name="report"/>.
    /// </summary>
    private static Func<PlacedNote, PlacedNote>? JoinedMarksOf(List<(int Start, SheetLength Value)> values, List<List<Note>> chains, int total, JoinReport report)
    {
        var first = chains[0];
        report.LostBends += chains.Skip(1).Count(chain => chain.Any(BendSlideExclusion.HasBend));
        report.LostWhammies += chains.Skip(1).Count(chain => chain.Any(note => note.Beat.WhammyBarPoints is { Count: > 0 }));

        long start = NoteCopies.StartOf(first[0].Beat);
        CurvePart PartOf(Note note, IList<BendPoint>? points) =>
            new((int)(NoteCopies.StartOf(note.Beat) - start), (int)Math.Round(note.Beat.DisplayDuration), points);
        var bend = JoinedCurve.Of(first.Select(note => PartOf(note, note.BendPoints)).ToList(), total);
        var whammy = JoinedCurve.Of(first.Select(note => PartOf(note, note.Beat.WhammyBarPoints)).ToList(), total);
        var vibrato = chains.SelectMany(chain => chain).Max(note => note.Vibrato);
        var beatVibrato = chains.SelectMany(chain => chain).Max(note => note.Beat.Vibrato);
        bool hasNewBeatMarks = whammy is not null || beatVibrato != first[0].Beat.Vibrato;
        if (bend is null && !hasNewBeatMarks && vibrato == first[0].Vibrato)
        {
            return null;
        }

        // Asked before the command runs (the status line is put together with the command), for each stretch that will be written.
        List<(int From, int To)> stretches = values.Count < 2 ? [(From: 0, To: total)] : values.Select(part => (From: part.Start, To: part.Start + part.Value.Ticks)).ToList();
        report.HasSimplerBend |= bend is not null && !stretches.TrueForAll(stretch => bend.WriteBend(new Note(), stretch.From, stretch.To));
        report.HasSimplerWhammy |= whammy is not null && !stretches.TrueForAll(stretch => whammy.WriteWhammy(new Beat(), stretch.From, stretch.To));
        return placed =>
        {
            var shaped = placed;
            if (hasNewBeatMarks)
            {
                var beat = BeatSnapshot.Copy(first[0].Beat);
                beat.Vibrato = beatVibrato;
                whammy?.WriteWhammy(beat, 0, total);
                shaped = shaped with { BeatEffects = BeatEffects.Of(beat) };
            }

            shaped.Template.Vibrato = vibrato;
            return WithWrittenParts(values, shaped, bend, whammy);
        };
    }

    /// <summary>
    /// Puts the joined curves on the note. A note that is written as several tied values (over a bar line, or a length no single value has) gets
    /// on each of them the stretch of the curves that falls on it; the marks of the attack (brush, pick stroke, slap and so on) stay on the first.
    /// </summary>
    private static PlacedNote WithWrittenParts(List<(int Start, SheetLength Value)> values, PlacedNote placed, JoinedCurve? bend, JoinedCurve? whammy)
    {
        if (values.Count < 2)
        {
            if (bend is null)
            {
                return placed;
            }

            bend.WriteBend(placed.Template, 0, placed.WrittenTicks);
            return placed with { Pieces = null };
        }

        var effects = placed.BeatEffects ?? BeatEffects.Of(new Beat());
        var pieces = new List<ChainPiece>();
        foreach (var (start, value) in values)
        {
            var note = NoteCopies.TiedPiece(placed.Template);
            bend?.WriteBend(note, start, start + value.Ticks);
            var carried = start == 0 ? effects : effects.WithoutAttack();
            pieces.Add(new ChainPiece(start, note, WithStretch(carried, whammy, start, start + value.Ticks), value.Duration, value.Dots, Cell: null));
        }

        int firstEnd = values[0].Value.Ticks;
        bend?.WriteBend(placed.Template, 0, firstEnd);
        return placed with { Pieces = pieces, BeatEffects = WithStretch(effects, whammy, 0, firstEnd) };
    }

    /// <summary>The effects with their stretch of the joined whammy bar curve; as they are when there is none.</summary>
    private static BeatEffects WithStretch(BeatEffects effects, JoinedCurve? whammy, int from, int to)
    {
        if (whammy is null)
        {
            return effects;
        }

        var beat = new Beat();
        BeatEffects.Apply(beat, effects);
        whammy.WriteWhammy(beat, from, to);
        return BeatEffects.Of(beat);
    }

    /// <summary>The note values a note of this place is written as, bar by bar, each with its start after the note's.</summary>
    private static List<(int Start, SheetLength Value)> WrittenValues(RollTimeMap time, long writtenStart, int writtenTicks)
    {
        var values = new List<(int Start, SheetLength Value)>();
        long end = writtenStart + writtenTicks;
        long tick = writtenStart;
        for (int bar = time.BarAt(writtenStart); bar < time.BarCount && tick < end; bar++)
        {
            long barEnd = Math.Min(end, time.BarEnd(bar));
            foreach (var value in LayoutPieces.Cut((int)(tick - time.BarStart(bar)), (int)(barEnd - tick)))
            {
                values.Add(((int)(tick - writtenStart), value));
                tick += value.Ticks;
            }
        }

        return values;
    }

    /// <summary>
    /// The pieces of a note cut at the points (the note's start, the cuts, the note's end), also used by the Cut tool. Every piece starts from the note,
    /// so it keeps the note's techniques and exact values (a copy of the note); the slide in and the bend belong to the first piece, the slide out and
    /// the hammer-on to the last (as tied pieces of one note have them). The first piece is written from the note's written start and the last to
    /// its written end; between them a piece is written at its cuts, or where <paramref name="writtenCut"/> puts a cut that no note can show.
    /// </summary>
    internal static List<RollNoteChange> PiecesOf(RollNote note, IReadOnlyList<long> cutPoints, Func<long, long>? writtenCut = null)
    {
        var written = writtenCut ?? (tick => tick);
        var pieces = new List<RollNoteChange>();
        for (int index = 0; index < cutPoints.Count - 1; index++)
        {
            bool isFirst = index == 0;
            bool isLast = index == cutPoints.Count - 2;
            long writtenStart = isFirst ? note.WrittenStart : written(cutPoints[index]);
            long writtenEnd = isLast ? note.WrittenStart + note.WrittenTicks : written(cutPoints[index + 1]);
            var part = isFirst ? NotePiece.First : isLast ? NotePiece.Last : NotePiece.Middle;
            var piece = RollOperationSupport.Resized(note, cutPoints[index], cutPoints[index + 1], writtenStart, writtenEnd);
            pieces.Add(piece with { Piece = part, CurveFrom = (int)(cutPoints[index] - note.Start) });
        }

        return pieces;
    }

    /// <summary>The nearest 64th, the shortest place a note can be written at.</summary>
    internal static long On64th(long tick) => (long)Math.Floor((tick / (double)LayoutPlanner.GridTicks) + 0.5) * LayoutPlanner.GridTicks;

    /// <summary>
    /// The one rule for Split at grid, Chop notes and the Cut tool: a cut counts only when it lies inside the sound of the note, and on the 64th
    /// grid after its written start and before its written end. So a note that sounds a little early or late gets no stray short piece.
    /// </summary>
    internal static bool CutCounts(RollNote note, long tick) =>
        tick > note.Start && tick < note.Start + note.SoundTicks
        && On64th(tick) > On64th(note.WrittenStart) && On64th(tick) < On64th(note.WrittenStart + note.WrittenTicks);

    /// <summary>The note's start, every grid line inside the note, and its end.</summary>
    internal static List<long> CutPoints(RollTimeMap time, RollNote note, double stepTicks)
    {
        long end = note.Start + note.SoundTicks;
        var points = new List<long> { note.Start };
        for (int bar = time.BarAt(note.Start); bar <= time.BarAt(end - 1); bar++)
        {
            points.AddRange(time.GridSteps(bar, stepTicks).Where(line => CutCounts(note, line)));
        }

        points.Add(end);
        return points;
    }

    /// <summary>
    /// How much one of several equal notes is worth keeping (the highest stays). A drum hit: the loudest, then the one nearest its written place
    /// (its length is not heard). Any other note: the longest, then the loudest.
    /// </summary>
    internal static (int, int) KeepRank(bool isDrum, int soundTicks, int velocity, int offsetTicks) =>
        isDrum ? (velocity, -Math.Abs(offsetTicks)) : (soundTicks, velocity);

    /// <summary>Of the notes with the same pitch and a start within 2 ticks of the first of their cluster, all but the one to keep.</summary>
    private static List<RollNote> DuplicatesToRemove(IReadOnlyList<RollNote> notes, bool isDrum)
    {
        const int SameStartTicks = 2;
        var removed = new List<RollNote>();
        foreach (var samePitch in notes.GroupBy(note => note.Pitch))
        {
            var cluster = new List<RollNote>();
            foreach (var note in samePitch.OrderBy(note => note.Start))
            {
                if (cluster.Count > 0 && note.Start - cluster[0].Start > SameStartTicks)
                {
                    removed.AddRange(AllButBest(cluster, isDrum));
                    cluster.Clear();
                }

                cluster.Add(note);
            }

            removed.AddRange(AllButBest(cluster, isDrum));
        }

        return removed;
    }

    private static IEnumerable<RollNote> AllButBest(List<RollNote> cluster, bool isDrum) => cluster.Count < 2
        ? []
        : cluster.OrderByDescending(note => KeepRank(isDrum, note.SoundTicks, note.Velocity, (int)(note.Start - note.WrittenStart))).Skip(1);
}
