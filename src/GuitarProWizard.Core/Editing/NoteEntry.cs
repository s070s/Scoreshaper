using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Several commands that undo as one step: a note entry is the new bar (at the end of the song), the rest of the
/// beat's length and the note. A step that is refused takes back the steps before it and the song stays as it was.
/// </summary>
public sealed class EntryCommand(IReadOnlyList<IEditCommand> steps) : IEditCommand
{
    /// <summary>The last step names the entry ("Set fret 5 on string 6").</summary>
    public string Description => steps[^1].Description;

    public EditResult Apply(Score score)
    {
        var changedBars = new List<int>();
        for (int done = 0; done < steps.Count; done++)
        {
            var result = steps[done].Apply(score);
            if (!result.Success)
            {
                UndoSteps(score, done);
                return result;
            }

            changedBars.AddRange(result.ChangedBars);
        }

        return EditResult.Done(changedBars.Distinct().Order().ToList());
    }

    public void Undo(Score score) => UndoSteps(score, steps.Count);

    private void UndoSteps(Score score, int count)
    {
        for (int index = count - 1; index >= 0; index--)
        {
            steps[index].Undo(score);
        }
    }
}

/// <summary>
/// Puts a rest of the length in front of the beat and pushes the music of the track later (insert mode): what no longer
/// fits in its bar moves to the start of the next bar and so on, and a bar is added in all tracks when the last bar
/// overflows. A note moves whole; a rest may be cut at the bar end. Rests that only fill silent bars are dropped, so
/// silence never adds bars. A tuplet group moves as one piece (never split by a bar line), a tied note stays next to the
/// note it is tied to (the pair moves on together, also over a bar line), and a second voice stays where it is: only the
/// first voice is pushed. Refused: a cursor inside a tuplet or on a tied note, and a piece that cannot fit its bar. The
/// undo record holds the beats each voice had; the added bars are the command's own InsertBarsCommand.
/// </summary>
public sealed class InsertBeatCommand(BeatPosition position, Duration length) : IEditCommand
{
    private const string NotPushable = "Insert mode cannot push an empty beat here: switch it off.";
    private const string InsideTuplet = "Insert mode cannot split a tuplet: put the cursor on its first note.";
    private const string OnTiedNote = "Insert mode cannot split a tie: put the cursor on the first note of the tie.";
    private const string TieDoesNotFit = "A tied note cannot be pushed here without a tie over the bar line: switch insert mode off.";
    private const int TooLongForBar = -1;
    private const int TieDoesNotFitBar = -2;

    private readonly List<(Voice Voice, List<Beat> Beats)> saved = [];
    private List<Bar> bars = [];
    private List<(Automation Mark, double Ratio)> automationPlaces = [];
    private InsertBarsCommand? addedBars;

    /// <summary>A beat of the new layout: a beat that stays in the song, or a rest to make. Slots of one tuplet share a group.</summary>
    private sealed record Slot(Beat? Old, Duration Duration, int Dots, int Ticks, object? Group = null)
    {
        public bool IsRest => Old is null || Old.Notes.Count == 0;

        public bool IsTieDestination => Old is not null && Old.Notes.Any(note => note.IsTieDestination);
    }

    public string Description => $"Insert beat 1/{(int)length}";

    public EditResult Apply(Score score)
    {
        var beat = Selection.Find(score, position);
        if (beat is null)
        {
            return EditResult.Refused("There is no such beat in this song.");
        }

        if (length < Duration.Whole || length > Duration.SixtyFourth)
        {
            return EditResult.Refused("A length goes from a whole note to a 64th note.");
        }

        var staffBars = beat.Voice.Bar.Staff.Bars;
        int first = (int)beat.Voice.Bar.Index;
        var layout = Flow(beat, staffBars.Skip(first).ToList(), out string problem);
        if (layout is null)
        {
            return EditResult.Refused(problem);
        }

        saved.Clear();
        saved.AddRange(staffBars.Skip(first).Take(layout.Count).Select(bar => (bar.Voices[0], bar.Voices[0].Beats.ToList())));
        addedBars = layout.Count > staffBars.Count - first ? new InsertBarsCommand(staffBars.Count, layout.Count - (staffBars.Count - first)) : null;
        var added = addedBars?.Apply(score);
        if (added is { Success: false })
        {
            return added;
        }

        bars = staffBars.Skip(first).Take(layout.Count).ToList();
        automationPlaces = saved.SelectMany(entry => entry.Beats).SelectMany(oldBeat => oldBeat.Automations).Select(mark => (mark, mark.RatioPosition)).ToList();
        Write(bars, layout);
        BarRules.Finish(bars);
        string barProblem = BarRules.Check(bars);
        if (barProblem.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(barProblem);
        }

        NoteCommand.RefreshBars(bars);
        return EditResult.Done(bars.Select(bar => (int)bar.Index).ToList());
    }

    public void Undo(Score score)
    {
        foreach (var (voice, beats) in saved)
        {
            Fill(voice, beats);
        }

        addedBars?.Undo(score);
        var oldBars = saved.Select(entry => entry.Voice.Bar).ToList();
        BarRules.Finish(oldBars);
        foreach (var (mark, ratio) in automationPlaces)
        {
            mark.RatioPosition = ratio; // a sound or tempo mark on a pushed beat goes back to its place in the bar
        }

        NoteCommand.RefreshBars(oldBars);
    }

    /// <summary>The beats of each bar from the cursor's bar on, or null (with the sentence in <paramref name="problem"/>). Changes nothing.</summary>
    private List<List<Slot>>? Flow(Beat at, List<Bar> from, out string problem)
    {
        problem = NotPushable;
        var layout = new List<List<Slot>>();
        var queue = new List<Slot>();
        if (!AddBar(queue, from[0]))
        {
            return null;
        }

        int cursorIndex = (int)at.Index;
        bool isInsideTuplet = cursorIndex > 0 && queue[cursorIndex].Group is not null && queue[cursorIndex].Group == queue[cursorIndex - 1].Group;
        if (isInsideTuplet || queue[cursorIndex].IsTieDestination)
        {
            problem = isInsideTuplet ? InsideTuplet : OnTiedNote;
            return null;
        }

        queue.Insert(cursorIndex, new Slot(null, length, 0, BeatChunker.TicksPerWhole / (int)length));
        for (int number = 0; queue.Count > 0; number++)
        {
            int capacity = (int)from[Math.Min(number, from.Count - 1)].MasterBar.CalculateDuration();
            var placed = new List<Slot>();
            int used = Place(queue, placed, capacity);
            if (used < 0)
            {
                problem = used == TieDoesNotFitBar ? TieDoesNotFit : "A note is longer than its bar, so it cannot be pushed here.";
                return null;
            }

            if (number >= from.Count && used < capacity)
            {
                placed.AddRange(RestSlots(capacity - used)); // a bar added at the end is filled up with rests
            }

            layout.Add(placed);
            var next = number + 1 < from.Count ? from[number + 1] : null;
            bool onlyRestsLeft = queue.All(slot => slot.IsRest) && (next is null || next.Voices[0].Beats.All(other => other.Notes.Count == 0));
            if (onlyRestsLeft)
            {
                break;
            }

            if (next is not null && !AddBar(queue, next))
            {
                return null;
            }
        }

        return layout;
    }

    /// <summary>
    /// Moves slots from the queue into the bar until it is full; returns the ticks used, or <see cref="TooLongForBar"/> when
    /// a piece is longer than the whole bar, or <see cref="TieDoesNotFitBar"/> when a tie cannot stay next to its note.
    /// A piece is one slot, or the slots of one tuplet: it moves whole, and the bar is padded with rests when it does not fit.
    /// </summary>
    private static int Place(List<Slot> queue, List<Slot> placed, int capacity)
    {
        int used = 0;
        while (queue.Count > 0 && used < capacity)
        {
            var slot = queue[0];
            int pieceCount = PieceLength(queue);
            var piece = queue.GetRange(0, pieceCount);
            int pieceTicks = piece.Sum(part => part.Ticks);
            if (used + pieceTicks <= capacity)
            {
                placed.AddRange(piece);
                used += pieceTicks;
                queue.RemoveRange(0, pieceCount);
            }
            else if (slot.IsRest && slot.Group is null)
            {
                // A rest is cut at the bar end; its rest of the time goes on to the next bar.
                queue.RemoveAt(0);
                queue.InsertRange(0, RestSlots(slot.Ticks - (capacity - used)));
                placed.AddRange(RestSlots(capacity - used));
                used = capacity;
            }
            else if (used == 0)
            {
                return TooLongForBar;
            }
            else
            {
                used = TakeBackTiedNotes(queue, placed, used);
                if (placed.Count == 0)
                {
                    return TieDoesNotFitBar;
                }

                placed.AddRange(RestSlots(capacity - used));
                used = capacity;
            }
        }

        return used;
    }

    /// <summary>How many slots at the front of the queue move together: a tuplet's slots, else one.</summary>
    private static int PieceLength(List<Slot> queue)
    {
        var group = queue[0].Group;
        return group is null ? 1 : queue.TakeWhile(slot => slot.Group == group).Count();
    }

    /// <summary>
    /// A tied note must stay right after the note it is tied to: when the front of the queue is one, the piece before it
    /// goes back to the queue so both move on together (a longer tie chain goes back whole). Returns the ticks still used.
    /// </summary>
    private static int TakeBackTiedNotes(List<Slot> queue, List<Slot> placed, int used)
    {
        while (placed.Count > 0 && queue[0].IsTieDestination)
        {
            var group = placed[^1].Group;
            int count = group is null ? 1 : placed.AsEnumerable().Reverse().TakeWhile(slot => slot.Group == group).Count();
            var back = placed.GetRange(placed.Count - count, count);
            placed.RemoveRange(placed.Count - count, count);
            queue.InsertRange(0, back);
            used -= back.Sum(slot => slot.Ticks);
        }

        return used;
    }

    /// <summary>Adds the bar's beats to the queue (the beats of one tuplet share a group); false when the bar cannot be pushed.</summary>
    private static bool AddBar(List<Slot> queue, Bar bar)
    {
        object? group = null;
        int groupSize = 0;
        Beat? before = null;
        foreach (var beat in bar.Voices[0].Beats)
        {
            if (!IsTuplet(beat))
            {
                group = null;
            }
            else if (group is null || groupSize >= beat.TupletNumerator || !IsSameTuplet(before!, beat))
            {
                group = new object();
                groupSize = 0;
            }

            groupSize++;
            before = beat;
            queue.Add(new Slot(beat, beat.Duration, (int)beat.Dots, (int)beat.DisplayDuration, group));
        }

        return !bar.Voices[0].Beats.Any(beat => beat.IsEmpty);
    }

    private static bool IsTuplet(Beat beat) => beat.TupletNumerator > 1 || beat.TupletDenominator > 1;

    private static bool IsSameTuplet(Beat first, Beat second) =>
        first.TupletNumerator == second.TupletNumerator && first.TupletDenominator == second.TupletDenominator;

    private static IEnumerable<Slot> RestSlots(int ticks) =>
        BeatChunker.RestPieces(ticks).Select(piece => new Slot(null, piece.Duration, piece.Dots, piece.Ticks));

    private static void Write(List<Bar> bars, List<List<Slot>> layout)
    {
        double nextId = RhythmCommand.NextBeatId(bars[0].Voices[0]);
        for (int number = 0; number < layout.Count; number++)
        {
            var beats = layout[number].Select(slot => slot.Old ?? new Beat { Duration = slot.Duration, Dots = slot.Dots, Id = nextId++ }).ToList();
            Fill(bars[number].Voices[0], beats);
        }
    }

    private static void Fill(Voice voice, List<Beat> beats)
    {
        voice.Beats.Clear();
        foreach (var beat in beats)
        {
            beat.Voice = voice;
            voice.Beats.Add(beat);
        }

        RhythmCommand.Renumber(voice, 0);
    }
}

/// <summary>
/// Fills the rest of a short bar's voice with rests of the length (the bar end gets the shorter rests that remain), or with rests grouped by the
/// time signature (<see cref="RestGrouping"/>) when <paramref name="isGrouped"/> is set (the length is then not used).
/// </summary>
public sealed class FillBarCommand(BeatPosition position, Duration length, bool isGrouped = false) : IEditCommand
{
    private Voice? voice;
    private int added;

    public string Description => $"Fill bar with rests 1/{(int)length}";

    public EditResult Apply(Score score)
    {
        var beat = Selection.Find(score, position);
        if (beat is null)
        {
            return EditResult.Refused("There is no such beat in this song.");
        }

        var place = BeatPosition.Of(beat);
        var shortBar = BarRules.FindLengthProblems(score).FirstOrDefault(problem =>
            (problem.TrackIndex, problem.StaffIndex, problem.BarIndex, problem.VoiceIndex) == (place.Track, place.Staff, place.Bar, place.Voice) && !problem.IsTooLong);
        if (shortBar is null)
        {
            return EditResult.Refused("This bar is already full.");
        }

        voice = beat.Voice;
        int gap = (int)Math.Round(shortBar.ExpectedTicks - shortBar.ActualTicks);
        int lengthTicks = BeatChunker.TicksPerWhole / (int)length;
        var pieces = isGrouped
            ? RestGrouping.Pieces(voice.Bar.MasterBar, (int)Math.Round(shortBar.ActualTicks), gap)
            : Enumerable.Repeat((Duration: length, Dots: 0), gap / lengthTicks)
                .Concat(BeatChunker.RestPieces(gap % lengthTicks).Select(piece => (piece.Duration, piece.Dots))).ToList();
        foreach (var piece in pieces)
        {
            RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots);
        }

        added = pieces.Count;
        BarRules.Finish([voice.Bar]);
        string problem = BarRules.Check([voice.Bar]);
        if (problem.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(problem);
        }

        NoteCommand.RefreshBars([voice.Bar]);
        return EditResult.Done([(int)voice.Bar.Index]);
    }

    public void Undo(Score score)
    {
        for (int step = 0; step < added; step++)
        {
            voice!.Beats.RemoveAt(voice.Beats.Count - 1);
        }

        BarRules.Finish([voice!.Bar]);
        NoteCommand.RefreshBars([voice.Bar]);
    }
}

/// <summary>
/// The typing side of the editor: turns a typed fret, a typed letter, a string number, a length or a rest into commands
/// at the cursor. Tab and staff are equals, so every action works wherever the cursor is. A typed fret sets or adds the
/// note on the cursor's string, keeps the beat's other notes and length, and leaves the cursor on the beat; a typed letter
/// replaces what the beat held (overwrite), takes the current length (the rest of the beat's time becomes rests, so a length
/// longer than the beat needs room after it), and moves the cursor on; at the end of the song the next entry adds a bar in all tracks.
/// Every entry is one step of the history. Insert mode pushes the music of the track later instead of replacing the beat;
/// in rhythm mode each length adds a rest that pitch mode later turns into notes, one beat at a time, keeping its length.
/// </summary>
public sealed class NoteEntry(Score score, EditHistory history, EditorCursor cursor, TimeProvider? clock = null)
{
    /// <summary>A second digit this soon after the first makes one two-digit fret.</summary>
    public static readonly TimeSpan TwoDigitWindow = TimeSpan.FromSeconds(1);

    private const int HighestDigit = 9;
    private const int DigitBase = 10;

    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private PendingFret? pending;
    private int typedString = StaffPitch.ChooseString;
    private int rhythmBeats;

    /// <summary>The length the next entered note gets (length first); starts as a quarter note.</summary>
    public Duration Length { get; private set; } = Duration.Quarter;

    /// <summary>Insert mode (an entry pushes later music on) or overwrite mode (an entry replaces the beat; a length longer than the beat needs room after it).</summary>
    public bool IsInsertMode { get; set; }

    /// <summary>Rhythm mode: lengths add rests; switch to pitch mode with <see cref="SetRhythmMode"/> to fill them with notes.</summary>
    public bool IsRhythmMode { get; private set; }

    /// <summary>What the last typed fret did, so a quick second digit can make it a two-digit fret.</summary>
    private sealed record PendingFret(int Fret, int StringNumber, int UndoSteps, bool AddedBar, bool MovedOn, int Bar, int Beat, bool AtEnd, DateTimeOffset At);

    /// <summary>
    /// A digit sets or adds the note on the cursor's string and keeps the beat's other notes and its length (a new beat at the
    /// end of the song gets the chosen length); the cursor stays on the beat, so a second digit within the window makes one
    /// two-digit fret on the same note when the string has it. Insert mode and filling a rhythm's rests still move on.
    /// </summary>
    public EditResult TypeFret(int digit)
    {
        if (digit < 0 || digit > HighestDigit)
        {
            return EditResult.Refused("A fret is typed with the digits 0 to 9.");
        }

        int stringNumber = cursor.StringNumber;
        int fret = digit;
        var earlier = pending;
        bool isTwoDigit = earlier is not null && CanJoin(earlier, digit);
        if (isTwoDigit)
        {
            TakeBack(earlier!);
            fret = earlier!.Fret * DigitBase + digit;
        }

        bool addsBar = cursor.IsAtEnd;
        bool staysOnBeat = !IsInsertMode && !IsRhythmRestUnderCursor;
        var result = Enter(position => new SetFretCommand(position, stringNumber, fret), staysOnBeat);
        pending = result.Success && !isTwoDigit
            ? new PendingFret(fret, stringNumber, history.UndoSteps, addsBar, !staysOnBeat, cursor.Bar, cursor.Beat, cursor.IsAtEnd, clock.GetUtcNow())
            : null;
        return result;
    }

    /// <summary>A click on the fretboard: this fret on this string at the cursor, in one history step, as typing the fret does.</summary>
    public EditResult EnterFret(int stringNumber, int fret) => EnterNote(position => new SetFretCommand(position, stringNumber, fret));

    /// <summary>A note from a pane (the keyboard, the drum pad) at the cursor: the beat keeps its length and other notes, a rest or the end of the song takes it, like a typed fret.</summary>
    public EditResult EnterNote(Func<BeatPosition, IEditCommand> makeNote)
    {
        pending = null;
        bool staysOnBeat = !IsInsertMode && !IsRhythmRestUnderCursor;
        return Enter(makeNote, staysOnBeat);
    }

    /// <summary>A letter A-G enters that note nearest to the note before; a typed string chooses its string, otherwise ScoreShaper does.</summary>
    public EditResult TypeLetter(char letter)
    {
        pending = null;
        int? pitch = PitchInput.FromLetter(letter, PreviousPitch());
        if (pitch is null)
        {
            return EditResult.Refused("A note is typed with the letters A to G.");
        }

        int stringNumber = typedString;
        typedString = StaffPitch.ChooseString;
        return Enter(position => new SetPitchCommand(position, pitch.Value, stringNumber));
    }

    /// <summary>The string for the next typed letter, as Guitar Pro numbers it (1 = highest); 0 lets ScoreShaper choose.</summary>
    public EditResult TypeString(int stringLabel)
    {
        int stringCount = score.Tracks[cursor.Track].Staves[0].Tuning.Count;
        if (stringLabel < 0 || stringLabel > stringCount)
        {
            return EditResult.Refused("This track has no such string.");
        }

        typedString = stringLabel == 0 ? StaffPitch.ChooseString : stringCount - stringLabel + 1;
        return EditResult.Done([]);
    }

    /// <summary>
    /// Sets the length of the next entry; the note or rest under the cursor gets it too (pitch first), as in Guitar Pro. At the end of the song
    /// and in an empty bar there is no beat to change, so only the next entry's length is set.
    /// </summary>
    public EditResult SetLength(Duration length)
    {
        pending = null;
        Length = length;
        if (IsRhythmMode)
        {
            return Enter(null);
        }

        bool hasBeat = cursor.CurrentBeat is { IsEmpty: false };
        return hasBeat ? history.Do(new SetLengthCommand([cursor.Position!], length)) : EditResult.Done([]);
    }

    /// <summary>Enters a rest of the current length at the cursor.</summary>
    public EditResult EnterRest()
    {
        pending = null;
        return Enter(null);
    }

    /// <summary>Switches between rhythm and pitch mode. Back in pitch mode the cursor returns to the first rest of the rhythm; each typed note turns one rest into a note and keeps its length.</summary>
    public EditResult SetRhythmMode(bool isRhythm)
    {
        pending = null;
        if (isRhythm == IsRhythmMode)
        {
            return EditResult.Done([]);
        }

        IsRhythmMode = isRhythm;
        if (isRhythm)
        {
            rhythmBeats = 0;
            return EditResult.Done([]);
        }

        for (int back = 0; back < rhythmBeats; back++)
        {
            cursor.PreviousBeat();
        }

        return EditResult.Done([]);
    }

    /// <summary>Fills the cursor's bar with rests of the current length up to the bar end (a short bar of an opened song).</summary>
    public EditResult FillBar()
    {
        pending = null;
        return cursor.IsAtEnd ? EditResult.Refused("Place the cursor in a bar first.") : history.Do(new FillBarCommand(cursor.Position!, Length));
    }

    private bool CanJoin(PendingFret earlier, int digit)
    {
        bool isSameSpot = earlier.UndoSteps == history.UndoSteps && earlier.Bar == cursor.Bar && earlier.Beat == cursor.Beat
            && earlier.AtEnd == cursor.IsAtEnd && earlier.StringNumber == cursor.StringNumber;
        bool isQuick = clock.GetUtcNow() - earlier.At <= TwoDigitWindow;
        int highestFret = BarRules.HighestFret(score.Tracks[cursor.Track].Staves[0]);
        return isSameSpot && isQuick && earlier.Fret > 0 && earlier.Fret * DigitBase + digit <= highestFret;
    }

    /// <summary>Undoes the entry of the first digit and puts the cursor back on its beat.</summary>
    private void TakeBack(PendingFret earlier)
    {
        if (!earlier.AddedBar && earlier.MovedOn)
        {
            cursor.PreviousBeat();
        }

        history.Undo();
        cursor.Refresh();
        if (earlier.AddedBar)
        {
            cursor.LastItem();
            cursor.NextBeat();
        }
    }

    /// <summary>A beat of the rhythm made first that still holds a rest: the next note fills it and the cursor goes on.</summary>
    private bool IsRhythmRestUnderCursor => rhythmBeats > 0 && !cursor.IsAtEnd && cursor.CurrentBeat?.Notes.Count == 0;

    /// <summary>
    /// One history step: a bar at the end of the song, the rest of the current length (it clears the beat), then the note unless it is a rest.
    /// A note that <paramref name="staysOnBeat"/> goes onto the beat as it is (its length and other notes stay) and the cursor stays too.
    /// </summary>
    private EditResult Enter(Func<BeatPosition, IEditCommand>? makeNote, bool staysOnBeat = false)
    {
        if (makeNote is not null && IsRhythmMode)
        {
            return EditResult.Refused("In rhythm mode only lengths are typed: switch to pitch mode for the notes.");
        }

        bool addsBar = cursor.IsAtEnd;
        int bar = addsBar ? score.Tracks[cursor.Track].Staves[0].Bars.Count : cursor.Bar;
        var position = new BeatPosition(cursor.Track, 0, bar, 0, cursor.Beat);
        var steps = new List<IEditCommand>();
        if (addsBar)
        {
            steps.Add(new InsertBarsCommand(bar, 1));
        }

        bool turnsRest = makeNote is not null && IsRhythmRestUnderCursor;
        bool keepsBeat = staysOnBeat && !addsBar;
        if (!turnsRest && !keepsBeat)
        {
            steps.Add(IsInsertMode && !addsBar ? new InsertBeatCommand(position, Length) : RestCommand.ToRest([position], Length));
        }

        if (makeNote is not null)
        {
            steps.Add(makeNote(position));
        }

        var result = history.Do(new EntryCommand(steps));
        if (result.Success)
        {
            rhythmBeats = IsRhythmMode ? rhythmBeats + 1 : Math.Max(rhythmBeats - (turnsRest ? 1 : 0), 0);
            cursor.Refresh();
            if (addsBar)
            {
                cursor.PreviousBar();
            }

            if (!staysOnBeat)
            {
                cursor.NextBeat();
            }
        }

        return result;
    }

    /// <summary>The last note before the cursor (its sounding pitch), or the cursor's own pitch when the track has none yet.</summary>
    private int PreviousPitch()
    {
        var beats = score.Tracks[cursor.Track].Staves[0].Bars.SelectMany(bar => bar.Voices[0].Beats);
        var current = cursor.CurrentBeat;
        var before = current is null ? beats : beats.TakeWhile(beat => beat != current);
        var previous = before.LastOrDefault(beat => beat.Notes.Count > 0);
        return previous is null ? cursor.Pitch : (int)previous.Notes[^1].RealValue;
    }
}
