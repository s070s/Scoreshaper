using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Editing;

/// <summary>One bar place of the song: the master bar and the bar of every staff of every track, so all tracks stay aligned.</summary>
internal sealed record BarColumn(MasterBar MasterBar, List<Bar> Bars);

/// <summary>
/// The steps the bar commands share. alphaTab only appends bars (Score.AddMasterBar, Staff.AddBar), so a bar put in or
/// taken out in the middle needs its neighbours linked again by hand: indexes, start ticks, previous and next bars and
/// the repeat groups. The command keeps the removed or added columns (the same objects), which is the undo record.
/// </summary>
internal static class BarLayout
{
    private const string TieProblem = "A tied note reaches into or out of these bars: remove the tie first.";

    public static List<Staff> StavesOf(Score score) => score.Tracks.SelectMany(track => track.Staves).ToList();

    public static BarColumn Take(Score score, int index)
    {
        var staves = StavesOf(score);
        var column = new BarColumn(score.MasterBars[index], staves.Select(staff => staff.Bars[index]).ToList());
        score.MasterBars.RemoveAt(index);
        staves.ForEach(staff => staff.Bars.RemoveAt(index));
        return column;
    }

    public static void Put(Score score, int index, BarColumn column)
    {
        var staves = StavesOf(score);
        score.MasterBars.Insert(index, column.MasterBar);
        for (int staffIndex = 0; staffIndex < staves.Count; staffIndex++)
        {
            staves[staffIndex].Bars.Insert(index, column.Bars[staffIndex]);
        }
    }

    /// <summary>Links the bars again after a change: <paramref name="first"/> and <paramref name="count"/> name the place that changed.</summary>
    public static void Settle(Score score, int first, int count)
    {
        Relink(score);
        var bars = Neighbourhood(score, first, count);
        foreach (var voice in bars.SelectMany(bar => bar.Voices).Where(voice => voice.Beats.Count > 0))
        {
            // The links to beats of bars that are gone must not survive; finishing links the beats of the bars that are left.
            voice.Beats[0].PreviousBeat = null;
            voice.Beats[voice.Beats.Count - 1].NextBeat = null;
        }

        BarRules.Finish(bars);
    }

    /// <summary>The bars of every staff from the bar before the place to the bar after it.</summary>
    public static List<Bar> Neighbourhood(Score score, int first, int count)
    {
        int from = Math.Max(first - 1, 0);
        int to = Math.Min(first + count, score.MasterBars.Count - 1);
        return StavesOf(score).SelectMany(staff => Enumerable.Range(from, to - from + 1).Select(index => staff.Bars[index])).ToList();
    }

    /// <summary>"" when no note of the bars <paramref name="first"/> to <paramref name="last"/> and the bar after is tied to the note before it (such a tie would be cut).</summary>
    public static string CheckNoTies(Score score, int first, int last)
    {
        var bars = StavesOf(score).SelectMany(staff => Enumerable.Range(first, Math.Min(last + 1, score.MasterBars.Count - 1) - first + 1).Select(index => staff.Bars[index]));
        bool hasTie = bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Any(note => note.IsTieDestination);
        return hasTie ? TieProblem : "";
    }

    public static void Relink(Score score)
    {
        double start = 0;
        MasterBar? previous = null;
        for (int index = 0; index < score.MasterBars.Count; index++)
        {
            var masterBar = score.MasterBars[index];
            masterBar.Score = score;
            masterBar.Index = index;
            masterBar.PreviousMasterBar = previous;
            masterBar.NextMasterBar = null;
            if (previous is not null)
            {
                previous.NextMasterBar = masterBar;
            }

            masterBar.Start = start;
            start += masterBar.IsAnacrusis ? 0 : masterBar.CalculateDuration();
            previous = masterBar;
        }

        foreach (var staff in StavesOf(score))
        {
            Bar? previousBar = null;
            for (int index = 0; index < staff.Bars.Count; index++)
            {
                var bar = staff.Bars[index];
                bar.Staff = staff;
                bar.Index = index;
                bar.PreviousBar = previousBar;
                bar.NextBar = null;
                if (previousBar is not null)
                {
                    previousBar.NextBar = bar;
                }

                previousBar = bar;
            }
        }

        score.RebuildRepeatGroups();
    }
}

/// <summary>Adds empty bars (whole-bar rests, the time signature and key of the bar before) in every track, before a bar or at the end.</summary>
public sealed class InsertBarsCommand(int beforeBar, int count) : IEditCommand
{
    private int added;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => $"Insert {count} bar(s)";

    /// <summary>The bar number (0-based) the new bars go before; the bar count puts them at the end.</summary>
    public EditResult Apply(Score score)
    {
        if (score.MasterBars.Count == 0 || beforeBar < 0 || beforeBar > score.MasterBars.Count)
        {
            return EditResult.Refused("There is no such bar in this song.");
        }

        if (count < 1)
        {
            return EditResult.Refused("Insert at least one bar.");
        }

        string problem = beforeBar < score.MasterBars.Count ? BarLayout.CheckNoTies(score, beforeBar, beforeBar - 1) : "";
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        for (int step = 0; step < count; step++)
        {
            BarLayout.Put(score, beforeBar + step, NewColumn(score));
        }

        added = count;
        BarLayout.Relink(score);
        var newBars = BarLayout.StavesOf(score).SelectMany(staff => Enumerable.Range(beforeBar, count).Select(index => staff.Bars[index])).ToList();
        FillWithRests(newBars);
        BarLayout.Settle(score, beforeBar, count);
        return EditResult.Done(Enumerable.Range(beforeBar, count).ToList());
    }

    public void Undo(Score score)
    {
        for (int step = 0; step < added; step++)
        {
            BarLayout.Take(score, beforeBar);
        }

        BarLayout.Settle(score, beforeBar, 0);
    }

    /// <summary>An empty column whose bars copy clef and key from the bar before (the first bar when the new bars come first); the ids are the next free ones.</summary>
    private BarColumn NewColumn(Score score)
    {
        int referenceIndex = Math.Max(beforeBar - 1, 0);
        var reference = score.MasterBars[referenceIndex];
        var masterBar = new MasterBar { TimeSignatureNumerator = reference.TimeSignatureNumerator, TimeSignatureDenominator = reference.TimeSignatureDenominator };

        var allBars = ScoreFacts.AllBars(score).ToList();
        double nextBarId = allBars.Select(bar => bar.Id).DefaultIfEmpty(-1).Max() + 1;
        double nextVoiceId = allBars.SelectMany(bar => bar.Voices).Select(voice => voice.Id).DefaultIfEmpty(-1).Max() + 1;
        var bars = new List<Bar>();
        foreach (var staff in BarLayout.StavesOf(score))
        {
            var before = staff.Bars[referenceIndex];
            var bar = new Bar { Id = nextBarId++, Clef = before.Clef, ClefOttava = before.ClefOttava, KeySignature = before.KeySignature, KeySignatureType = before.KeySignatureType };
            for (int voiceIndex = 0; voiceIndex < before.Voices.Count; voiceIndex++)
            {
                bar.AddVoice(new Voice { Id = nextVoiceId++ });
            }

            bars.Add(bar);
        }

        return new BarColumn(masterBar, bars);
    }

    /// <summary>The first voice gets rests for the whole bar; the other voices get alphaTab's empty-voice beat, as an opened song has.</summary>
    private static void FillWithRests(List<Bar> bars)
    {
        foreach (var bar in bars)
        {
            foreach (var voice in bar.Voices)
            {
                if (voice.Index > 0)
                {
                    ScoreFacts.AddEmptyBeat(voice);
                    voice.Beats[0].Id = RhythmCommand.NextBeatId(voice);
                    continue;
                }

                foreach (var piece in BeatChunker.RestPieces((int)bar.MasterBar.CalculateDuration()))
                {
                    RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots);
                }
            }
        }
    }
}

/// <summary>Deletes the bars (0-based, ends included) in every track. A repeat sign goes with its bar, so a start must not be left without its end.</summary>
public class DeleteBarsCommand(int firstBar, int lastBar) : IEditCommand
{
    private List<BarColumn> removed = [];

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public virtual string Description => lastBar > firstBar ? "Delete bars" : "Delete bar";

    public EditResult Apply(Score score)
    {
        int last = Math.Min(lastBar, score.MasterBars.Count - 1);
        string problem = CheckRange(score, last);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        bool repeatsWereFine = OutputValidator.CheckRepeats(score).Length == 0;
        removed = Enumerable.Range(firstBar, last - firstBar + 1).Select(_ => BarLayout.Take(score, firstBar)).ToList();
        if (repeatsWereFine && OutputValidator.CheckRepeats(score).Length > 0)
        {
            Undo(score);
            return EditResult.Refused("A repeat start would be left without its end: delete the whole repeat.");
        }

        BarLayout.Settle(score, firstBar, 0);
        return EditResult.Done([firstBar]);
    }

    public void Undo(Score score)
    {
        for (int step = 0; step < removed.Count; step++)
        {
            BarLayout.Put(score, firstBar + step, removed[step]);
        }

        BarLayout.Settle(score, firstBar, removed.Count);
    }

    protected virtual string NoBarsProblem => "There is no such bar in this song.";

    private string CheckRange(Score score, int last)
    {
        if (firstBar < 0 || firstBar > last)
        {
            return NoBarsProblem;
        }

        if (last - firstBar + 1 >= score.MasterBars.Count)
        {
            return "A song needs at least one bar.";
        }

        return BarLayout.CheckNoTies(score, firstBar, last);
    }
}

/// <summary>Deletes the bars at the end of the song that hold no notes, in one step; at least one bar stays.</summary>
public sealed class TrimEmptyEndCommand : DeleteBarsCommand
{
    private TrimEmptyEndCommand(int firstEmptyBar) : base(firstEmptyBar, int.MaxValue)
    {
    }

    public override string Description => "Delete empty bars at the end";

    protected override string NoBarsProblem => "There are no empty bars at the end.";

    /// <summary>The command for the song as it is now; the empty end is read when this is called, so call it just before Apply.</summary>
    public static TrimEmptyEndCommand For(Score score)
    {
        int firstEmpty = score.MasterBars.Count;
        while (firstEmpty > 1 && IsEmpty(score, firstEmpty - 1))
        {
            firstEmpty--;
        }

        return new TrimEmptyEndCommand(firstEmpty);
    }

    private static bool IsEmpty(Score score, int barIndex) =>
        BarLayout.StavesOf(score).SelectMany(staff => staff.Bars[barIndex].Voices).SelectMany(voice => voice.Beats).All(beat => beat.Notes.Count == 0);
}
