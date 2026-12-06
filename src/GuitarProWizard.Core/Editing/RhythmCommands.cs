using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The shared steps of the length, dot and rest commands: check every beat before changing any, snapshot the voices,
/// change the beats from the last to the first, finish and check the bars. A beat that gets shorter leaves a gap that
/// is filled with rests right after it, so the later notes keep their time; a beat that gets longer must still fit its
/// bar. Rests are added and removed, so the undo record holds whole voices and their beat counts (BeatSnapshot alone
/// cannot give a beat back that was added or removed).
/// </summary>
public abstract class RhythmCommand(IReadOnlyList<BeatPosition> positions) : IEditCommand
{
    private const int MostDots = 2;

    private BeatSnapshot? snapshot;
    private List<(Voice Voice, int BeatCount)> voiceSizes = [];
    private List<Bar> bars = [];

    /// <summary>The written length of a beat and whether its notes go (it becomes a rest).</summary>
    protected readonly record struct NewLength(Duration Duration, int Dots, bool BecomesRest);

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public abstract string Description { get; }

    public EditResult Apply(Score score)
    {
        var beats = positions.Distinct().Select(position => Selection.Find(score, position)).ToList();
        if (beats.Count == 0 || beats.Contains(null))
        {
            return EditResult.Refused(beats.Count == 0 ? "Select a note or rest first." : "There is no such beat in this song.");
        }

        foreach (var beat in beats.OfType<Beat>())
        {
            string problem = Check(beat);
            if (problem.Length > 0)
            {
                return EditResult.Refused(problem);
            }
        }

        var voices = beats.OfType<Beat>().Select(beat => beat.Voice).Distinct().ToList();
        snapshot = BeatSnapshot.Take(voices.SelectMany(voice => voice.Beats));
        voiceSizes = voices.Select(voice => (voice, voice.Beats.Count)).ToList();
        bars = voices.Select(voice => voice.Bar).Distinct().ToList();

        // Last beat first: rests put in after a beat never move the beats still to do.
        foreach (var beat in beats.OfType<Beat>().OrderByDescending(beat => beat.Index))
        {
            Change(beat);
        }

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
        foreach (var (voice, beatCount) in voiceSizes)
        {
            while (voice.Beats.Count > beatCount)
            {
                voice.Beats.RemoveAt(voice.Beats.Count - 1);
            }

            while (voice.Beats.Count < beatCount)
            {
                voice.Beats.Add(new Beat());
            }
        }

        snapshot!.Restore();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
    }

    protected abstract NewLength LengthFor(Beat beat);

    /// <summary>"" when the beat can change, else the refusal sentence. Changes nothing.</summary>
    protected virtual string Check(Beat beat)
    {
        if (beat.IsEmpty)
        {
            return "This bar is empty: place a note first.";
        }

        bool isTuplet = beat.TupletNumerator > 1 || beat.TupletDenominator > 1;
        if (isTuplet)
        {
            return "This beat is part of a tuplet, so its length cannot be changed here.";
        }

        bool isTied = beat.Notes.Any(note => note.IsTieDestination || note.TieOrigin is not null || note.TieDestination is not null);
        return isTied ? "This beat has a tied note, so its length cannot be changed here." : "";
    }

    protected virtual void Change(Beat beat) => Resize(beat, LengthFor(beat));

    protected static string CheckLength(Duration duration, int dots)
    {
        if (duration < Duration.Whole || duration > Duration.SixtyFourth)
        {
            return "A length goes from a whole note to a 64th note.";
        }

        return dots < 0 || dots > MostDots ? "A note has no dot, one dot or two dots." : "";
    }

    protected static string Name(Duration duration) => $"1/{(int)duration}";

    private static void Resize(Beat beat, NewLength length)
    {
        int oldTicks = Ticks(beat.Duration, (int)beat.Dots);
        beat.Duration = length.Duration;
        beat.Dots = length.Dots;
        if (length.BecomesRest)
        {
            foreach (var note in beat.Notes.ToList())
            {
                beat.RemoveNote(note);
            }
        }

        int gap = oldTicks - Ticks(length.Duration, length.Dots);
        int insertAt = beat.Voice.Beats.IndexOf(beat) + 1;
        foreach (var piece in BeatChunker.RestPieces(Math.Max(gap, 0)))
        {
            InsertRest(beat.Voice, insertAt++, piece.Duration, piece.Dots);
        }
    }

    protected static void InsertRest(Voice voice, int index, Duration duration, int dots)
    {
        voice.Beats.Insert(index, new Beat { Voice = voice, Duration = duration, Dots = dots });
        for (int next = index; next < voice.Beats.Count; next++)
        {
            voice.Beats[next].Index = next;
        }
    }

    private static int Ticks(Duration duration, int dots)
    {
        int plain = BeatChunker.TicksPerWhole / (int)duration;
        return plain * 2 - plain / (1 << dots);
    }
}

/// <summary>Sets the written length (whole to 64th) of the beats; dots stay as they are.</summary>
public sealed class SetLengthCommand(IReadOnlyList<BeatPosition> positions, Duration duration) : RhythmCommand(positions)
{
    public override string Description => $"Set length {Name(duration)}";

    protected override string Check(Beat beat)
    {
        string problem = CheckLength(duration, (int)beat.Dots);
        return problem.Length > 0 ? problem : base.Check(beat);
    }

    protected override NewLength LengthFor(Beat beat) => new(duration, (int)beat.Dots, false);
}

/// <summary>Sets no dot, one dot or two dots on the beats; the length stays as it is.</summary>
public sealed class DotCommand(IReadOnlyList<BeatPosition> positions, int dots) : RhythmCommand(positions)
{
    public override string Description => dots == 0 ? "Remove dots" : $"Set {dots} dot(s)";

    protected override string Check(Beat beat)
    {
        string problem = CheckLength(beat.Duration, dots);
        return problem.Length > 0 ? problem : base.Check(beat);
    }

    protected override NewLength LengthFor(Beat beat) => new(beat.Duration, dots, false);
}

/// <summary>Makes every beat one step longer or shorter (a range doubles or halves). Shorter beats leave rests, longer ones must fit the bar.</summary>
public sealed class ScaleLengthsCommand(IReadOnlyList<BeatPosition> positions, bool longer) : RhythmCommand(positions)
{
    public override string Description => longer ? "Lengthen notes" : "Shorten notes";

    protected override string Check(Beat beat)
    {
        string problem = CheckLength(Scaled(beat), (int)beat.Dots);
        if (problem.Length > 0)
        {
            return longer ? "This note is already a whole note, the longest length." : "This note is already a 64th note, the shortest length.";
        }

        return base.Check(beat);
    }

    protected override NewLength LengthFor(Beat beat) => new(Scaled(beat), (int)beat.Dots, false);

    private Duration Scaled(Beat beat) => longer ? (Duration)((int)beat.Duration / 2) : (Duration)((int)beat.Duration * 2);
}

/// <summary>Turns beats into rests of the chosen length, or puts a new rest in front of a beat.</summary>
public sealed class RestCommand : RhythmCommand
{
    private readonly Duration duration;
    private readonly bool insert;

    private RestCommand(IReadOnlyList<BeatPosition> positions, Duration duration, bool insert) : base(positions)
    {
        this.duration = duration;
        this.insert = insert;
    }

    public override string Description => insert ? $"Insert rest {Name(duration)}" : $"Make rest {Name(duration)}";

    /// <summary>The beats lose their notes and get this length; the rest of their time becomes rests.</summary>
    public static RestCommand ToRest(IReadOnlyList<BeatPosition> positions, Duration duration) => new(positions, duration, false);

    /// <summary>A rest of this length goes in front of the beat; the later beats move on, so the bar needs room.</summary>
    public static RestCommand Insert(BeatPosition position, Duration duration) => new([position], duration, true);

    protected override string Check(Beat beat)
    {
        string problem = CheckLength(duration, 0);
        if (problem.Length > 0 || insert)
        {
            return problem;
        }

        return base.Check(beat);
    }

    protected override NewLength LengthFor(Beat beat) => new(duration, 0, true);

    protected override void Change(Beat beat)
    {
        if (insert)
        {
            InsertRest(beat.Voice, beat.Voice.Beats.IndexOf(beat), duration, 0);
            return;
        }

        base.Change(beat);
    }
}
