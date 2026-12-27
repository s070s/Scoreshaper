using System.Globalization;
using AlphaTab.Model;
using GuitarProWizard.Core.Building;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The one step a command takes before it writes beats or notes into a bar: a bar marked "repeat the previous bar" plays another bar and never
/// its own notes, so it is first written out with the notes it plays (<see cref="SimileWriter"/>). The command keeps this object for its Undo,
/// which it calls after its own changes are taken back. Bars without a sign are left alone, so a command can name every bar it writes into.
/// </summary>
internal sealed class WrittenRepeats
{
    private const int MostBarsNamed = 5;

    private readonly List<SimileWriter.WrittenOutBar> written = [];
    private readonly List<NoteMarks> marks = [];
    private readonly SortedSet<int> named = [];

    /// <summary>What to tell the musician about the bars that were written into; "" when none of them had a sign.</summary>
    public string Message => named.Count == 0 ? "" : Sentence();

    /// <summary>The 0-based bars that lost their sign, also those behind the written ones.</summary>
    public IEnumerable<int> Bars => written.Select(entry => (int)entry.Bar.Index);

    public bool HasWritten(Bar bar) => written.Any(entry => entry.Bar == bar);

    /// <summary>A bar with a percent sign shows one beat, so a selection of it means the whole bar: its items become every beat written into it.</summary>
    public List<SelectedItem> WholeBars(Score score, IReadOnlyList<SelectedItem> items) => items
        .SelectMany(item => Selection.Find(score, item.Position) is { } beat && HasWritten(beat.Voice.Bar)
            ? beat.Voice.Beats.Select(other => new SelectedItem(BeatPosition.Of(other), null)).ToList()
            : [item])
        .Distinct()
        .ToList();

    /// <summary>
    /// Writes out the marked bars among <paramref name="editedBars"/>, and the marked bars behind them that would then sound different.
    /// A bar <paramref name="isReplaced"/> names gets new music all over, so only its sign comes off.
    /// </summary>
    public void Write(IEnumerable<Bar> editedBars, Func<Bar, bool>? isReplaced = null)
    {
        var edited = editedBars.Distinct().ToList();
        var losing = SimileWriter.BarsLosingTheirSign(edited);
        if (losing.Count == 0)
        {
            return;
        }

        // A bar that holds notes of its own already (typed before this step was there) keeps them: only its sign comes off.
        var keepingVoices = losing.Where(bar => isReplaced?.Invoke(bar) == true || ScoreFacts.CountNotes(bar) > 0).ToHashSet();
        var writtenInto = edited.Concat(edited.Select(SimileWriter.PartnerOf).OfType<Bar>()).ToHashSet();
        foreach (var bar in losing.Where(bar => writtenInto.Contains(bar) && !keepingVoices.Contains(bar)))
        {
            named.Add((int)bar.Index);
        }

        marks.Add(NoteMarks.Take(losing, keepsLinks: true));
        written.AddRange(SimileWriter.WriteOutForEdit(losing, keepingVoices.Contains));
    }

    /// <summary>Gives the signs, the old voices and the ties over the bar lines back; does nothing when nothing was written out.</summary>
    public void Undo()
    {
        if (written.Count == 0)
        {
            return;
        }

        var bars = written.Select(entry => entry.Bar).ToList();
        LetGoOfTieOrigins(bars);
        SimileWriter.PutBack(written);
        for (int index = marks.Count - 1; index >= 0; index--)
        {
            marks[index].Restore();
        }

        AddVoiceCommand.Finish(bars);
        marks.ForEach(record => record.RestoreAfterFinishing());
        written.Clear();
        marks.Clear();
        named.Clear();
    }

    /// <summary>A tie held over a bar line into a written-out bar left its link on the note before, which stays in the song.</summary>
    private static void LetGoOfTieOrigins(List<Bar> bars)
    {
        var tied = bars.SelectMany(bar => bar.Voices).SelectMany(voice => voice.Beats).SelectMany(beat => beat.Notes).Where(note => note.IsTieDestination);
        foreach (var origin in tied.Select(note => note.TieOrigin).OfType<Note>())
        {
            origin.TieDestination = null;
        }
    }

    /// <summary>The result of the command with the sentence about the written-out bars in front, and with those bars among the changed ones.</summary>
    public EditResult AddTo(EditResult result)
    {
        if (!result.Success || written.Count == 0)
        {
            return result;
        }

        string message = string.Join(" ", new[] { Message, result.Message }.Where(sentence => sentence.Length > 0));
        return new EditResult(true, message, [.. result.ChangedBars.Union(Bars).Order()]);
    }

    private string Sentence()
    {
        var numbers = named.Select(index => (index + 1).ToString(CultureInfo.InvariantCulture)).ToList();
        if (numbers.Count == 1)
        {
            return $"Bar {numbers[0]} repeated the bar before. Its notes are written out now, so you can change them.";
        }

        string which = numbers.Count > MostBarsNamed ? $"{numbers.Count} bars" : $"Bars {string.Join(", ", numbers.SkipLast(1))} and {numbers[^1]}";
        return $"{which} repeated earlier bars. Their notes are written out now, so you can change them.";
    }
}

/// <summary>
/// Writes out the marked bar of the place, as a step of its own: note entry has to see the notes of the bar before it can say what it types.
/// A bar without a sign is left as it is.
/// </summary>
public sealed class WriteOutRepeatsCommand(BeatPosition position) : IEditCommand
{
    private readonly WrittenRepeats repeats = new();

    public string Description => "Write out repeated bar";

    public EditResult Apply(Score score)
    {
        var staff = score.Tracks.ElementAtOrDefault(position.Track)?.Staves.ElementAtOrDefault(position.Staff);
        if (staff is null || position.Bar >= staff.Bars.Count)
        {
            return EditResult.Refused("There is no such bar in this song.");
        }

        repeats.Write([staff.Bars[position.Bar]]);
        return repeats.AddTo(EditResult.Done([]));
    }

    public void Undo(Score score) => repeats.Undo();
}
