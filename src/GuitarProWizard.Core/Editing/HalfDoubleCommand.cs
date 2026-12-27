using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Half time doubles the length of every selected beat, double time halves it. Each voice is changed on its own: the music after its last selected
/// beat, up to the next empty bar or the end of the song, is pushed later (half time) or pulled earlier (double time) by the difference. Half time
/// takes the empty bars behind it as room, as many as the longer notes need, and goes on through the music behind them when they are too few. The
/// bars are laid out again on the same bar lines (a beat that crosses a bar line is cut at it into tied pieces; the space that opens at the end is
/// filled with rests). Pushed music may only run out of the song's end as rests: music that would not fit refuses the change. A selected beat whose new
/// length cannot be written stays as long as it was and is named after the run. Pitch, string and fret never change. A tuplet group, and a grace note
/// with its note, after the selection move as one piece. Refused: a selected tuplet, a bar line inside such a piece, a tuplet that is not complete, a tie
/// that reaches into the range behind its first beat (a note held over either edge stays held or is struck again). A voice that only rests in
/// the selection moves by the same length as the lowest selected voice of its staff. Built on <see cref="DisplaceCommand"/>; undo puts every beat back.
/// </summary>
public sealed class HalfDoubleCommand(IReadOnlyList<SelectedItem> selected, bool halfTime) : DisplaceCommand(selected, 0, DisplaceEdge.Cut)
{
    protected override bool KeepsChangesAtTheirTime => false;

    protected override bool SplitsGroups => false;

    protected override bool KeepsFirstBeat => true;

    protected override bool SaysWhenMarksStay => true;

    protected override bool TakesRestingVoices => true;

    protected override bool IsRoomFor(Bar bar, int voiceIndex) => roomBars.Contains((bar, voiceIndex));

    // Over all voices: one report names every beat that stayed as it was.
    private readonly List<Beat> skipped = [];
    private readonly List<Beat> resized = [];

    // Per voice, found before the empty bars get their rests: where its range ends, and which empty bars behind the selection are room.
    private readonly Dictionary<(Staff Staff, int Voice), int> rangeEnds = [];
    private readonly HashSet<(Bar Bar, int Voice)> roomBars = [];

    public override string Description => "Half/Double time";

    public override EditResult Apply(Score score)
    {
        skipped.Clear();
        resized.Clear();
        rangeEnds.Clear();
        roomBars.Clear();
        var later = LaterMusic.Take(score, Items);
        var result = base.Apply(score);
        if (!result.Success || !later.LeftOthersBehind(score))
        {
            return result;
        }

        return result with { Message = $"{result.Message} {OtherTracksSentence()}".Trim() };
    }

    private string OtherTracksSentence() => halfTime
        ? "These tracks are now behind the others."
        : "These tracks are now ahead of the others. Repeat selected fills the gap and brings them back.";

    protected override string Verb => "changed";

    protected override string CheckSettings() => "";

    protected override string CheckShift(int total) => "";

    protected override (int First, int Last) BarsToFill(Staff staff, int voiceIndex, int firstSelectedBar, int lastSelectedBar)
    {
        int end = lastSelectedBar;
        while (end + 1 < staff.Bars.Count && VoiceSlots.Exists(staff.Bars[end + 1], voiceIndex))
        {
            end++;
        }

        if (halfTime)
        {
            end = TakeRoom(staff, voiceIndex, firstSelectedBar, lastSelectedBar, end);
        }

        rangeEnds[(staff, voiceIndex)] = end;
        return (firstSelectedBar, end);
    }

    /// <summary>
    /// Goes on behind <paramref name="end"/> while the longer notes do not fit before it: an empty bar is room, and a run of bars with
    /// music behind one is pushed along as a whole. A bar with a percent sign plays music, so it is never room.
    /// </summary>
    private int TakeRoom(Staff staff, int voiceIndex, int firstSelectedBar, int lastSelectedBar, int end)
    {
        var score = staff.Track.Score;
        var selected = Items.Select(item => Selection.Find(score, item.Position)).OfType<Beat>().ToHashSet();
        var room = new NeededRoom(selected);
        for (int index = firstSelectedBar; index <= end; index++)
        {
            room.Add(staff.Bars[index], voiceIndex);
        }

        while (room.IsTooSmall && end + 1 < staff.Bars.Count)
        {
            var next = staff.Bars[end + 1];
            if (VoiceSlots.Exists(next, voiceIndex))
            {
                while (end + 1 < staff.Bars.Count && VoiceSlots.Exists(staff.Bars[end + 1], voiceIndex))
                {
                    room.Add(staff.Bars[++end], voiceIndex);
                }
            }
            else if (next.SimileMark == SimileMark.None)
            {
                room.AddEmpty(next);
                roomBars.Add((next, voiceIndex));
                end++;
            }
            else
            {
                break;
            }
        }

        return end;
    }

    /// <summary>The ticks of the bars taken so far, and where the last note ends when the selected beats are twice as long.</summary>
    private sealed class NeededRoom(HashSet<Beat> selected)
    {
        private double position;
        private double lastNoteEnd;
        private double capacity;
        private bool hasStarted;

        public bool IsTooSmall => Math.Round(lastNoteEnd) > Math.Round(capacity);

        public void AddEmpty(Bar bar) => capacity += BarRules.LengthOf(bar.MasterBar);

        public void Add(Bar bar, int voiceIndex)
        {
            if (!VoiceSlots.Exists(bar, voiceIndex))
            {
                // An empty bar between two selected ones gets rests, which move on like any other.
                position += BarRules.LengthOf(bar.MasterBar);
                AddEmpty(bar);
                return;
            }

            foreach (var beat in bar.Voices[voiceIndex].Beats)
            {
                hasStarted = hasStarted || selected.Contains(beat);
                if (!hasStarted)
                {
                    continue;
                }

                double length = BarRules.WrittenLength(beat);
                capacity += length;
                position += selected.Contains(beat) && beat.GraceType == GraceType.None ? length * 2 : length;
                lastNoteEnd = beat.Notes.Count > 0 ? position : lastNoteEnd;
            }
        }
    }

    /// <summary>The range goes to the end found by <see cref="BarsToFill(Staff, int, int, int)"/>.</summary>
    protected override Beat LastBeatOf(Beat lastSelected)
    {
        var staff = lastSelected.Voice.Bar.Staff;
        int voiceIndex = (int)lastSelected.Voice.Index;
        return staff.Bars[rangeEnds[(staff, voiceIndex)]].Voices[voiceIndex].Beats[^1];
    }

    /// <summary>A selected tuplet is not made longer or shorter; the tuplets after the selection only move.</summary>
    protected override string CutGroupProblem(List<Beat> rangeBeats) => SelectedIn(rangeBeats).FirstOrDefault(VoiceFlow.IsTuplet) is { } tuplet
        ? $"A tuplet in bar {tuplet.Voice.Bar.Index + 1} cannot be {Verb}, so nothing was changed: leave it out of the selection, or make its notes plain first."
        : base.CutGroupProblem(rangeBeats);

    protected override List<Span> Spans(List<Beat> beats, int total)
    {
        var score = beats[0].Voice.Bar.Staff.Track.Score;
        // A grace note has no length of its own: it goes with its note.
        var selectedBeats = Items.Select(item => Selection.Find(score, item.Position)).OfType<Beat>().Where(beat => beat.GraceType == GraceType.None).ToHashSet();
        var stretched = new List<Span>();
        int start = 0;
        // The rests that stand in for an empty bar behind the selection are room, not music that moves.
        var music = beats.Where(beat => !roomBars.Contains((beat.Voice.Bar, (int)beat.Voice.Index)));
        int resizedBefore = resized.Count;
        foreach (var block in MovedBlocks.Of(music))
        {
            start = AddBlock(stretched, block, start, beat => Resized(beat, selectedBeats.Contains(beat)));
        }

        MovedBy = resized.Skip(resizedBefore).Sum(beat => NewLength((int)Math.Round(beat.DisplayDuration)) - (int)Math.Round(beat.DisplayDuration));
        Note = SkippedSentence(skipped);
        // Sets, not lists: a whole-song selection holds tens of thousands of beats, and a list search per beat took over a second.
        var beatsInRange = beats.ToHashSet();
        var skippedSet = skipped.ToHashSet();
        if (selectedBeats.Where(beatsInRange.Contains).All(skippedSet.Contains))
        {
            NothingToDo = Note;
            return [];
        }

        return FitToRange(stretched, total);
    }

    /// <summary>The beat's new length: changed when it is selected and the new length can be written, else as it was (and named when selected).</summary>
    private int Resized(Beat beat, bool isSelected)
    {
        int length = (int)Math.Round(beat.DisplayDuration);
        if (!isSelected)
        {
            return length;
        }

        if (!CanWrite(length))
        {
            skipped.Add(beat);
            return length;
        }

        resized.Add(beat);
        return NewLength(length);
    }

    /// <summary>Cuts what runs past the end of the range (only rests may go) and fills the space that opened at the end with a rest.</summary>
    private List<Span> FitToRange(List<Span> stretched, int total)
    {
        var fitted = new List<Span>();
        int filledTo = 0;
        foreach (var span in stretched)
        {
            int spanEnd = Math.Min(span.Start + span.Length, total);
            bool isCut = spanEnd < span.Start + span.Length;
            bool hasNotes = span.Whole?.Any(piece => piece.Source!.Notes.Count > 0) ?? span.Source?.Notes.Count > 0;
            if (isCut && hasNotes)
            {
                SpanProblem = "The longer notes need more room than the song has after them, so nothing was changed: select fewer notes, "
                    + $"or add empty bars at the end of the song first (go to the last bar, {EditorKeys.ShortcutOf(EditorAction.InsertBarAfter)}).";
                return [];
            }

            // A group of rests that runs past the end goes as a whole; a grace note has no length.
            bool isGone = isCut && span.Whole is not null;
            if (!isGone && (span.Length == 0 || spanEnd > span.Start))
            {
                fitted.Add(span with { Length = spanEnd - span.Start });
                filledTo = spanEnd;
            }
        }

        AddRest(fitted, filledTo, total);
        return fitted;
    }

    // The swing delay of a resized note has grown or shrunk with it (below), so it is not worked out again from its new place.
    protected override IReadOnlySet<Note>? KeepsTheirSwing => resized.SelectMany(beat => beat.Notes).ToHashSet();

    // The swing delay and the pitch curve are times inside the note, so they grow and shrink with it.
    protected override void ChangeExactValues()
    {
        foreach (var note in resized.SelectMany(beat => beat.Notes))
        {
            if (NotePerformances.Get(note) is { } values)
            {
                var wheel = values.PitchWheel is { Count: > 0 } points ? RollCurves.Stretch(points, points[^1].Tick, Scaled(points[^1].Tick)) : values.PitchWheel;
                NotePerformances.Set(note, values with { OffsetTicks = Scaled(values.OffsetTicks), SwingTicks = Scaled(values.SwingTicks), PitchWheel = wheel });
            }
        }
    }

    private int Scaled(int ticks) => (int)Math.Round(halfTime ? ticks * 2.0 : ticks / 2.0, MidpointRounding.AwayFromZero);

    private int NewLength(int length) => halfTime ? length * 2 : length / 2;

    /// <summary>The new length must be a whole number of ticks that a written length (whole to 64th, or tied lengths) can give.</summary>
    private bool CanWrite(int length)
    {
        int newLength = NewLength(length);
        var pieces = BeatChunker.RestPieces(newLength);
        bool isExact = pieces.Sum(piece => piece.Ticks) == newLength;
        return (halfTime || newLength * 2 == length) && isExact && pieces.All(piece => piece.Duration <= Duration.SixtyFourth);
    }

    private static string SkippedSentence(List<Beat> skipped)
    {
        if (skipped.Count == 0)
        {
            return "";
        }

        var report = new SkipReport();
        skipped.ForEach(beat => report.Add(beat, SkipReason.NoWrittenLength));
        return report.Sentence();
    }
}
