using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Fix all of the Song check's bar lengths in one undo step: a bar that is too short gets rests at its end (grouped by the time signature, by
/// <see cref="FillBarCommand"/>), a bar that is too long loses the rests at its end when they are exactly the extra length. A note is never removed: a long bar
/// that ends with a note, or whose rests are longer than the extra length, is left as it is (<see cref="WhyNotFixed"/> says why in the list). A sound change
/// on a rest that goes moves to the next bar, a text, chord name or lyric to the last beat that stays.
/// A bar whose fix is refused stays, with its sentence in <see cref="Refusals"/>, and the other bars are fixed. Refused when no bar could be fixed. Undo puts every bar back as it was.
/// </summary>
public sealed class FixBarLengthsCommand(IReadOnlyList<SongCheckProblem> problems) : IEditCommand, ICarriesMarks
{
    private readonly List<Action<Score>> undoSteps = [];
    private int struckNotes;
    private readonly List<string> lostMarks = [];

    public string Description => "Fix bar lengths";

    /// <summary>After Apply: why a listed problem's bar was left, by the problem.</summary>
    public Dictionary<SongCheckProblem, string> Refusals { get; } = [];

    public EditResult Apply(Score score)
    {
        undoSteps.Clear();
        Refusals.Clear();
        struckNotes = 0;
        lostMarks.Clear();
        var changedBars = new SortedSet<int>();
        foreach (var problem in problems.Where(item => item.Kind == SongCheckKind.BarLength))
        {
            var result = SongCheck.VoiceOf(score, problem) is { } voice ? FixOne(score, voice) : null;
            if (result is null)
            {
                continue;
            }

            if (!result.Success)
            {
                Refusals[problem] = result.Message;
                continue;
            }

            changedBars.UnionWith(result.ChangedBars);
        }

        if (undoSteps.Count == 0)
        {
            return EditResult.Refused(Refusals.Values.FirstOrDefault() ?? "No bar could be fixed.");
        }

        var said = lostMarks.Append(HeldNotes.StruckSentence(struckNotes)).Where(sentence => sentence.Length > 0);
        return EditResult.Done([.. changedBars]) with { Message = string.Join(" ", said) };
    }

    public void Undo(Score score)
    {
        foreach (var step in Enumerable.Reverse(undoSteps))
        {
            step(score);
        }

        undoSteps.Clear();
    }

    /// <summary>How many rests at the end of the voice, taken together, are exactly the extra length; 0 when the extra length is not made of whole rests at the end.</summary>
    internal static int TrailingRestCount(Voice voice, double excess)
    {
        double left = excess;
        int count = 0;
        // The first beat stays, so a voice is never emptied.
        for (int index = voice.Beats.Count - 1; index > 0 && IsRest(voice.Beats[index]); index--)
        {
            left -= BarRules.WrittenLength(voice.Beats[index]);
            count++;
            if (Math.Abs(left) <= BarRules.TickTolerance)
            {
                return count;
            }

            if (left < 0)
            {
                return 0;
            }
        }

        return 0;
    }

    /// <summary>The sentence the list gives a long bar Fix all leaves alone.</summary>
    internal static string WhyNotFixed(Voice voice)
    {
        bool endsWithNote = voice.Beats.Count > 0 && voice.Beats[^1].Notes.Count > 0;
        return endsWithNote
            ? "Not fixed: the bar ends with a note, and notes are never removed."
            : "Not fixed: the extra length is not made of whole rests at the end of the bar.";
    }

    private static bool IsRest(Beat beat) => LengthenIntoGapsCommand.HasNothingToPlay(beat) && !beat.IsEmpty;

    private EditResult? FixOne(Score score, Voice voice)
    {
        double difference = BarRules.WrittenLength(voice) - BarRules.LengthOf(voice.Bar.MasterBar);
        if (difference < -BarRules.TickTolerance)
        {
            return AddRests(score, voice);
        }

        return difference > BarRules.TickTolerance ? RemoveRests(voice, difference) : null;
    }

    private EditResult AddRests(Score score, Voice voice)
    {
        var place = new BeatPosition((int)voice.Bar.Staff.Track.Index, (int)voice.Bar.Staff.Index, (int)voice.Bar.Index, (int)voice.Index, 0);
        var fill = new FillBarCommand(place, Duration.Quarter, true);
        var result = fill.Apply(score);
        if (result.Success)
        {
            undoSteps.Add(fill.Undo);
            struckNotes += fill.StruckNotes;
        }

        return result;
    }

    private EditResult? RemoveRests(Voice voice, double excess)
    {
        int count = TrailingRestCount(voice, excess);
        if (count == 0)
        {
            return null;
        }

        var bar = voice.Bar;
        var marks = HeldRunMarks.Take([bar.Staff], (int)bar.Index, 1);
        var removed = voice.Beats.Skip(voice.Beats.Count - count).ToList();
        removed.ForEach(_ => voice.Beats.RemoveAt(voice.Beats.Count - 1));
        // Taking rests off the end cannot make a new fault, and a fault of another voice is no reason to leave this one.
        BarRules.Finish([bar]);
        int length = (int)Math.Round(BarRules.LengthOf(bar.MasterBar));
        lostMarks.AddRange(marks.PlaceInPickup(length, removedWith: $"the extra rest in bar {bar.Index + 1}"));
        // A sound change may have moved on into the next bar.
        List<Bar> changed = bar.NextBar is { } next ? [bar, next] : [bar];
        NoteCommand.RefreshBars(changed);
        undoSteps.Add(_ =>
        {
            marks.Undo();
            PutBack(voice, removed);
            NoteCommand.RefreshBars(changed);
        });
        return EditResult.Done([(int)bar.Index]);
    }

    private static void PutBack(Voice voice, List<Beat> removed)
    {
        removed.ForEach(voice.Beats.Add);
        BarRules.Finish([voice.Bar]);
        NoteCommand.RefreshBars([voice.Bar]);
    }
}
