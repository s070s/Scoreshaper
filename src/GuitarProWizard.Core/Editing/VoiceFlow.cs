using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The push: lays one voice of one staff out again from a bar on, after the caller changed the beats of that bar
/// (<see cref="Start"/>: a beat put in, a beat made longer). What no longer fits a bar moves on to the next bar, until
/// only rests are left and the next bar of the voice is silent (an empty voice counts as silent); bars are added at the
/// song's end when the music runs past it, filled up with rests. A tuplet group moves as one piece (never split by a bar
/// line) and a tied note stays next to the note it is tied to. Other voices and tracks stay where they are. The undo
/// record holds the beats each pushed voice had; the added bars are the flow's own InsertBarsCommand.
/// </summary>
internal sealed class VoiceFlow
{
    internal const string NotPushable = "Insert mode cannot push an empty beat here: switch it off.";
    private const string TieDoesNotFit = "A tied note cannot be pushed here without a tie over the bar line: switch insert mode off.";
    private const string MissingVoice = "This voice cannot be pushed into a bar that does not have it.";
    private const int TooLongForBar = -1;
    private const int TieDoesNotFitBar = -2;

    private readonly int voiceIndex;
    private readonly List<Bar> from;
    private readonly List<(Voice Voice, List<Beat> Beats)> saved = [];
    private List<List<Slot>> layout = [];
    private List<Bar> bars = [];
    private List<(Automation Mark, double Ratio)> automationPlaces = [];
    private InsertBarsCommand? addedBars;

    /// <summary>A beat of the new layout: a beat that stays in the song, or a rest to make. Slots of one tuplet share a group.</summary>
    internal sealed record Slot(Beat? Old, Duration Duration, int Dots, int Ticks, object? Group = null)
    {
        public bool IsRest => Old is null || Old.Notes.Count == 0;

        public bool IsTieDestination => Old is not null && Old.Notes.Any(note => note.IsTieDestination);

        /// <summary>A new rest of the length, to make when the layout is written.</summary>
        public static Slot NewRest(Duration length) => new(null, length, 0, BeatChunker.TicksPerWhole / (int)length);
    }

    private VoiceFlow(Voice voice)
    {
        voiceIndex = (int)voice.Index;
        from = voice.Bar.Staff.Bars.Skip((int)voice.Bar.Index).ToList();
    }

    /// <summary>The beats of the first bar, in order: the caller changes them before <see cref="Plan"/>.</summary>
    public List<Slot> Start { get; } = [];

    /// <summary>A flow of the beat's voice from the beat's bar on, or null (with the sentence in <paramref name="problem"/>) when that bar's voice is empty.</summary>
    public static VoiceFlow? For(Beat beat, out string problem)
    {
        var flow = new VoiceFlow(beat.Voice);
        problem = flow.AddBar(flow.Start, flow.from[0], isFirst: true);
        return problem.Length == 0 ? flow : null;
    }

    /// <summary>Lays the beats out over the bars: "" when they fit, else the refusal sentence. Changes nothing in the song.</summary>
    public string Plan()
    {
        layout = [];
        var queue = Start.ToList();
        for (int number = 0; queue.Count > 0; number++)
        {
            int capacity = (int)from[Math.Min(number, from.Count - 1)].MasterBar.CalculateDuration();
            var placed = new List<Slot>();
            int used = Place(queue, placed, capacity);
            if (used < 0)
            {
                return used == TieDoesNotFitBar ? TieDoesNotFit : "A note is longer than its bar, so it cannot be pushed here.";
            }

            if (number >= from.Count && used < capacity)
            {
                placed.AddRange(RestSlots(capacity - used)); // a bar added at the end is filled up with rests
            }

            layout.Add(placed);
            var next = number + 1 < from.Count ? from[number + 1] : null;
            bool onlyRestsLeft = queue.All(slot => slot.IsRest) && (next is null || IsSilent(next));
            if (onlyRestsLeft)
            {
                break;
            }

            string problem = next is null ? "" : AddBar(queue, next, isFirst: false);
            if (problem.Length > 0)
            {
                return problem;
            }
        }

        return "";
    }

    /// <summary>Writes the planned layout into the song (adding bars at the end when it needs them) and checks the bars.</summary>
    public EditResult Apply(Score score)
    {
        saved.Clear();
        saved.AddRange(from.Take(layout.Count).Select(bar => (bar.Voices[voiceIndex], bar.Voices[voiceIndex].Beats.ToList())));
        addedBars = layout.Count > from.Count ? new InsertBarsCommand(score.MasterBars.Count, layout.Count - from.Count) : null;
        var added = addedBars?.Apply(score);
        if (added is { Success: false })
        {
            return added;
        }

        var staffBars = from[0].Staff.Bars;
        bars = staffBars.Skip((int)from[0].Index).Take(layout.Count).ToList();
        automationPlaces = saved.SelectMany(entry => entry.Beats).SelectMany(oldBeat => oldBeat.Automations).Select(mark => (mark, mark.RatioPosition)).ToList();
        Write();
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

    /// <summary>
    /// Adds the voice's beats of the bar to the queue (the beats of one tuplet share a group): "" or the refusal sentence.
    /// An empty voice is refused in the first bar; a later bar gives it as a whole-bar rest, so the push can go into it.
    /// </summary>
    private string AddBar(List<Slot> queue, Bar bar, bool isFirst)
    {
        if (voiceIndex >= bar.Voices.Count)
        {
            return MissingVoice;
        }

        var beats = bar.Voices[voiceIndex].Beats;
        if (beats.Any(beat => beat.IsEmpty))
        {
            queue.AddRange(RestSlots((int)bar.MasterBar.CalculateDuration()));
            return isFirst ? NotPushable : "";
        }

        object? group = null;
        int groupSize = 0;
        Beat? before = null;
        foreach (var beat in beats)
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

        return "";
    }

    /// <summary>The voice of the bar has no notes (or is an empty voice).</summary>
    private bool IsSilent(Bar bar) => voiceIndex >= bar.Voices.Count || bar.Voices[voiceIndex].Beats.All(beat => beat.Notes.Count == 0);

    internal static bool IsTuplet(Beat beat) => beat.TupletNumerator > 1 || beat.TupletDenominator > 1;

    private static bool IsSameTuplet(Beat first, Beat second) =>
        first.TupletNumerator == second.TupletNumerator && first.TupletDenominator == second.TupletDenominator;

    private static IEnumerable<Slot> RestSlots(int ticks) =>
        BeatChunker.RestPieces(ticks).Select(piece => new Slot(null, piece.Duration, piece.Dots, piece.Ticks));

    private void Write()
    {
        double nextId = RhythmCommand.NextBeatId(bars[0].Voices[voiceIndex]);
        for (int number = 0; number < layout.Count; number++)
        {
            var beats = layout[number].Select(slot => slot.Old ?? new Beat { Duration = slot.Duration, Dots = slot.Dots, Id = nextId++ }).ToList();
            Fill(bars[number].Voices[voiceIndex], beats);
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
