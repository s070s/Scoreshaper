using AlphaTab.Model;
using AlphaTab.Rendering.Utils;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Copy voice to: in the bars <paramref name="firstBar"/> to <paramref name="lastBar"/> (0-based, both included) of one staff, voice <paramref name="fromVoice"/> is copied
/// over voice <paramref name="toVoice"/> (1 to 4), which keeps nothing of what it held; or, with <paramref name="swap"/>, the two voices change places. A bar where
/// the voice to copy has no music is left as it is; a voice the bar does not have yet is made with rests first. The copy keeps its notes and marks (a tie to a note
/// outside the bars is dropped, as a tie with no note before it always is); text, chord names and tempo marks of the beats stay with the original. Undo puts both voices back as they were.
/// </summary>
public sealed class CopyVoiceCommand(int track, int staff, int firstBar, int lastBar, int fromVoice, int toVoice, bool swap) : IEditCommand
{
    internal const string OneVoiceChosen = "Choose two different voices.";

    private readonly List<(Voice Voice, List<Beat> Beats)> saved = [];
    private List<AddVoiceCommand> addedVoices = [];
    private List<Bar> changedBars = [];
    private List<(Beat Beat, List<Automation> Automations)> automations = [];
    private NoteMarks? marks;
    private CutTies? ties;
    private List<(Beat Beat, BeamDirection? Stem, bool IsTurned)> stems = [];
    private HeldChanges? heldChanges;
    private readonly List<Beat> cutSlurs = [];

    public string Description => swap ? "Swap voices" : "Copy voice";

    public EditResult Apply(Score score)
    {
        saved.Clear();
        addedVoices = [];
        changedBars = [];
        automations = [];
        ties = null;
        stems = [];
        heldChanges = null;
        cutSlurs.Clear();
        string problem = CheckChoice();
        var bars = BarsOf(score);
        if (problem.Length == 0 && bars.Count == 0)
        {
            problem = "Select the bars first.";
        }

        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        int from = fromVoice - 1;
        int to = toVoice - 1;
        var worked = bars.Where(bar => VoiceSlots.Exists(bar, from) || (swap && VoiceSlots.Exists(bar, to))).ToList();
        if (worked.Count == 0)
        {
            return EditResult.Refused(swap ? $"The bars have neither voice {fromVoice} nor voice {toVoice}." : $"The bars have no voice {fromVoice} to copy.");
        }

        marks = NoteMarks.Take(worked);
        var ensured = VoiceSlots.Ensure(score, worked, Math.Max(from, to), new IdSource(score), out problem);
        if (ensured is null)
        {
            return EditResult.Refused(problem);
        }

        addedVoices = ensured;
        changedBars = worked;
        var faults = BarFaults.Of(worked);
        var lengths = LengthsAfter(worked, from, to);
        foreach (var (voice, length) in lengths)
        {
            faults.Allow(voice, length - BarRules.LengthOf(voice.Bar.MasterBar));
        }

        saved.AddRange(worked.SelectMany(bar => new[] { bar.Voices[from], bar.Voices[to] }).Select(voice => (voice, VoiceSlots.Beats(voice))));
        automations = VoiceSlots.CaptureAutomations(worked);
        var oldStart = VoiceSlots.StartBeat(worked);
        heldChanges = HeldChanges.Take(worked);
        // The voice written over goes, and in a swap both voices change their number.
        ties = CutTies.ReleaseAround([.. worked.SelectMany(bar => swap ? new[] { bar.Voices[from], bar.Voices[to] } : [bar.Voices[to]])]);
        if (swap)
        {
            stems = VoiceSlots.TakeOffStems([.. worked.SelectMany(bar => bar.Voices[from].Beats.Concat(bar.Voices[to].Beats))]);
            Swap(worked, from, to);
        }
        else
        {
            Copy(score, worked, from, to);
        }

        CutSlursAtTheEnds(worked, swap ? [from, to] : [to]);
        VoiceSlots.HandOverStart(oldStart, worked);
        // A sound, volume or pan change keeps its time, in the voice that is heard.
        heldChanges.Place(isBehindLongNotes: false);
        AddVoiceCommand.Finish(worked);
        string wrong = BarRules.Check(worked, before: faults);
        if (wrong.Length == 0)
        {
            wrong = VoiceSlots.CheckLengths(lengths);
        }

        if (wrong.Length > 0)
        {
            Undo(score);
            return EditResult.Refused(wrong);
        }

        return EditResult.Done([.. worked.Select(bar => (int)bar.Index)]);
    }

    public void Undo(Score score)
    {
        heldChanges?.Undo();
        heldChanges = null;
        saved.ForEach(entry => VoiceSlots.Place(entry.Voice, entry.Beats));
        VoiceSlots.RestoreStems(stems);
        cutSlurs.ForEach(beat => beat.IsLegatoOrigin = true);
        VoiceSlots.RestoreAutomations(automations);
        marks?.Restore();
        ties?.Undo();
        ties = null;
        AddVoiceCommand.Finish(changedBars);
        VoiceSlots.UndoAll(score, addedVoices);
    }

    /// <summary>
    /// A slur cannot go between a bar whose voices changed and one that stays as it is: the last beat on either side of that bar line loses its mark.
    /// </summary>
    private void CutSlursAtTheEnds(List<Bar> worked, int[] changedVoices)
    {
        var changed = worked.ToHashSet();
        var lastBars = worked.Where(bar => bar.NextBar is not { } next || !changed.Contains(next));
        var barsBefore = worked.Select(bar => bar.PreviousBar).OfType<Bar>().Where(bar => !changed.Contains(bar));
        foreach (var bar in lastBars.Concat(barsBefore))
        {
            var lastBeats = changedVoices.Where(voice => voice < bar.Voices.Count).Select(voice => bar.Voices[voice].Beats.LastOrDefault()).OfType<Beat>();
            foreach (var beat in lastBeats.Where(beat => beat.IsLegatoOrigin))
            {
                beat.IsLegatoOrigin = false;
                cutSlurs.Add(beat);
            }
        }
    }

    /// <summary>How long both voices of each bar must be afterwards: a copied or swapped voice is as long as its source was.</summary>
    private Dictionary<Voice, double> LengthsAfter(List<Bar> bars, int from, int to)
    {
        var lengths = new Dictionary<Voice, double>();
        foreach (var bar in bars)
        {
            double source = BarRules.WrittenLength(bar.Voices[from]);
            lengths[bar.Voices[from]] = swap ? BarRules.WrittenLength(bar.Voices[to]) : source;
            lengths[bar.Voices[to]] = source;
        }

        return lengths;
    }

    private string CheckChoice()
    {
        bool isVoice(int number) => number >= 1 && number <= AddVoiceCommand.MostVoices;
        if (!isVoice(fromVoice) || !isVoice(toVoice))
        {
            return "Choose voices 1 to 4.";
        }

        return fromVoice == toVoice ? OneVoiceChosen : "";
    }

    private List<Bar> BarsOf(Score score)
    {
        var bars = score.Tracks.ElementAtOrDefault(track)?.Staves.ElementAtOrDefault(staff)?.Bars;
        return bars is null || firstBar < 0 || lastBar < firstBar ? [] : [.. bars.Skip(firstBar).Take(lastBar - firstBar + 1)];
    }

    private static void Swap(List<Bar> bars, int from, int to)
    {
        foreach (var bar in bars)
        {
            var fromBeats = VoiceSlots.Beats(bar.Voices[from]);
            VoiceSlots.Place(bar.Voices[from], VoiceSlots.Beats(bar.Voices[to]));
            VoiceSlots.Place(bar.Voices[to], fromBeats);
        }
    }

    private static void Copy(Score score, List<Bar> bars, int from, int to)
    {
        var ids = new IdSource(score).ScanNow();
        foreach (var bar in bars.Where(bar => VoiceSlots.Exists(bar, from)))
        {
            var copies = bar.Voices[from].Beats.Select(beat => CopyOf(beat, ids)).ToList();
            StrikeWithoutStart(bar.Voices[from].Beats, copies, bars);
            VoiceSlots.Place(bar.Voices[to], copies);
            NoteCommand.RenumberCopiedNotes(copies, ids);
        }
    }

    /// <summary>A copy of a held note whose start is not among the copied bars is struck: else it would be held from whatever stands before it.</summary>
    private static void StrikeWithoutStart(IList<Beat> sources, List<Beat> copies, List<Bar> bars)
    {
        var held = sources.Zip(copies).SelectMany(pair => pair.First.Notes.Zip(pair.Second.Notes));
        foreach (var (source, copy) in held)
        {
            if (source.TieOrigin is { } origin && !bars.Contains(origin.Beat.Voice.Bar))
            {
                copy.IsTieDestination = false;
            }
        }
    }

    private static Beat CopyOf(Beat beat, IdSource ids)
    {
        var copy = BeatSnapshot.Copy(beat);
        copy.Automations.Clear();
        // Words and chord names would stand in the song twice.
        copy.Text = null;
        copy.ChordId = null;
        copy.Lyrics = null;
        // A stem direction was chosen for the voice the beat stood in.
        copy.PreferredBeamDirection = null;
        copy.InvertBeamDirection = false;
        copy.Id = ids.TakeBeatId();
        foreach (var note in copy.Notes)
        {
            note.TieOrigin = null;
            note.TieDestination = null;
        }

        return copy;
    }
}
