using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Pitch;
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

    /// <summary>The sentence for a bar that is not in the song, with the bars it has (the same words as Play from bar's).</summary>
    public static string NoSuchBar(Score score) => score.MasterBars.Count switch
    {
        0 => "The song has no bars.",
        1 => "The song has only bar 1.",
        var count => $"The song has bars 1 to {count}.",
    };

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

    /// <summary>
    /// "" when no tie crosses an edge of the bars <paramref name="first"/> to <paramref name="last"/> (such a tie would be cut). For an insert before a bar
    /// there are no bars in between: <paramref name="first"/> is that bar and <paramref name="last"/> the bar before it.
    /// </summary>
    public static string CheckNoTies(Score score, int first, int last) => TiesCut(score, first, last).Count > 0 ? TieProblem : "";

    /// <summary>
    /// The tied notes that an edge of the bars <paramref name="first"/> to <paramref name="last"/> parts from the note before them, looked for in these
    /// bars and in the <paramref name="barsAfter"/> bars after them (more than one finds notes that are held over rest bars).
    /// </summary>
    public static List<Note> TiesCut(Score score, int first, int last, int barsAfter = 1)
    {
        int lastBar = Math.Min(last + barsAfter, score.MasterBars.Count - 1);
        var bars = StavesOf(score).SelectMany(staff => Enumerable.Range(first, lastBar - first + 1).Select(index => staff.Bars[index]));
        var tied = bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Where(note => note.IsTieDestination);
        return tied.Where(note => IsCut(note, first, last)).ToList();
    }

    /// <summary>
    /// Whether the tied note and the note it continues are on different sides of an edge. A tie with no known first note counts as cut in the bars up to
    /// the one after the edge.
    /// </summary>
    private static bool IsCut(Note note, int first, int last)
    {
        int SideOf(double barIndex) => barIndex < first ? -1 : barIndex <= last ? 0 : 1;
        double bar = note.Beat.Voice.Bar.Index;
        return note.TieOrigin is null ? bar <= last + 1 : SideOf(note.TieOrigin.Beat.Voice.Bar.Index) != SideOf(bar);
    }

    public static void Relink(Score score)
    {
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

        SetStarts(score);
        score.RebuildRepeatGroups();
    }

    /// <summary>
    /// The tick every bar starts at, as alphaTab sets it when it opens a file. A pickup bar is as long as its notes, so this is done again after they change.
    /// </summary>
    public static void SetStarts(Score score)
    {
        double start = 0;
        foreach (var masterBar in score.MasterBars)
        {
            masterBar.Start = start;
            start += masterBar.CalculateDuration();
        }
    }

    /// <summary>The tempo in effect where the bar starts (the song's tempo, changed by every tempo mark of the bars before it).</summary>
    public static double TempoBefore(Score score, int barIndex)
    {
        double tempo = score.Tempo;
        foreach (var masterBar in score.MasterBars.Take(barIndex))
        {
            tempo = BarInfoReader.TempoAtEnd(masterBar) ?? tempo;
        }

        return tempo;
    }

    /// <summary>Gives the bar a tempo mark at its start unless it sets one itself; returns the mark that was added, else null.</summary>
    public static Automation? KeepTempo(MasterBar masterBar, double tempo)
    {
        if (BarInfoReader.TempoSetAtStart(masterBar) is not null)
        {
            return null;
        }

        // Visible: alphaTab draws only the tempo marks that are, and a Guitar Pro file keeps the flag.
        var mark = new Automation { Type = AutomationType.Tempo, Value = tempo, RatioPosition = 0, IsLinear = false, IsVisible = true };
        masterBar.TempoAutomations.Insert(0, mark);
        return mark;
    }
}

/// <summary>
/// Adds empty bars (whole-bar rests, the time signature and key of the bar before) in every track, before a bar or at the end. A note held over that place
/// refuses it, unless <paramref name="cutsHeldNotes"/>: then its tie is taken off (<see cref="CutTies"/>). Commands that move the notes themselves keep the refusal.
/// </summary>
public sealed class InsertBarsCommand(int beforeBar, int count, bool cutsHeldNotes = false, bool isChosenByUser = false) : IEditCommand, ICarriesMarks
{
    /// <summary>
    /// For Split bar alone, which fills the new bar with the end of the bar before: a held note does not refuse it, and the caller links the bars
    /// when the new bar has its music (linking while it is empty would take the ties of the bar behind it away and work out their bends anew).
    /// </summary>
    internal bool LeavesTiesToCaller { get; init; }

    private int added;

    private LeadingMarks? leading;

    private NoteMarks? marks;

    private List<SimileWriter.WrittenOutBar> writtenOut = [];

    /// <summary>After Apply: the ties that were taken off where the bars went in; null when there were none to look for.</summary>
    internal CutTies? Cuts { get; private set; }

    /// <summary>The old first bar, when it got a repeat start sign because new bars went before it.</summary>
    private MasterBar? signedBar;

    /// <summary>The tempo marks the old first bar had, when bars went in before it; null when they did not.</summary>
    private List<Automation>? oldFirstTempos;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => count == 1 ? "Insert 1 bar" : $"Insert {count} bars";

    /// <summary>The bar number (0-based) the new bars go before; the bar count puts them at the end.</summary>
    public EditResult Apply(Score score)
    {
        if (score.MasterBars.Count == 0 || beforeBar < 0 || beforeBar > score.MasterBars.Count)
        {
            return EditResult.Refused(BarLayout.NoSuchBar(score));
        }

        if (count < 1)
        {
            return EditResult.Refused("Insert at least one bar.");
        }

        // A Guitar Pro file keeps the pickup flag of the first bar only, so a bar in front of a pickup bar would lose it on a save.
        if (beforeBar == 0 && score.MasterBars[0].IsAnacrusis)
        {
            return EditResult.Refused("The first bar is a pickup bar, so no bar can go before it: take the pickup off first (Bar menu, Pickup bar…, 0); its notes keep their place before bar 2.");
        }

        bool isInside = beforeBar < score.MasterBars.Count;
        string problem = isInside && !cutsHeldNotes && !LeavesTiesToCaller ? BarLayout.CheckNoTies(score, beforeBar, beforeBar - 1) : "";
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        marks = NoteMarks.Take(BarLayout.Neighbourhood(score, beforeBar, 0), keepsLinks: true);
        leading = LeadingMarks.Take(score, beforeBar - 1);
        writtenOut = SimileWriter.WriteOutForNewOrder(BarLayout.StavesOf(score), OrderWithNewBars(score.MasterBars.Count));
        Cuts = isInside && cutsHeldNotes ? CutTies.Release(score, beforeBar, beforeBar - 1) : null;
        signedBar = beforeBar == 0 ? RepeatSignCut.StartForFirstEnd(score) : null;

        // The next free ids are looked up once and counted up for each new bar and voice (a scan of the song for each new column is slow for many bars).
        var allBars = ScoreFacts.AllBars(score).ToList();
        double nextBarId = allBars.Select(bar => bar.Id).DefaultIfEmpty(-1).Max() + 1;
        double nextVoiceId = allBars.SelectMany(bar => bar.Voices).Select(voice => voice.Id).DefaultIfEmpty(-1).Max() + 1;
        double ending = EndingAround(score, beforeBar);
        for (int step = 0; step < count; step++)
        {
            var column = NewColumn(score, ref nextBarId, ref nextVoiceId);
            column.MasterBar.AlternateEndings = ending;
            BarLayout.Put(score, beforeBar + step, column);
        }

        added = count;
        oldFirstTempos = null;
        if (beforeBar == 0)
        {
            MoveTempoToNewFirstBar(score);
        }

        BarLayout.Relink(score);
        var newBars = BarLayout.StavesOf(score).SelectMany(staff => Enumerable.Range(beforeBar, count).Select(index => staff.Bars[index])).ToList();
        FillWithRests(newBars);
        if (!LeavesTiesToCaller)
        {
            BarLayout.Settle(score, beforeBar, count);
        }

        // When this is a step of another command, that one fills the new bars and judges the marks afterwards.
        string dropped = isChosenByUser ? JudgeMarksBefore(score) : "";
        string where = count == 1 ? "where the new bar went in" : "where the new bars went in";
        string message = string.Join(" ", new[] { Cuts?.Sentence(where) ?? "", dropped }.Where(part => part.Length > 0));
        return EditResult.Done(Enumerable.Range(beforeBar, count).ToList()) with { Message = message };
    }

    /// <summary>The ending that goes on over the place before this bar: the bars on both sides have it and no repeat ends there; 0 at an edge.</summary>
    internal static double EndingAround(Score score, int beforeBar)
    {
        var before = score.MasterBars.ElementAtOrDefault(beforeBar - 1);
        var after = score.MasterBars.ElementAtOrDefault(beforeBar);
        if (before is null || after is null || before.RepeatCount > 0)
        {
            return 0;
        }

        return before.AlternateEndings == after.AlternateEndings ? before.AlternateEndings : 0;
    }

    /// <summary>For a command that copies music into the new bars: the copy is made from notes that have their marks.</summary>
    internal void GiveBackMarksBefore() => leading!.GiveBack();

    /// <summary>
    /// Gives the bar before the new bars its slides and hammer-ons again and takes off those a Guitar Pro file cannot keep with what stands after it now;
    /// the sentence about these, or "". Call it when the new bars have their music.
    /// </summary>
    internal string JudgeMarksBefore(Score score)
    {
        leading!.GiveBack();
        BarLayout.Settle(score, beforeBar, added);
        string dropped = leading.TakeOffFar();
        BarLayout.Settle(score, beforeBar, added);
        NoteCommand.RefreshBars(BarLayout.Neighbourhood(score, beforeBar, added));
        return dropped;
    }

    public void Undo(Score score)
    {
        for (int step = 0; step < added; step++)
        {
            BarLayout.Take(score, beforeBar);
        }

        RestoreFirstTempos(score);
        if (signedBar is not null)
        {
            signedBar.IsRepeatStart = false;
        }

        // Written-out bars are finished again as they go back, so every bar needs its right number first.
        BarLayout.Relink(score);
        SimileWriter.PutBack(writtenOut);
        Cuts?.Undo();
        marks?.Restore();
        BarLayout.Settle(score, beforeBar, 0);
        marks?.RestoreAfterFinishing();
    }

    /// <summary>The bars of the song as they stand after the insert; null is a new bar.</summary>
    private List<int?> OrderWithNewBars(int barCount)
    {
        var order = Enumerable.Range(0, barCount).Select(index => (int?)index).ToList();
        order.InsertRange(beforeBar, Enumerable.Repeat((int?)null, count));
        return order;
    }

    /// <summary>
    /// The song's first tempo belongs to whatever bar comes first: the mark at the start of the old first bar moves to the new one, so a tempo typed there
    /// later holds for the old music too. A song without a mark gets one with its own tempo.
    /// </summary>
    private void MoveTempoToNewFirstBar(Score score)
    {
        var newFirst = score.MasterBars[0];
        var oldFirst = score.MasterBars[count];
        oldFirstTempos = oldFirst.TempoAutomations.ToList();
        foreach (var mark in oldFirstTempos.Where(mark => mark.RatioPosition <= 0))
        {
            oldFirst.TempoAutomations.Remove(mark);
            newFirst.TempoAutomations.Add(mark);
        }

        BarLayout.KeepTempo(newFirst, score.Tempo);
    }

    private void RestoreFirstTempos(Score score)
    {
        if (oldFirstTempos is null)
        {
            return;
        }

        var first = score.MasterBars[0];
        first.TempoAutomations.Clear();
        oldFirstTempos.ForEach(first.TempoAutomations.Add);
    }

    /// <summary>An empty column whose bars copy clef and key from the bar before (the first bar when the new bars come first); the ids are the next free ones.</summary>
    private BarColumn NewColumn(Score score, ref double nextBarId, ref double nextVoiceId)
    {
        int referenceIndex = Math.Max(beforeBar - 1, 0);
        var reference = score.MasterBars[referenceIndex];
        // Also what holds from bar to bar: the swing feel, free time and the C sign of the time signature.
        var masterBar = new MasterBar
        {
            TimeSignatureNumerator = reference.TimeSignatureNumerator,
            TimeSignatureDenominator = reference.TimeSignatureDenominator,
            TimeSignatureCommon = reference.TimeSignatureCommon,
            TripletFeel = reference.TripletFeel,
            IsFreeTime = reference.IsFreeTime,
        };
        BeamGroups.Copy(reference, masterBar);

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
    internal static void FillWithRests(List<Bar> bars)
    {
        if (bars.Count == 0)
        {
            return;
        }

        // One source for all the new beats: a scan of the song for each rest would make many new bars slow.
        var ids = new IdSource(bars[0].Staff.Track.Score);
        foreach (var bar in bars)
        {
            foreach (var voice in bar.Voices)
            {
                if (voice.Index > 0)
                {
                    ScoreFacts.AddEmptyBeat(voice);
                    voice.Beats[0].Id = ids.TakeBeatId();
                    continue;
                }

                foreach (var piece in BeatChunker.RestPieces((int)bar.MasterBar.CalculateDuration()))
                {
                    RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots, ids);
                }
            }
        }
    }
}

/// <summary>
/// Deletes the bars (0-based, ends included) in every track. A note held over an edge of these bars loses its tie (<see cref="CutTies"/>). A repeat sign goes
/// with its bar; no repeat may be left in half (<see cref="RepeatSignCut"/>).
/// Deleting every bar keeps the first one, cleared to one whole-bar rest in voice 1 of every track (the other voices empty) with its time signature, key and tempo.
/// The tempo, instrument, volume and pan in force at the end of the deleted bars are carried to the bar that follows them.
/// </summary>
public class DeleteBarsCommand(int firstBar, int lastBar) : IEditCommand, ICarriesMarks
{
    private List<BarColumn> removed = [];

    /// <summary>The first bar that is taken out: the first bar itself, unless every bar goes and bar 1 stays.</summary>
    private int removedFrom;

    /// <summary>The first bar as it was before it was cleared (when every bar was deleted), so Undo can put it back.</summary>
    private (List<(Voice Voice, List<Beat> Beats)> Voices, bool IsRepeatStart, double RepeatCount, double AlternateEndings, bool IsAnacrusis)? firstBarBefore;

    /// <summary>
    /// The automations of the beats in and next to the deleted bars, as they were. Finishing the bars after the first one is gone gives the bar that becomes the
    /// first an instrument automation of its own, which would stay on that bar after Undo, so Undo puts the lists back.
    /// </summary>
    private List<(Beat Beat, List<Automation> Automations)> automationsBefore = [];

    /// <summary>The tempo mark given to the bar after the deleted ones; null when none was needed.</summary>
    private (MasterBar MasterBar, Automation Mark)? addedTempo;

    private CarriedSounds? carriedSounds;

    /// <summary>The marks of the notes around the deleted bars: a slide or hammer-on into them loses its mark when no note is left to lead to.</summary>
    private NoteMarks? marks;

    /// <summary>The slides and hammer-ons of the bar before the deleted ones that led into them.</summary>
    private PartedJoins? edge;

    private CutTies? cuts;

    private List<SimileWriter.WrittenOutBar> writtenOut = [];

    /// <summary>The sustain pedal marks of the bars next to the cut (and of a cleared first bar) as they were.</summary>
    private List<(Bar Bar, List<SustainPedalMarker> Marks)> pedalsBefore = [];

    /// <summary>The slurs that led into the deleted bars: their last beat before the gap loses the mark.</summary>
    private List<Beat> cutSlurs = [];

    /// <summary>The bar that got the repeat start sign of a deleted bar; null when no sign moved.</summary>
    private MasterBar? signedBar;

    /// <summary>The endings taken off bars that stay, as their repeat end goes with the deleted bars.</summary>
    private List<(MasterBar MasterBar, double Endings)> takenEndings = [];

    /// <summary>The bar that got the ending mark of the deleted first bar of its ending; null when no mark moved.</summary>
    private MasterBar? markedEnding;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public virtual string Description => lastBar > firstBar ? "Delete bars" : "Delete bar";

    public EditResult Apply(Score score)
    {
        int last = Math.Min(lastBar, score.MasterBars.Count - 1);
        if (firstBar < 0 || firstBar > last)
        {
            return EditResult.Refused(NoBarsProblem(score));
        }

        var (repeatProblem, newStart) = RepeatSignCut.Plan(score, firstBar, last);
        if (repeatProblem.Length > 0)
        {
            return EditResult.Refused(repeatProblem);
        }

        var jumpsFailingBefore = JumpCheck.Problems(score).Select(jump => jump.Bar).ToHashSet();
        automationsBefore = BarLayout.Neighbourhood(score, firstBar, last - firstBar + 1)
            .SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).Select(beat => (beat, beat.Automations.ToList())).ToList();
        bool isEveryBar = firstBar == 0 && last == score.MasterBars.Count - 1;
        removedFrom = isEveryBar ? 1 : firstBar;
        firstBarBefore = null;
        addedTempo = null;
        carriedSounds = null;
        bool hasBarAfter = last < score.MasterBars.Count - 1;
        double tempoInForce = BarLayout.TempoBefore(score, last + 1);
        var soundsInForce = hasBarAfter ? CarriedSounds.Read(score, last + 1) : [];
        marks = NoteMarks.Take(BarLayout.Neighbourhood(score, firstBar, last - firstBar + 1), keepsLinks: true);
        var kept = Enumerable.Range(0, score.MasterBars.Count).Where(index => index < removedFrom || index > last).Select(index => (int?)index).ToList();
        writtenOut = SimileWriter.WriteOutForNewOrder(BarLayout.StavesOf(score), kept);
        cuts = CutTies.Release(score, firstBar, last);
        // When every bar goes, the bar before the deleted ones is the first one, which is cleared.
        edge = PartedJoins.OverTheEdge(isEveryBar || firstBar == 0 ? [] : BarLayout.StavesOf(score).Select(staff => staff.Bars[firstBar - 1]));
        cutSlurs = hasBarAfter && firstBar > 0 ? SlursIntoTheGap(score, last) : [];
        cutSlurs.ForEach(beat => beat.IsLegatoOrigin = false);
        signedBar = newStart;
        if (signedBar is not null)
        {
            signedBar.IsRepeatStart = true;
        }

        TakeOffEndings(score, last);
        HandOnEnding(score, last);
        MendPedals(score, last, isEveryBar);
        removed = Enumerable.Range(removedFrom, last - removedFrom + 1).Select(_ => BarLayout.Take(score, removedFrom)).ToList();
        if (isEveryBar)
        {
            ClearFirstBar(score);
        }

        if (hasBarAfter)
        {
            CarryTempo(score, tempoInForce);
            carriedSounds = CarriedSounds.Carry(score, removedFrom, soundsInForce);
        }

        // Judged before the bars are finished, which would join a mark to whatever note follows on the string.
        BarLayout.Relink(score);
        edge.JudgeOverTheEdge();
        BarLayout.Settle(score, removedFrom, 0);
        var sentences = new[] { DependentJumps(score, jumpsFailingBefore), cuts.Sentence("at the edge of the deleted bars"), LooseJoins.Sentence(edge.Count) };
        return new EditResult(true, string.Join(" ", sentences.Where(sentence => sentence.Length > 0)), [firstBar]);
    }

    /// <summary>
    /// The beats right before the deleted bars whose slur ends inside them. When the last deleted beat of the voice has a slur too, the slur goes on past the
    /// gap and stays.
    /// </summary>
    private List<Beat> SlursIntoTheGap(Score score, int last)
    {
        var slurs = new List<Beat>();
        foreach (var staff in BarLayout.StavesOf(score))
        {
            foreach (var voice in staff.Bars[firstBar - 1].Voices)
            {
                var before = voice.Beats.LastOrDefault();
                var lastDeleted = staff.Bars[last].Voices.ElementAtOrDefault((int)voice.Index)?.Beats.LastOrDefault();
                if (before is { IsLegatoOrigin: true } && lastDeleted?.IsLegatoOrigin != true)
                {
                    slurs.Add(before);
                }
            }
        }

        return slurs;
    }

    /// <summary>Run while the deleted bars are still there, as their marks say how the pedal stood.</summary>
    private void MendPedals(Score score, int last, bool isEveryBar)
    {
        pedalsBefore = [];
        foreach (var staff in BarLayout.StavesOf(score))
        {
            if (isEveryBar)
            {
                // Bar 1 stays and is cleared, so its pedal marks go too.
                RememberPedals(staff.Bars[0]);
                staff.Bars[0].SustainPedals.Clear();
                continue;
            }

            var isDown = PedalCuts.DownAtBarStarts(staff);
            bool wasLifted = PedalCuts.LiftsInBars(staff).AsSpan(firstBar, last + 1 - firstBar).Contains(true);
            var before = firstBar > 0 ? staff.Bars[firstBar - 1] : null;
            var after = last + 1 < staff.Bars.Count ? staff.Bars[last + 1] : null;
            RememberPedals(before);
            RememberPedals(after);
            PedalCuts.Mend(before, after, isDown[firstBar], isDown[last + 1], wasLifted);
        }
    }

    private void RememberPedals(Bar? bar)
    {
        if (bar is not null)
        {
            pedalsBefore.Add((bar, [.. bar.SustainPedals]));
        }
    }

    private void TakeOffEndings(Score score, int last)
    {
        var alone = RepeatSignCut.EndingsWithoutRepeat(RepeatSignCut.EndingRuns(score), masterBar => masterBar.Index < firstBar || masterBar.Index > last);
        takenEndings = alone.Select(masterBar => (masterBar, masterBar.AlternateEndings)).ToList();
        alone.ForEach(masterBar => masterBar.AlternateEndings = 0);
    }

    /// <summary>
    /// An ending has its mark on its first bar only. When that bar goes and the ending runs on to a repeat end behind the deleted bars, the mark
    /// moves to the first bar that stays; else the rest of the ending would play every time.
    /// </summary>
    private void HandOnEnding(Score score, int last)
    {
        markedEnding = null;
        var next = score.MasterBars.ElementAtOrDefault(last + 1);
        if (next is null || next.AlternateEndings != 0 || next.IsRepeatStart)
        {
            return;
        }

        var deleted = score.MasterBars.Skip(firstBar).Take(last - firstBar + 1).ToList();
        int marked = deleted.FindLastIndex(masterBar => masterBar.AlternateEndings != 0);
        bool endsInside = marked >= 0 && deleted.Skip(marked).Any(masterBar => masterBar.RepeatCount > 0);
        bool hasEndAhead = score.MasterBars.Skip(last + 1).TakeWhile(masterBar => !masterBar.IsRepeatStart).Any(masterBar => masterBar.RepeatCount > 0);
        if (marked < 0 || endsInside || !hasEndAhead)
        {
            return;
        }

        next.AlternateEndings = deleted[marked].AlternateEndings;
        markedEnding = next;
    }

    /// <summary>
    /// The bar after the deleted ones keeps the tempo it was played at. A bar that becomes the first one always shows it: a song without a mark plays at 120
    /// but shows no tempo.
    /// </summary>
    private void CarryTempo(Score score, double tempoInForce)
    {
        if (removedFrom > 0 && BarLayout.TempoBefore(score, removedFrom) == tempoInForce)
        {
            return;
        }

        var next = score.MasterBars[removedFrom];
        addedTempo = BarLayout.KeepTempo(next, tempoInForce) is { } mark ? (next, mark) : null;
    }

    /// <summary>
    /// The bar that is left when every bar goes: every voice of every track is emptied and voice 1 gets the rests of a whole bar. The repeat signs and endings
    /// go too, as the bars they belonged to are gone; the time signature, key and tempo stay with the bar.
    /// </summary>
    private void ClearFirstBar(Score score)
    {
        var masterBar = score.MasterBars[0];
        var bars = BarLayout.StavesOf(score).Select(staff => staff.Bars[0]).ToList();
        var voices = bars.SelectMany(bar => bar.Voices).ToList();
        firstBarBefore = (voices.Select(voice => (voice, voice.Beats.ToList())).ToList(), masterBar.IsRepeatStart, masterBar.RepeatCount, masterBar.AlternateEndings, masterBar.IsAnacrusis);
        voices.ForEach(voice => voice.Beats.Clear());
        // A pickup bar is as long as its music, which is gone now: it gets the rests of its time signature.
        masterBar.IsAnacrusis = false;
        InsertBarsCommand.FillWithRests(bars);
        masterBar.IsRepeatStart = false;
        masterBar.RepeatCount = 0;
        masterBar.AlternateEndings = 0;
        score.RebuildRepeatGroups();
    }

    /// <summary>The deleted bars took their markers with them: "" or one sentence naming the jumps that cannot be played any more (the bar numbers are those after the delete).</summary>
    private static string DependentJumps(Score score, HashSet<MasterBar> failingBefore)
    {
        var broken = JumpCheck.Problems(score).Where(jump => !failingBefore.Contains(jump.Bar)).Select(jump => jump.Text.TrimEnd('.')).ToList();
        return broken.Count == 0 ? "" : $"The marker went with the bar. These jumps now fail: {string.Join("; ", broken)}.";
    }

    public void Undo(Score score)
    {
        if (addedTempo is var (markedBar, mark))
        {
            markedBar.TempoAutomations.Remove(mark);
        }

        carriedSounds?.Undo(score);
        for (int step = 0; step < removed.Count; step++)
        {
            BarLayout.Put(score, removedFrom + step, removed[step]);
        }

        RestoreFirstBar(score);
        takenEndings.ForEach(taken => taken.MasterBar.AlternateEndings = taken.Endings);
        if (markedEnding is not null)
        {
            markedEnding.AlternateEndings = 0;
        }

        if (signedBar is not null)
        {
            signedBar.IsRepeatStart = false;
        }

        BarLayout.Relink(score);
        SimileWriter.PutBack(writtenOut);
        cuts?.Undo();
        edge?.Restore();
        marks?.Restore();
        cutSlurs.ForEach(beat => beat.IsLegatoOrigin = true);
        BarLayout.Settle(score, removedFrom, removed.Count);
        marks?.RestoreAfterFinishing();
        foreach (var (beat, automations) in automationsBefore)
        {
            beat.Automations.Clear();
            automations.ForEach(beat.Automations.Add);
        }

        foreach (var (bar, marks) in pedalsBefore)
        {
            bar.SustainPedals.Clear();
            marks.ForEach(bar.SustainPedals.Add);
        }
    }

    private void RestoreFirstBar(Score score)
    {
        if (firstBarBefore is null)
        {
            return;
        }

        var (voices, isRepeatStart, repeatCount, alternateEndings, isAnacrusis) = firstBarBefore.Value;
        foreach (var (voice, beats) in voices)
        {
            voice.Beats.Clear();
            beats.ForEach(voice.Beats.Add);
            RhythmCommand.Renumber(voice, 0);
        }

        var masterBar = score.MasterBars[0];
        masterBar.IsRepeatStart = isRepeatStart;
        masterBar.RepeatCount = repeatCount;
        masterBar.AlternateEndings = alternateEndings;
        masterBar.IsAnacrusis = isAnacrusis;
        score.RebuildRepeatGroups();
        firstBarBefore = null;
    }

    protected virtual string NoBarsProblem(Score score) => BarLayout.NoSuchBar(score);
}

/// <summary>Deletes the bars at the end of the song that hold no notes, in one step; at least one bar stays.</summary>
public sealed class TrimEmptyEndCommand : DeleteBarsCommand
{
    private TrimEmptyEndCommand(int firstEmptyBar) : base(firstEmptyBar, int.MaxValue)
    {
    }

    public override string Description => "Delete empty bars at the end";

    protected override string NoBarsProblem(Score score) => "There are no empty bars at the end.";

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

/// <summary>
/// Sets, replaces or removes (the bar takes the signature before it) the time signature at a bar, for every track. It
/// holds from that bar until the next bar with another signature. The music of every voice that has notes or rests in all bars of that run is laid
/// out again in the new bars (<see cref="ArrangeIntoBarsCommand"/>): notes keep their order, cross the new bar lines tied, and bars are added after the
/// run when the music is longer now. Every voice with music starts each bar with the others: silent, short and long bars are evened first and repeat-the-bar
/// signs written out (<see cref="SilentVoiceBars"/>); a bar with more notes than it can hold refuses the change. The whole change is refused when a
/// new bar line would cut a tuplet or a grace note. A note held over an edge of the run stays held, or is struck again and counted in the message. A voice
/// that cannot be laid out (voice 1 empty in a bar of the run, or all voices when the arranging is refused) stays as it is: rests at its end are cut short or added, and a voice with notes that is longer than the bar shows the red over-full mark.
/// </summary>
public sealed class TimeSignatureCommand : IStretchCommand, ICarriesMarks
{
    private const int MostBeats = 32;
    private HeldRunMarks? runMarks;
    private static readonly int[] Units = [1, 2, 4, 8, 16, 32];

    /// <summary>The ready choices of the editor; any other beats and unit (checked in Apply) is the custom choice.</summary>
    public static readonly IReadOnlyList<(int Beats, int Unit)> Presets = [(2, 4), (3, 4), (4, 4), (6, 8), (12, 8)];

    private readonly int barIndex;
    private readonly int beats;
    private readonly int unit;
    private readonly bool remove;
    private List<(MasterBar MasterBar, double Beats, double Unit, bool IsCommon)> oldSignatures = [];
    private List<(Voice Voice, List<Beat> Beats)> oldVoices = [];
    private ArrangeIntoBarsCommand? arrange;
    private SilentVoiceBars? silent;
    private Action? takeBackBeamGroups;
    private List<SimileWriter.WrittenOutBar> writtenOut = [];

    /// <summary>Takes the bars that became empty out again; null when none did.</summary>
    private DeleteBarsCommand? trim;

    /// <summary>The marks of the notes of the run and of the bar after it: rests added at the end of a bar take the tie off the next bar's first note.</summary>
    private NoteMarks? marks;

    public TimeSignatureCommand(int barIndex, int beats, int unit)
    {
        this.barIndex = barIndex;
        this.beats = beats;
        this.unit = unit;
    }

    private TimeSignatureCommand(int barIndex)
    {
        this.barIndex = barIndex;
        remove = true;
    }

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => remove ? "Remove time signature" : $"Set time signature {beats}/{unit}";

    int IStretchCommand.FirstBar => barIndex;

    public bool IsThereAlready { get; private set; }

    bool IStretchCommand.IsSamePlace(IEditCommand other) => other is TimeSignatureCommand command && command.barIndex == barIndex;

    object IStretchCommand.Chosen => (remove, beats, unit);

    /// <summary>The bar takes the time signature of the bar before it.</summary>
    public static TimeSignatureCommand Remove(int barIndex) => new(barIndex);

    public EditResult Apply(Score score)
    {
        IsThereAlready = false;
        if (barIndex < 0 || barIndex >= score.MasterBars.Count)
        {
            return EditResult.Refused(BarLayout.NoSuchBar(score));
        }

        if (remove && barIndex == 0)
        {
            return EditResult.Refused("The first bar needs a time signature.");
        }

        var source = remove ? score.MasterBars[barIndex - 1] : null;
        int newBeats = source is null ? beats : (int)source.TimeSignatureNumerator;
        int newUnit = source is null ? unit : (int)source.TimeSignatureDenominator;
        if (newBeats < 1 || newBeats > MostBeats || !Units.Contains(newUnit))
        {
            return EditResult.Refused($"A time signature has 1 to {MostBeats} beats of 1/1, 1/2, 1/4, 1/8, 1/16 or 1/32.");
        }

        var run = FindRun(score);
        bool HasNewSignature(MasterBar masterBar) => masterBar.TimeSignatureNumerator == newBeats && masterBar.TimeSignatureDenominator == newUnit;
        if (run.All(HasNewSignature))
        {
            IsThereAlready = true;
            return EditResult.Refused(remove ? $"Bar {barIndex + 1} has no time signature of its own." : $"Bar {barIndex + 1} has this time signature already.");
        }

        int newTicks = newBeats * BeatChunker.TicksPerWhole / newUnit;
        if (barIndex == 0 && BarRules.PickupLength(score) >= newTicks)
        {
            return EditResult.Refused($"The pickup bar is not shorter than a {newBeats}/{newUnit} bar: take the pickup off or make it shorter first.");
        }

        bool runsIntoLater = score.MasterBars.ElementAtOrDefault(barIndex + run.Count) is { } later && HasNewSignature(later);
        marks = NoteMarks.Take(BarLayout.Neighbourhood(score, barIndex, run.Count), keepsLinks: true);
        writtenOut = SimileWriter.WriteOutForLayout(BarLayout.StavesOf(score), barIndex, barIndex + run.Count - 1);
        // Silent and short bars get rests up to the length they have now, so this is measured before the signature changes.
        var barTicks = run.Select(masterBar => (int)BarRules.LengthOf(masterBar)).ToList();
        runMarks = null;
        var restMarks = HeldRunMarks.Take(BarLayout.StavesOf(score), barIndex, run.Count);
        silent = SilentVoiceBars.WithMusic(score, run);
        // Also filled before the change: a whole rest alone in its bar counts as long as the bar is when the bar is finished.
        string unevenProblem = silent.Fill(run, barTicks);
        if (unevenProblem.Length > 0)
        {
            TakeBackEvening();
            return EditResult.Refused(unevenProblem);
        }

        int emptyBefore = CountEmptyAtEnd(score, barIndex, barIndex + run.Count - 1);
        oldSignatures = run.Select(masterBar => (masterBar, masterBar.TimeSignatureNumerator, masterBar.TimeSignatureDenominator, masterBar.TimeSignatureCommon)).ToList();
        foreach (var masterBar in run)
        {
            masterBar.TimeSignatureNumerator = newBeats;
            masterBar.TimeSignatureDenominator = newUnit;
            masterBar.TimeSignatureCommon = false;
        }

        takeBackBeamGroups = BeamGroups.Give(score, run);
        BarLayout.Relink(score);
        var changedBars = run.Select(masterBar => (int)masterBar.Index).ToList();
        var (arrangeResult, cutsAGroup, arranged) = ArrangeRun(score, run);
        if (cutsAGroup)
        {
            RestoreSignatures();
        }

        if (!arrangeResult.Success)
        {
            silent.UndoFilling();
            BarRules.Finish(silent.FilledBars);
            SimileWriter.PutBack(writtenOut);
            writtenOut = [];
        }

        if (cutsAGroup)
        {
            BarLayout.Relink(score);
            silent.RecountVoices();
            return EditResult.Refused(arrangeResult.Message);
        }

        if (arrangeResult.Success)
        {
            changedBars = [.. changedBars.Union(arrangeResult.ChangedBars)];
        }

        // A voice that could not be arranged (or all of them, when the arranging was refused): rests are made again, and a voice with notes that is now
        // too long stays as it is: the red over-full mark shows it, as for an opened song.
        oldVoices = VoicesOf(run).Where(voice => !arranged.Contains(voice) && !voice.Bar.MasterBar.IsAnacrusis)
            .Select(voice => (voice, voice.Beats.ToList())).ToList();
        var ids = new IdSource(score);
        foreach (var (voice, _) in oldVoices)
        {
            FitVoice(voice, newTicks, ids);
        }

        BarLayout.Settle(score, barIndex, run.Count);
        if (arrangeResult.Success)
        {
            silent.EmptyRestBars(barIndex, run.Count + (arrange?.AddedBars ?? 0));
        }

        silent.RecountVoices();

        runMarks = restMarks;
        bool WasNotArranged(Staff staff, int voice) => !arranged.Any(laid => laid.Bar.Staff == staff && (int)laid.Index == voice);
        var saidOfMarks = restMarks.Place(run.Count + (arrange?.AddedBars ?? 0), staysInItsBar: WasNotArranged);

        trim = null;
        // The reason of the layout speaks of a selection and of nothing being changed, and here there is neither.
        string message = arrangeResult.Success
            ? $"{arrange?.LostLinksSentence} {arrange?.StruckSentence} {arrange?.MarksMessage}".Trim()
            : $"The notes stay where they were: they could not be laid out in {newBeats}/{newUnit} bars.";
        if (arrangeResult.Success)
        {
            string keptMessage = TakeOutNewEmptyBars(score, barIndex + run.Count - 1 + (arrange?.AddedBars ?? 0), emptyBefore);
            message = $"{message} {keptMessage}".Trim();
        }

        if (runsIntoLater)
        {
            int last = barIndex + score.MasterBars.Skip(barIndex).TakeWhile(HasNewSignature).Count();
            string signature = $"{newBeats}/{newUnit}";
            string sentence = StretchChoice.RunsOnSentence(barIndex, last, signature, $"{signature} stood at bar {barIndex + run.Count + 1}");
            message = $"{message} {sentence} A new time signature at bar {barIndex + 1} changes them all.".Trim();
        }

        message = string.Join(" ", saidOfMarks.Prepend(message).Where(sentence => sentence.Length > 0));
        var result = EditResult.Done(changedBars.Where(index => index < score.MasterBars.Count).ToList());
        return result with { Message = message };
    }

    private void RestoreSignatures()
    {
        takeBackBeamGroups?.Invoke();
        foreach (var (masterBar, oldBeats, oldUnit, isCommon) in oldSignatures)
        {
            masterBar.TimeSignatureNumerator = oldBeats;
            masterBar.TimeSignatureDenominator = oldUnit;
            masterBar.TimeSignatureCommon = isCommon;
        }
    }

    public void Undo(Score score)
    {
        trim?.Undo(score);
        trim = null;
        runMarks?.Undo();
        runMarks = null;
        RestoreSignatures();
        silent?.UndoEmptying();
        arrange?.Undo(score);
        arrange = null;
        foreach (var (voice, oldBeats) in oldVoices)
        {
            voice.Beats.Clear();
            foreach (var beat in oldBeats)
            {
                voice.Beats.Add(beat);
            }

            RhythmCommand.Renumber(voice, 0);
        }

        silent?.UndoFilling();
        SimileWriter.PutBack(writtenOut);
        marks?.Restore();

        BarLayout.Settle(score, barIndex, oldSignatures.Count);
        silent?.RecountVoices();
        marks?.RestoreAfterFinishing();
    }

    /// <summary>Takes the written-out bars and the evened bars back when the change is refused before the signature is set.</summary>
    private void TakeBackEvening()
    {
        silent!.UndoFilling();
        marks!.Restore();
        BarRules.Finish(silent.FilledBars.Distinct().ToList());
        silent.RecountVoices();
        SimileWriter.PutBack(writtenOut);
        marks.RestoreAfterFinishing();
    }

    /// <summary>
    /// The music got shorter: the bars at the end of the run (up to <paramref name="last"/>) that are empty only since this change go. A bar with something
    /// of its own stays, and every bar before it. Returns "" or the sentence that names that bar.
    /// </summary>
    private string TakeOutNewEmptyBars(Score score, int last, int emptyBefore)
    {
        int newEmptyBars = CountEmptyAtEnd(score, barIndex, last) - emptyBefore;
        int first = last + 1;
        string own = "";
        while (first > last + 1 - newEmptyBars && own.Length == 0)
        {
            own = OwnMarkOf(score, first - 1);
            first -= own.Length == 0 ? 1 : 0;
        }

        if (first <= last)
        {
            var delete = new DeleteBarsCommand(first, last);
            trim = delete.Apply(score).Success ? delete : null;
        }

        return own.Length == 0 ? "" : $"Bar {first} has {own} of its own, so it and the empty bars before it stay.";
    }

    private static int CountEmptyAtEnd(Score score, int first, int last)
    {
        int empty = 0;
        while (last - empty >= first && BarLayout.StavesOf(score).All(staff => HasNoNotes(staff.Bars[last - empty])))
        {
            empty++;
        }

        return empty;
    }

    // A dead slap has no notes but is heard, so a bar that holds one is not empty.
    private static bool HasNoNotes(Bar bar) => bar.Voices.SelectMany(voice => voice.Beats).All(LengthenIntoGapsCommand.HasNothingToPlay);

    /// <summary>"" when the bar carries nothing but rests, else what it carries (compared with the bar before it where a mark holds on).</summary>
    private static string OwnMarkOf(Score score, int index)
    {
        var masterBar = score.MasterBars[index];
        var before = score.MasterBars[Math.Max(index - 1, 0)];
        var bars = BarLayout.StavesOf(score).Select(staff => staff.Bars[index]).ToList();
        var beats = bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).ToList();
        var carried = new (bool IsThere, string Name)[]
        {
            (masterBar.Section is not null || !SectionMarker.Of(masterBar).IsEmpty, "a section marker or sign"),
            (masterBar.Directions?.Any() == true, "a jump or sign"),
            (masterBar.IsRepeatStart || masterBar.IsRepeatEnd || masterBar.AlternateEndings != 0, "a repeat or ending"),
            (masterBar.TempoAutomations.Count > 0, "a tempo change"),
            (masterBar.Fermata?.Keys().Any() == true, "a fermata"),
            (SetBarlineCommand.IsShownDouble(score, index), "a double line"),
            (masterBar.TripletFeel != before.TripletFeel || masterBar.IsFreeTime != before.IsFreeTime, "a swing or free time change"),
            (masterBar.KeySignature != before.KeySignature || masterBar.KeySignatureType != before.KeySignatureType, "a key change"),
            (bars.Any(bar => bar.PreviousBar is { } previous && previous.Clef != bar.Clef), "a clef change"),
            (bars.Any(bar => bar.SustainPedals.Count > 0), "a pedal mark"),
            (beats.Any(beat => beat.Text is not null || beat.ChordId is not null || beat.Lyrics is not null), "a text, chord name or lyrics"),
            (beats.Any(beat => beat.Automations.Count > 0), "a sound change"),
        };
        return carried.FirstOrDefault(mark => mark.IsThere).Name ?? "";
    }

    /// <summary>The master bars from the bar to the next bar with another time signature.</summary>
    private List<MasterBar> FindRun(Score score)
    {
        var first = score.MasterBars[barIndex];
        var run = new List<MasterBar> { first };
        foreach (var masterBar in score.MasterBars.Skip(barIndex + 1))
        {
            bool same = masterBar.TimeSignatureNumerator == first.TimeSignatureNumerator && masterBar.TimeSignatureDenominator == first.TimeSignatureDenominator;
            if (!same)
            {
                break;
            }

            run.Add(masterBar);
        }

        return run;
    }

    /// <summary>
    /// Lays the music of every voice that has notes or rests in all bars of the run into the new bars (<see cref="ArrangeIntoBarsCommand"/>): notes
    /// keep their order and cross the new bar lines tied; bars are added after the run when the music is longer now. Success with no change when no voice qualifies.
    /// Also says whether a tuplet or grace note refused it, and which voices of the run were laid out.
    /// </summary>
    private (EditResult Result, bool CutsAGroup, HashSet<Voice> Arranged) ArrangeRun(Score score, List<MasterBar> run)
    {
        arrange = null;
        var items = new List<SelectedItem>();
        foreach (var staff in BarLayout.StavesOf(score))
        {
            int voiceCount = staff.Bars[(int)run[0].Index].Voices.Count;
            var wholeVoices = Enumerable.Range(0, voiceCount).Where(voiceIndex => IsWholeRun(staff.Bars[(int)run[0].Index].Voices[voiceIndex], run));
            foreach (int voiceIndex in wholeVoices)
            {
                items.AddRange(run.Select(masterBar => new SelectedItem(new BeatPosition((int)staff.Track.Index, (int)staff.Index, (int)masterBar.Index, voiceIndex, 0), null)));
            }
        }

        if (items.Count == 0)
        {
            return (EditResult.Done([]), false, []);
        }

        var command = new ArrangeIntoBarsCommand(items) { FillsShortBars = false, KeepsRestMarks = false };
        var result = command.Apply(score);
        arrange = result.Success ? command : null;
        var arranged = result.Success
            ? items.Select(item => score.Tracks[item.Position.Track].Staves[item.Position.Staff].Bars[item.Position.Bar].Voices[item.Position.Voice]).ToHashSet()
            : [];
        return (result, command.CutsAGroup, arranged);
    }

    /// <summary>Whether the voice has notes or rests in every bar of the run (a voice that is empty in a bar cannot be laid out across the bars).</summary>
    private static bool IsWholeRun(Voice voice, List<MasterBar> run)
    {
        var staff = voice.Bar.Staff;
        return run.All(masterBar => staff.Bars[(int)masterBar.Index].Voices.ElementAtOrDefault((int)voice.Index) is { IsEmpty: false });
    }

    private static IEnumerable<Voice> VoicesOf(List<MasterBar> run) =>
        run.SelectMany(masterBar => BarLayout.StavesOf(masterBar.Score).Select(staff => staff.Bars[(int)masterBar.Index])).SelectMany(bar => bar.Voices).Where(voice => !voice.IsEmpty);

    private static bool IsRestsOnly(Voice voice) => voice.Beats.All(LengthenIntoGapsCommand.HasNothingToPlay);

    /// <summary>
    /// A voice of rests is made again for the new length; a voice with notes loses the rests at its end that no longer fit
    /// (a rest that reaches over the end is cut short) and gets rests at its end when the bar is longer now.
    /// </summary>
    internal static void FitVoice(Voice voice, int newTicks, IdSource ids)
    {
        if (IsRestsOnly(voice))
        {
            voice.Beats.Clear();
        }

        double length = BarRules.WrittenLength(voice);
        length = TrimRestsPastEnd(voice, newTicks, length, ids);
        int gap = newTicks - (int)Math.Round(length);
        foreach (var piece in BeatChunker.RestPieces(Math.Max(gap, 0)))
        {
            RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots, ids);
        }
    }

    /// <summary>Takes plain rests off the end of a voice while it is longer than the bar; returns the voice's length now. Notes are never touched.</summary>
    internal static double TrimRestsPastEnd(Voice voice, int newTicks, double length, IdSource ids)
    {
        while (voice.Beats.Count > 0 && length > newTicks)
        {
            var last = voice.Beats[voice.Beats.Count - 1];
            bool isPlainRest = LengthenIntoGapsCommand.HasNothingToPlay(last) && last.TupletNumerator <= 1 && last.TupletDenominator <= 1;
            if (!isPlainRest)
            {
                break;
            }

            double start = length - BarRules.WrittenLength(last);
            voice.Beats.RemoveAt(voice.Beats.Count - 1);
            length = start;
            if (start < newTicks)
            {
                // The rest reached over the bar's end: the part inside the bar stays as shorter rests.
                foreach (var piece in BeatChunker.RestPieces((int)Math.Round(newTicks - start)))
                {
                    RhythmCommand.InsertRest(voice, voice.Beats.Count, piece.Duration, piece.Dots, ids);
                }

                length = newTicks;
            }
        }

        return length;
    }
}

/// <summary>
/// Sets or removes (the bar takes the key before it) the key signature at a bar, for every track. It holds from that bar
/// until the next bar with another key. No pitch changes. A sign fixed on a note that only says what the old key says goes, so the new key names that note.
/// </summary>
public sealed class KeySignatureCommand : IStretchCommand
{
    private const int MostAccidentals = 7;

    private readonly int barIndex;
    private readonly MusicalKey key;
    private readonly bool isMinor;
    private readonly bool remove;
    private List<(MasterBar MasterBar, KeySignature Key, KeySignatureType Type)> oldMasterKeys = [];
    private List<(Bar Bar, KeySignature Key, KeySignatureType Type)> oldBarKeys = [];
    private List<(Note Note, NoteAccidentalMode Sign)> oldSigns = [];

    /// <summary>A major key and its relative minor are one key; <paramref name="isMinor"/> only says which one the bar shows.</summary>
    public KeySignatureCommand(int barIndex, MusicalKey key, bool isMinor = false)
    {
        this.barIndex = barIndex;
        this.key = key;
        this.isMinor = isMinor;
    }

    private KeySignatureCommand(int barIndex)
    {
        this.barIndex = barIndex;
        remove = true;
    }

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => remove ? "Remove key signature" : $"Set key {key.Text}";

    int IStretchCommand.FirstBar => barIndex;

    public bool IsThereAlready { get; private set; }

    /// <summary>The bar before which the key stops even when the bars after it have the same old key; null for no such bar.</summary>
    internal int? EndBar { get; init; }

    bool IStretchCommand.IsSamePlace(IEditCommand other) => other is KeySignatureCommand command && command.barIndex == barIndex;

    object IStretchCommand.Chosen => (remove, key, isMinor);

    /// <summary>The bar takes the key of the bar before it.</summary>
    public static KeySignatureCommand Remove(int barIndex) => new(barIndex);

    public EditResult Apply(Score score)
    {
        IsThereAlready = false;
        if (barIndex < 0 || barIndex >= score.MasterBars.Count)
        {
            return EditResult.Refused(BarLayout.NoSuchBar(score));
        }

        if (remove && barIndex == 0)
        {
            return EditResult.Refused("The first bar needs a key signature.");
        }

        if (Math.Abs(key.Signature) > MostAccidentals)
        {
            return EditResult.Refused($"A key has 0 to {MostAccidentals} sharps or flats.");
        }

        var source = remove ? score.MasterBars[barIndex - 1] : null;
        var newKey = source is null ? (KeySignature)key.Signature : source.KeySignature;
        var newType = source is null ? (isMinor ? KeySignatureType.Minor : KeySignatureType.Major) : source.KeySignatureType;
        var run = FindRun(score);
        bool HasNewKey(MasterBar masterBar) => masterBar.KeySignature == newKey && masterBar.KeySignatureType == newType;
        if (run.All(HasNewKey))
        {
            IsThereAlready = true;
            return EditResult.Refused($"Bar {barIndex + 1} has this key already.");
        }

        var bars = run.SelectMany(masterBar => BarLayout.StavesOf(score).Select(staff => staff.Bars[(int)masterBar.Index])).ToList();
        oldMasterKeys = run.Select(masterBar => (masterBar, masterBar.KeySignature, masterBar.KeySignatureType)).ToList();
        oldBarKeys = bars.Select(bar => (bar, bar.KeySignature, bar.KeySignatureType)).ToList();
        // Asked while the bars still have their old key.
        oldSigns = bars.SelectMany(SignsTheKeySays).ToList();
        oldSigns.ForEach(old => old.Note.AccidentalMode = NoteAccidentalMode.Default);
        bool runsIntoLater = score.MasterBars.ElementAtOrDefault(barIndex + run.Count) is { } later && HasNewKey(later);
        run.ForEach(masterBar => (masterBar.KeySignature, masterBar.KeySignatureType) = (newKey, newType));
        bars.ForEach(bar => (bar.KeySignature, bar.KeySignatureType) = (newKey, newType));
        var result = EditResult.Done(run.Select(masterBar => (int)masterBar.Index).ToList());
        if (!runsIntoLater)
        {
            return result;
        }

        int last = barIndex + score.MasterBars.Skip(barIndex).TakeWhile(HasNewKey).Count();
        string name = NameOf(newKey, newType);
        string sentence = StretchChoice.RunsOnSentence(barIndex, last, name, $"{name} stood at bar {barIndex + run.Count + 1}");
        return result with { Message = $"{sentence} A new key at bar {barIndex + 1} changes them all." };
    }

    /// <summary>"G major", "E minor".</summary>
    private static string NameOf(KeySignature signature, KeySignatureType type) => type == KeySignatureType.Minor
        ? $"{KeyNames.MinorName((int)signature)[..^1]} minor"
        : $"{KeyNames.MajorName((int)signature)} major";

    public void Undo(Score score)
    {
        oldMasterKeys.ForEach(old => (old.MasterBar.KeySignature, old.MasterBar.KeySignatureType) = (old.Key, old.Type));
        oldBarKeys.ForEach(old => (old.Bar.KeySignature, old.Bar.KeySignatureType) = (old.Key, old.Type));
        oldSigns.ForEach(old => old.Note.AccidentalMode = old.Sign);
    }

    /// <summary>
    /// The notes of the bar whose fixed sign gives the name the staff's key gives by itself. A file that stores note names fixes such a sign on every note.
    /// A hidden sign stays.
    /// </summary>
    private static IEnumerable<(Note Note, NoteAccidentalMode Sign)> SignsTheKeySays(Bar bar)
    {
        var key = WrittenKeySignature.Shown(bar);
        return bar.Voices.SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes)
            .Where(note => !note.IsPercussion && note.AccidentalMode is not (NoteAccidentalMode.Default or NoteAccidentalMode.ForceNone))
            .Where(note => SaysOnlyTheKey(note, key))
            .Select(note => (note, note.AccidentalMode));
    }

    private static bool SaysOnlyTheKey(Note note, KeySignature key)
    {
        int pitch = (int)note.DisplayValueWithoutBend;
        int pitchClass = ((pitch % MusicLimits.SemitonesPerOctave) + MusicLimits.SemitonesPerOctave) % MusicLimits.SemitonesPerOctave;
        return WrittenNoteNames.Spell(pitchClass, key, note.AccidentalMode) == WrittenNoteNames.Spell(pitchClass, key, NoteAccidentalMode.Default);
    }

    /// <summary>The master bars from the bar to the next bar with another key, or to <see cref="EndBar"/>.</summary>
    private List<MasterBar> FindRun(Score score)
    {
        var first = score.MasterBars[barIndex];
        return score.MasterBars.Take(EndBar ?? score.MasterBars.Count).Skip(barIndex)
            .TakeWhile(masterBar => masterBar.KeySignature == first.KeySignature && masterBar.KeySignatureType == first.KeySignatureType).ToList();
    }
}

/// <summary>
/// Sets the tempo a bar starts with, in beats per minute (a quarter note), replacing the tempo that bar started with; <see cref="Remove"/> takes it off, so the bar plays
/// the tempo of the bar before ("Same as the bar before"). The first bar always has a tempo, so it can be changed but not removed. The score, the piano roll, the Tempo
/// window, the ramp and the list of tempo changes all set tempos through this one command. With a <paramref name="ratioPosition"/> above 0 (the list of
/// tempo changes) it changes or takes off the tempo that stands at that place inside the bar; it never puts a new one there. With a
/// <paramref name="repeatedTempo"/> (the Tempo window and the ramp) the later marks that only write that old tempo again are taken off too
/// (<see cref="TempoRepeats"/>).
/// </summary>
public sealed class TempoCommand(int barIndex, double? beatsPerMinute, double ratioPosition = 0, bool keepsWord = true, double? repeatedTempo = null) : IEditCommand
{
    public const double LowestTempo = 20;
    public const double HighestTempo = 400;
    private const int Decimals = 2;

    private List<Automation> oldMarks = [];
    private readonly List<(MasterBar MasterBar, List<Automation> Marks)> followedMarks = [];

    private const double SamePlace = 1e-9;

    /// <summary>Takes the tempo off the start of the bar ("Same as the bar before") or off a place inside it; the first bar keeps the one it starts with.</summary>
    public static TempoCommand Remove(int barIndex, double ratioPosition = 0) => new(barIndex, null, ratioPosition);

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => beatsPerMinute is { } tempo
        ? $"Set tempo {tempo.ToString(EditorSidePanel.TempoFormat, CultureInfo.InvariantCulture)}"
        : "Remove tempo";

    public EditResult Apply(Score score)
    {
        if (barIndex < 0 || barIndex >= score.MasterBars.Count)
        {
            return EditResult.Refused(BarLayout.NoSuchBar(score));
        }

        var masterBar = score.MasterBars[barIndex];
        var marks = masterBar.TempoAutomations.Where(IsAtThePlace).ToList();
        string problem = beatsPerMinute is { } tempo ? CheckTempo(tempo) : CheckRemove(masterBar, marks.Count);
        if (problem.Length == 0 && ratioPosition > 0 && marks.Count == 0)
        {
            problem = NoChangeThere;
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        oldMarks = masterBar.TempoAutomations.ToList();
        // The new mark takes the old one's turn in the list; a start mark that is new comes first.
        int turn = ratioPosition > 0 ? (int)masterBar.TempoAutomations.IndexOf(marks[0]) : 0;
        marks.ForEach(mark => masterBar.TempoAutomations.Remove(mark));
        if (beatsPerMinute is { } newTempo)
        {
            // Visible: alphaTab draws only the tempo marks that are, and a Guitar Pro file keeps the flag.
            var mark = new Automation { Type = AutomationType.Tempo, Value = newTempo, RatioPosition = Math.Max(0, ratioPosition), IsLinear = false, IsVisible = true };
            // A word such as Allegro stands beside the number and stays with the new one.
            if (keepsWord && marks.Count > 0)
            {
                mark.Text = marks[^1].Text;
            }

            masterBar.TempoAutomations.Insert(turn, mark);
        }

        return EditResult.Done([barIndex, .. TakeOffRepeats(score)]);
    }

    /// <summary>Takes the marks that only write the old tempo again off the later bars, so these follow the new one. Returns their bars.</summary>
    private List<int> TakeOffRepeats(Score score)
    {
        followedMarks.Clear();
        if (repeatedTempo is not { } oldTempo || beatsPerMinute is not { } newTempo)
        {
            return [];
        }

        var followed = TempoRepeats.Followed(score, barIndex, oldTempo, newTempo);
        foreach (int index in followed)
        {
            var masterBar = score.MasterBars[index];
            followedMarks.Add((masterBar, masterBar.TempoAutomations.ToList()));
            masterBar.TempoAutomations.Where(TempoRepeats.IsAtStart).ToList().ForEach(mark => masterBar.TempoAutomations.Remove(mark));
        }

        return followed;
    }

    private static string CheckTempo(double tempo)
    {
        if (tempo < LowestTempo || tempo > HighestTempo)
        {
            return $"A tempo goes from {LowestTempo} to {HighestTempo} beats per minute.";
        }

        return Math.Round(tempo, Decimals) != tempo ? $"A tempo has at most {Decimals} decimals." : "";
    }

    private bool IsAtThePlace(Automation mark) =>
        ratioPosition > 0 ? Math.Abs(mark.RatioPosition - ratioPosition) < SamePlace : mark.RatioPosition <= 0;

    private string NoChangeThere => $"Bar {barIndex + 1} has no tempo change at that place.";

    private string CheckRemove(MasterBar masterBar, int markCount)
    {
        if (ratioPosition > 0)
        {
            return "";
        }

        if (barIndex == 0)
        {
            return "The first bar needs a tempo: type another tempo to change it.";
        }

        if (markCount > 0)
        {
            return "";
        }

        return HasChangeInside(masterBar)
            ? $"Bar {barIndex + 1} changes its tempo inside the bar. Use Tools > Tempo changes… to change or remove it."
            : $"Bar {barIndex + 1} has no tempo change: it plays the tempo of the bar before already.";
    }

    /// <summary>True when a tempo stands in the middle of the bar.</summary>
    internal static bool HasChangeInside(MasterBar masterBar) => masterBar.TempoAutomations.Any(mark => mark.RatioPosition > 0 && mark.Value > 0);

    public void Undo(Score score)
    {
        var masterBar = score.MasterBars[barIndex];
        masterBar.TempoAutomations.Clear();
        oldMarks.ForEach(mark => masterBar.TempoAutomations.Add(mark));
        foreach (var (followed, marks) in followedMarks)
        {
            followed.TempoAutomations.Clear();
            marks.ForEach(mark => followed.TempoAutomations.Add(mark));
        }
    }
}

/// <summary>The repeat signs and endings of every bar, kept so a refused or undone change puts them back.</summary>
internal sealed class RepeatSnapshot
{
    private const int MostPasses = 8;

    private readonly List<(MasterBar MasterBar, bool IsStart, double Count, double Endings)> saved;
    private readonly HashSet<(RepeatFault Kind, int Bar)> faultsBefore;

    /// <summary>What can be wrong with the repeats of a song. The sentence holds the play count, so faults are told apart by kind and bar.</summary>
    private enum RepeatFault
    {
        StartWithoutEnd,
        Crossed,
        EndingWithoutEnd,
        PassNotPlayed,
    }

    private sealed record Fault(RepeatFault Kind, int Bar, string Sentence);

    public RepeatSnapshot(Score score)
    {
        saved = score.MasterBars.Select(masterBar => (masterBar, masterBar.IsRepeatStart, masterBar.RepeatCount, masterBar.AlternateEndings)).ToList();
        faultsBefore = Check(score).Select(fault => (fault.Kind, fault.Bar)).ToHashSet();
    }

    public static bool IsPassMask(int passes) => passes >= 0 && passes < 1 << MostPasses;

    public void Restore(Score score)
    {
        saved.ForEach(old => (old.MasterBar.IsRepeatStart, old.MasterBar.RepeatCount, old.MasterBar.AlternateEndings) = (old.IsStart, old.Count, old.Endings));
        BarLayout.Relink(score);
    }

    /// <summary>Links the repeat groups again and checks the repeats; a change that makes a new problem is taken back.</summary>
    public EditResult Finish(Score score, IReadOnlyList<int> changedBars)
    {
        BarLayout.Relink(score);
        var made = Check(score).FirstOrDefault(fault => !faultsBefore.Contains((fault.Kind, fault.Bar)));
        if (made is null)
        {
            return EditResult.Done(changedBars);
        }

        Restore(score);
        return EditResult.Refused(made.Sentence);
    }

    private static List<Fault> Check(Score score)
    {
        var faults = new List<Fault>();
        string signs = OutputValidator.CheckRepeatSigns(score);
        if (signs.Length > 0)
        {
            // One sentence for the whole song, so it names no bar.
            faults.Add(new Fault(RepeatFault.StartWithoutEnd, 0, signs));
        }

        faults.AddRange(CheckCrossed(score.MasterBars));
        faults.AddRange(Enumerable.Range(0, score.MasterBars.Count).Where(index => score.MasterBars[index].AlternateEndings != 0)
            .Select(index => CheckEnding(score.MasterBars, index)).OfType<Fault>());
        return faults;
    }

    /// <summary>
    /// Repeats may sit inside each other (the format and the player keep them as nested), but they may not cross: a repeat start inside the later bars of an
    /// ending would open a repeat in the middle of another one.
    /// </summary>
    private static IEnumerable<Fault> CheckCrossed(IList<MasterBar> bars)
    {
        int endingStart = -1;
        for (int index = 0; index < bars.Count; index++)
        {
            bool inEnding = bars[index].AlternateEndings != 0;
            endingStart = inEnding ? (endingStart < 0 ? index : endingStart) : -1;
            if (inEnding && index > endingStart && bars[index].IsRepeatStart)
            {
                string sentence = $"The repeat that starts at bar {index + 1} begins inside the ending at bar {endingStart + 1}, so the repeats cross. Move the repeat start out of the ending.";
                yield return new Fault(RepeatFault.Crossed, index, sentence);
            }
        }
    }

    /// <summary>Each bar with an ending needs a repeat end of its repeat, and every pass it names must be played by that repeat.</summary>
    private static Fault? CheckEnding(IList<MasterBar> bars, int index)
    {
        int end = OwnEnd(bars, index);
        if (end < 0)
        {
            return new Fault(RepeatFault.EndingWithoutEnd, index, $"The ending at bar {index + 1} needs a repeat end after it.");
        }

        int highestPass = HighestPass(bars[index].AlternateEndings);
        return highestPass > bars[end].RepeatCount
            ? new Fault(RepeatFault.PassNotPlayed, index, $"The ending at bar {index + 1} plays on pass {highestPass}, but the repeat plays only {bars[end].RepeatCount} times.")
            : null;
    }

    public static int HighestPass(double passes) => (int)Math.Log2(passes) + 1;

    /// <summary>The bar with the repeat end that the ending in this bar belongs to; -1 when there is none.</summary>
    public static int OwnEnd(IList<MasterBar> bars, int index)
    {
        int before = EndBefore(bars, index);
        if (before >= 0)
        {
            return before;
        }

        for (int later = index; later < bars.Count; later++)
        {
            if (bars[later].IsRepeatEnd)
            {
                return later;
            }
        }

        return -1;
    }

    /// <summary>
    /// The one rule for an ending that follows its repeat: an ending for a later time that starts right after a repeat end belongs to that repeat,
    /// and so do the bars that carry it on. Returns the bar of that repeat end, or -1.
    /// </summary>
    public static int EndBefore(IList<MasterBar> bars, int index)
    {
        for (int later = index; later > 0 && IsLaterEnding(bars[later]); later--)
        {
            if (bars[later - 1].IsRepeatEnd)
            {
                return later - 1;
            }
        }

        return -1;
    }

    /// <summary>All the repeat ends of the repeat that this end belongs to: they are joined by endings for later times.</summary>
    public static List<int> EndsOfSameRepeat(IList<MasterBar> bars, int end)
    {
        var ends = Enumerable.Range(0, bars.Count).Where(index => bars[index].IsRepeatEnd).ToList();
        int first = ends.IndexOf(end);
        int last = first;
        while (first > 0 && IsSameRepeat(bars, ends[first - 1], ends[first]))
        {
            first--;
        }

        while (last < ends.Count - 1 && IsSameRepeat(bars, ends[last], ends[last + 1]))
        {
            last++;
        }

        return ends.GetRange(first, last - first + 1);
    }

    private static bool IsSameRepeat(IList<MasterBar> bars, int end, int nextEnd)
    {
        var between = bars.Skip(end + 1).Take(nextEnd - end).ToList();
        bool opensAnother = between.Any(masterBar => masterBar.IsRepeatStart || ((int)masterBar.AlternateEndings & 1) != 0);
        if (opensAnother || !IsLaterEnding(between[0]))
        {
            return false;
        }

        // An ending marked on its first bar only holds up to its sign; that sign is then followed by the next ending.
        bool isMarkedThroughout = between.All(masterBar => masterBar.AlternateEndings != 0);
        return isMarkedThroughout || (nextEnd + 1 < bars.Count && IsLaterEnding(bars[nextEnd + 1]));
    }

    /// <summary>An ending that is not played the first time and does not start a repeat of its own.</summary>
    private static bool IsLaterEnding(MasterBar masterBar) =>
        masterBar.AlternateEndings != 0 && ((int)masterBar.AlternateEndings & 1) == 0 && !masterBar.IsRepeatStart;
}

/// <summary>Adds or removes a repeat start sign or a repeat end sign (with its play count, 2 to 99) on a bar.</summary>
public sealed class RepeatCommand : IEditCommand
{
    public const int LowestCount = 2;
    public const int HighestCount = 99;

    private readonly int barIndex;
    private readonly bool isStartSign;
    private readonly int playCount;
    private RepeatSnapshot? snapshot;

    /// <summary>True for a count that is moved from another sign: the song had it, so the 2 to 99 of a typed number does not apply.</summary>
    private bool IsCarried { get; init; }

    private RepeatCommand(int barIndex, bool isStartSign, int playCount)
    {
        this.barIndex = barIndex;
        this.isStartSign = isStartSign;
        this.playCount = playCount;
    }

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => isStartSign
        ? (playCount > 0 ? "Set repeat start" : "Remove repeat start")
        : (playCount > 0 ? $"Set repeat end, play {playCount} times" : "Remove repeat end");

    /// <summary>Puts the repeat start sign on the bar or takes it away.</summary>
    public static RepeatCommand Start(int barIndex, bool isSet) => new(barIndex, true, isSet ? 1 : 0);

    /// <summary>Puts the repeat end sign on the bar with the number of times the repeat plays (2 to 99), or takes it away with 0.</summary>
    public static RepeatCommand End(int barIndex, int playCount) => new(barIndex, false, playCount);

    /// <summary>Puts a repeat end that was on another bar on this one, with the count it had there.</summary>
    internal static RepeatCommand CarriedEnd(int barIndex, int playCount) => new(barIndex, false, playCount) { IsCarried = true };

    public EditResult Apply(Score score)
    {
        if (barIndex < 0 || barIndex >= score.MasterBars.Count)
        {
            return EditResult.Refused(BarLayout.NoSuchBar(score));
        }

        if (!isStartSign && !IsCarried && playCount != 0 && (playCount < LowestCount || playCount > HighestCount))
        {
            return EditResult.Refused($"A repeat plays {LowestCount} to {HighestCount} times.");
        }

        snapshot = new RepeatSnapshot(score);
        var masterBar = score.MasterBars[barIndex];
        if (isStartSign)
        {
            masterBar.IsRepeatStart = playCount > 0;
        }
        else
        {
            masterBar.RepeatCount = playCount;
        }

        return snapshot.Finish(score, [barIndex]);
    }

    public void Undo(Score score) => snapshot!.Restore(score);
}

/// <summary>
/// Sets the alternate ending of the bars from <paramref name="firstBar"/> to <paramref name="lastBar"/> (0-based, ends
/// included). <paramref name="passes"/> is the passes that play it, one bit per pass (1 = first time, 2 = second time,
/// 3 = both, up to 8 passes); 0 takes the ending away. The repeat end sign is set apart (RepeatCommand), but its play count is
/// raised to the highest pass the ending names, on every end of the same repeat.
/// </summary>
public sealed class EndingCommand(int firstBar, int lastBar, int passes) : IEditCommand
{
    private RepeatSnapshot? snapshot;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => passes > 0 ? "Set alternate ending" : "Remove alternate ending";

    public EditResult Apply(Score score)
    {
        if (firstBar < 0 || firstBar > lastBar || lastBar >= score.MasterBars.Count)
        {
            return EditResult.Refused(BarLayout.NoSuchBar(score));
        }

        if (!RepeatSnapshot.IsPassMask(passes))
        {
            return EditResult.Refused("An alternate ending plays on passes 1 to 8.");
        }

        snapshot = new RepeatSnapshot(score);
        for (int index = firstBar; index <= lastBar; index++)
        {
            score.MasterBars[index].AlternateEndings = passes;
        }

        string problem = passes > 0 ? PlaceProblem(score) : "";
        if (problem.Length > 0)
        {
            snapshot.Restore(score);
            return EditResult.Refused(problem);
        }

        if (passes > 0)
        {
            RaisePlayCounts(score.MasterBars);
        }

        return snapshot.Finish(score, Enumerable.Range(firstBar, lastBar - firstBar + 1).ToList());
    }

    public void Undo(Score score) => snapshot!.Restore(score);

    /// <summary>A count is only ever raised, so one above 99 that came with the song stays.</summary>
    private void RaisePlayCounts(IList<MasterBar> bars)
    {
        int ownEnd = RepeatSnapshot.OwnEnd(bars, firstBar);
        if (ownEnd < 0)
        {
            return;
        }

        foreach (int end in RepeatSnapshot.EndsOfSameRepeat(bars, ownEnd))
        {
            bars[end].RepeatCount = Math.Max((int)bars[end].RepeatCount, RepeatSnapshot.HighestPass(passes));
        }
    }

    /// <summary>
    /// Why the first marked bar cannot start an ending, or "": it follows the end of its repeat, or the repeat end it leads to belongs to a repeat that
    /// has begun by then. Asked here and not of every song, because an opened song is read as it is.
    /// </summary>
    private string PlaceProblem(Score score)
    {
        if (RepeatSnapshot.EndBefore(score.MasterBars, firstBar) >= 0)
        {
            return "";
        }

        var fromFirst = score.MasterBars.Skip(firstBar).ToList();
        int end = fromFirst.FindIndex(masterBar => masterBar.IsRepeatEnd);
        if (end < 0)
        {
            return $"The ending at bar {firstBar + 1} needs a repeat end after it.";
        }

        bool startsLater = fromFirst.Take(end + 1).Skip(1).Any(masterBar => masterBar.IsRepeatStart);
        string kind = (passes & 1) != 0 ? "a first ending" : "an ending";
        return startsLater ? $"Bar {firstBar + 1} is in no repeat, so it cannot be {kind}." : "";
    }
}
