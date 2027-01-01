using System.Xml.Linq;
using AlphaTab;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Loading;

namespace GuitarProWizard.Core.Editing;

/// <summary>Which beats of a staff a dynamic goes on: the voice of each selected note, or every voice that has a beat at the same time.</summary>
public enum DynamicScope
{
    ThisVoice,
    AllVoices,
}

/// <summary>
/// Puts a dynamic mark (ppp to fff) on the beat of each selected note or rest, or takes the mark off (value null). As in Guitar Pro a mark sets the loudness until the
/// next mark of the same voice: the beats after it that had the old loudness take the new one, so playing follows it (alphaTab turns a beat's dynamic into the
/// velocity of its notes when a bar is finished). An exact velocity of a note is not touched and wins over the mark. Taking a mark off gives its beats the loudness
/// of the beat before (f at the start of a voice). A song that hides its dynamics shows them with a new mark. One undo step.
/// </summary>
public sealed class DynamicCommand(IReadOnlyList<SelectedItem> items, DynamicValue? value, DynamicScope scope = DynamicScope.ThisVoice) : IStretchCommand
{
    private const string ShownSentence = "The song's dynamics are shown now.";

    private readonly List<(BeatPosition Position, DynamicValue Before)> changed = [];
    private bool hasShownDynamics;

    public string Description => value is null ? "Remove dynamic" : "Add dynamic";

    int IStretchCommand.FirstBar => items.Min(item => item.Position.Bar);

    public bool IsThereAlready { get; private set; }

    // The same chosen notes and the same scope.
    bool IStretchCommand.IsSamePlace(IEditCommand other) =>
        other is DynamicCommand command && command.Scope == Scope && command.ChosenItems.SetEquals(ChosenItems);

    object IStretchCommand.Chosen => (Value: value, Scope: scope);

    private DynamicScope Scope => scope;

    private HashSet<SelectedItem> ChosenItems => [.. items];

    public EditResult Apply(Score score)
    {
        IsThereAlready = false;
        if (items.Count == 0)
        {
            return EditResult.Refused("Nothing is selected.");
        }

        var targets = new List<Beat>();
        foreach (var item in items)
        {
            var beat = Selection.Find(score, item.Position);
            if (beat is null)
            {
                return EditResult.Refused("A selected note is no longer in the song.");
            }

            targets.Add(value is null ? StartOfLoudness(beat) : beat);
            if (scope == DynamicScope.AllVoices)
            {
                targets.AddRange(OtherVoicesFromThisTime(beat));
            }
        }

        var planned = Plan(targets.Distinct().OrderBy(OrderKey));
        if (planned.Count == 0)
        {
            IsThereAlready = true;
            return EditResult.Refused(value is null ? "The selected beats have no dynamic mark." : "The selected beats have this dynamic already.");
        }

        changed.Clear();
        foreach (var (beat, newValue) in planned)
        {
            changed.Add((BeatPosition.Of(beat), beat.Dynamics));
            beat.Dynamics = newValue;
        }

        var bars = planned.Keys.Select(beat => beat.Voice.Bar).Distinct().ToList();
        Refinish(bars);
        // A mark nobody sees looks like a tool that did nothing.
        hasShownDynamics = value is not null && score.Stylesheet.HideDynamics;
        if (!hasShownDynamics)
        {
            return EditResult.Done([.. bars.Select(bar => (int)bar.Index).Order()]);
        }

        score.Stylesheet.HideDynamics = false;
        return EditResult.Done([.. Enumerable.Range(0, score.MasterBars.Count)]) with { Message = ShownSentence };
    }

    public void Undo(Score score)
    {
        var bars = new List<Bar>();
        foreach (var (position, before) in changed)
        {
            var beat = Selection.Find(score, position)!;
            beat.Dynamics = before;
            bars.Add(beat.Voice.Bar);
        }

        Refinish(bars.Distinct().ToList());
        if (hasShownDynamics)
        {
            score.Stylesheet.HideDynamics = true;
        }
    }

    /// <summary>The beat's loudness as a mark: null when it is not a mark, else the dynamic's name ("PP").</summary>
    public static string? MarkOf(Beat beat) => beat.Dynamics == SeenBefore(beat) ? null : beat.Dynamics.ToString();

    // As the page draws them: a note shows a mark when the note before it was another loudness, whatever the rests between say.
    private static DynamicValue SeenBefore(Beat beat)
    {
        if (beat.Notes.Count == 0)
        {
            return CarriedTo(beat);
        }

        var before = UsedBefore(beat);
        while (before is not null && before.Notes.Count == 0)
        {
            before = UsedBefore(before);
        }

        return before?.Dynamics ?? DynamicValue.F;
    }

    // A mark set on a rest shows under the next note: taking it off there starts at the first of those rests.
    private static Beat StartOfLoudness(Beat beat)
    {
        if (beat.Notes.Count == 0 || MarkOf(beat) is null)
        {
            return beat;
        }

        var start = beat;
        while (UsedBefore(start) is { Notes.Count: 0 } rest && rest.Dynamics == beat.Dynamics)
        {
            start = rest;
        }

        return start;
    }

    /// <summary>The loudness a beat has without a mark of its own: that of the beat before it in its voice, f at the start (alphaTab's default).</summary>
    public static DynamicValue CarriedTo(Beat beat) => UsedBefore(beat)?.Dynamics ?? DynamicValue.F;

    // The stand-in of a bar that does not use the voice carries no loudness: a Guitar Pro file does not keep it.
    private static Beat? UsedBefore(Beat beat)
    {
        var before = beat.PreviousBeat;
        while (before is not null && BarRebuild.IsUnused(before.Voice))
        {
            before = before.PreviousBeat;
        }

        return before;
    }

    private static Beat? UsedAfter(Beat beat)
    {
        var after = beat.NextBeat;
        while (after is not null && BarRebuild.IsUnused(after.Voice))
        {
            after = after.NextBeat;
        }

        return after;
    }

    private static void Refinish(IReadOnlyList<Bar> bars)
    {
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
    }

    private static (int Track, int Staff, int Voice, int Bar, int Beat) OrderKey(Beat beat)
    {
        var position = BeatPosition.Of(beat);
        return (position.Track, position.Staff, position.Voice, position.Bar, position.Beat);
    }

    /// <summary>
    /// For each other voice of the staff the beat from which it takes the choice: the one that starts where this beat starts, else the next one (also in a
    /// later bar). Rests count, voice fillers and grace beats do not.
    /// </summary>
    private IEnumerable<Beat> OtherVoicesFromThisTime(Beat beat)
    {
        double start = TupletTime.StartInBar(beat);
        foreach (var voice in beat.Voice.Bar.Voices.Where(voice => voice.Index != beat.Voice.Index))
        {
            var same = voice.Beats.FirstOrDefault(other => IsReal(other) && Math.Abs(TupletTime.StartInBar(other) - start) < 1);
            if (same is not null)
            {
                yield return same;
            }
            else if (LaterBeat(beat, (int)voice.Index, start) is { } later && TakesTheChoice(beat, later))
            {
                yield return later;
            }
        }
    }

    private static bool IsReal(Beat beat) => !beat.IsEmpty && beat.GraceType == GraceType.None;

    /// <summary>The first beat of the voice that starts after this time of this beat's bar; null when the voice has none left.</summary>
    private static Beat? LaterBeat(Beat beat, int voiceIndex, double start)
    {
        var bars = beat.Voice.Bar.Staff.Bars;
        for (int bar = (int)beat.Voice.Bar.Index; bar < bars.Count; bar++)
        {
            var voice = bars[bar].Voices.ElementAtOrDefault(voiceIndex);
            if (voice is null || BarRebuild.IsUnused(voice))
            {
                continue;
            }

            bool isFirstBar = bar == (int)beat.Voice.Bar.Index;
            var found = voice.Beats.FirstOrDefault(other => IsReal(other) && (!isFirstBar || TupletTime.StartInBar(other) > start));
            if (found is not null)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// A later beat keeps a mark of its own, and it is left alone when the selected voice changes its loudness before it. None takes off only what the choice
    /// has set: a mark of the same loudness as the one on the selected beat.
    /// </summary>
    private bool TakesTheChoice(Beat selected, Beat later)
    {
        var next = UsedAfter(selected);
        while (next is not null && (next.Voice.Index != selected.Voice.Index || MarkOf(next) is null))
        {
            next = UsedAfter(next);
        }

        if (next is not null && PlaceInSong(next).CompareTo(PlaceInSong(later)) <= 0)
        {
            return false;
        }

        if (value is null)
        {
            return MarkOf(selected) is not null && later.Dynamics == selected.Dynamics;
        }

        return MarkOf(later) is null;
    }

    private static (int Bar, double Start) PlaceInSong(Beat beat) => ((int)beat.Voice.Bar.Index, TupletTime.StartInBar(beat));

    /// <summary>The beats that change and their new loudness. The beats are handled in time order and see the changes made before them (a later mark ends an earlier one).</summary>
    private Dictionary<Beat, DynamicValue> Plan(IEnumerable<Beat> targets)
    {
        var planned = new Dictionary<Beat, DynamicValue>();
        DynamicValue Current(Beat beat) => planned.TryGetValue(beat, out var found) ? found : beat.Dynamics;

        foreach (var beat in targets)
        {
            var before = Current(beat);
            var after = value ?? (UsedBefore(beat) is { } previous ? Current(previous) : DynamicValue.F);
            if (before == after)
            {
                continue;
            }

            planned[beat] = after;
            for (var next = UsedAfter(beat); next is not null && next.Voice.Index == beat.Voice.Index && Current(next) == before; next = UsedAfter(next))
            {
                planned[next] = after;
            }
        }

        return planned;
    }
}

/// <summary>Shows or hides the dynamics and hairpins of the song on the sheet and in print. The choice is the song's own display rule, so a Guitar Pro save keeps it. One undo step.</summary>
public sealed class ShowDynamicsCommand(bool show) : IEditCommand
{
    public string Description => show ? "Show dynamics" : "Hide dynamics";

    public EditResult Apply(Score score)
    {
        if (score.Stylesheet.HideDynamics == !show)
        {
            return EditResult.Refused(show ? "The dynamics are shown already." : "The dynamics are hidden already.");
        }

        score.Stylesheet.HideDynamics = !show;
        return EditResult.Done([.. Enumerable.Range(0, score.MasterBars.Count)]);
    }

    public void Undo(Score score) => score.Stylesheet.HideDynamics = show;

    /// <summary>A MusicXML file with a dynamic inside a note shows its marks: alphaTab switches them on for a dynamic between the notes only.</summary>
    internal static void ShowForNoteMarks(Score score, XDocument musicXml)
    {
        var notes = MusicXmlFile.Named(musicXml.Descendants(), "note");
        if (MusicXmlFile.Named(notes.SelectMany(note => note.Descendants()), "dynamics").Any())
        {
            score.Stylesheet.HideDynamics = false;
        }
    }

    /// <summary>alphaTab's rule for hidden dynamics leaves the hairpins out of it: the drawing switches them off too (playing keeps the swell).</summary>
    public static void ApplyToDrawing(Score score, AlphaTab.Settings settings) =>
        settings.Notation.Elements.Set(NotationElement.EffectCrescendo, !score.Stylesheet.HideDynamics);
}
