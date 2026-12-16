using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Puts a fermata (short, medium or long; null takes it off) on the beat of each selected note or rest. A Guitar Pro file keeps a fermata in the bar's own list at the
/// beat's time, so the mark shows on every track at that moment (<see cref="FermataHold"/> makes playing hold the time). A fermata never sits on a barline: it is always
/// on a beat. One undo step.
/// </summary>
public sealed class FermataCommand(IReadOnlyList<SelectedItem> items, FermataType? type) : IEditCommand
{
    /// <summary>How much longer than the beat itself a fermata holds the time: half a beat more for a short one, one beat for a medium one, two for a long one.</summary>
    public static double LengthOf(FermataType type) => type switch
    {
        FermataType.Short => 0.5,
        FermataType.Medium => 1,
        _ => 2,
    };

    private readonly List<(int MasterBar, double Offset, Fermata? Before)> changed = [];

    public string Description => type is null ? "Remove fermata" : "Add fermata";

    public EditResult Apply(Score score)
    {
        if (items.Count == 0)
        {
            return EditResult.Refused("Nothing is selected.");
        }

        var places = new SortedSet<(int MasterBar, double Offset)>();
        foreach (var item in items)
        {
            var beat = Selection.Find(score, item.Position);
            if (beat is null)
            {
                return EditResult.Refused("A selected note is no longer in the song.");
            }

            places.Add(((int)beat.Voice.Bar.Index, beat.PlaybackStart));
        }

        changed.Clear();
        foreach (var (masterBarIndex, offset) in places)
        {
            var before = FermataAt(score.MasterBars[masterBarIndex], offset);
            if (before?.Type == type && (type is null || before!.Length == LengthOf(type.Value)))
            {
                continue;
            }

            changed.Add((masterBarIndex, offset, before));
            Set(score, masterBarIndex, offset, type is null ? null : new Fermata { Type = type.Value, Length = LengthOf(type.Value) });
        }

        if (changed.Count == 0)
        {
            return EditResult.Refused(type is null ? "The selected beats have no fermata." : "The selected beats have this fermata already.");
        }

        var barIndexes = changed.Select(entry => entry.MasterBar).Distinct().Order().ToList();
        Refinish(score, barIndexes);
        return EditResult.Done(barIndexes);
    }

    public void Undo(Score score)
    {
        foreach (var (masterBarIndex, offset, before) in Enumerable.Reverse(changed))
        {
            Set(score, masterBarIndex, offset, before);
        }

        Refinish(score, changed.Select(entry => entry.MasterBar).Distinct().ToList());
    }

    private static Fermata? FermataAt(MasterBar masterBar, double offset) => masterBar.Fermata is { } map && map.Has(offset) ? map.Get(offset) : null;

    /// <summary>Sets or takes off the fermata in the bar's list and on every beat of every track that starts at that time (a Guitar Pro file keeps both the same).</summary>
    private static void Set(Score score, int masterBarIndex, double offset, Fermata? fermata)
    {
        var masterBar = score.MasterBars[masterBarIndex];
        if (fermata is null)
        {
            masterBar.Fermata?.Delete(offset);
        }
        else
        {
            masterBar.AddFermata(offset, fermata);
        }

        foreach (var beat in BeatsStartingAt(score, masterBarIndex, offset))
        {
            beat.Fermata = fermata;
        }
    }

    private static IEnumerable<Beat> BeatsStartingAt(Score score, int masterBarIndex, double offset) =>
        score.Tracks.SelectMany(track => track.Staves)
            .Select(staff => staff.Bars[masterBarIndex])
            .SelectMany(bar => bar.Voices)
            .SelectMany(voice => voice.Beats)
            .Where(beat => beat.PlaybackStart == offset);

    private static void Refinish(Score score, IReadOnlyList<int> barIndexes)
    {
        var bars = score.Tracks.SelectMany(track => track.Staves).SelectMany(staff => barIndexes.Select(index => staff.Bars[index])).ToList();
        BarRules.Finish(bars);
        NoteCommand.RefreshBars(bars);
    }
}

/// <summary>The fermata dialog line of the Technique menu (Short, Medium, Long or None) and the fermata as a mark the shared stage 3 rules know (hover tip, copy, save check).</summary>
public static class FermataTool
{
    private const string TypeKey = "type";
    private const string None = "None";

    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(TypeKey, "Fermata", "Medium", "Short", "Medium", "Long", None).WithKeys("short", "medium", "long", "none"),
    ];

    /// <summary>
    /// The fermata of a beat, as the hover tip and the save check read it ("Medium"; a note or a rest). The tool does not go through <see cref="Stage3MarkCommand"/> (that one
    /// only works on notes and does not keep the bar's list of fermatas in step); <see cref="FermataCommand"/> does.
    /// </summary>
    public static Stage3Mark Fermata { get; } = new(
        "fermata",
        beat => beat.Fermata?.Type.ToString(),
        (beat, value) => beat.Fermata = new Fermata { Type = Enum.Parse<FermataType>(value), Length = FermataCommand.LengthOf(Enum.Parse<FermataType>(value)) },
        beat => beat.Fermata = null);

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        string chosen = values.Text(TypeKey);
        FermataType? type = chosen == None ? null : Enum.Parse<FermataType>(chosen);
        return screen.Apply(new FermataCommand(screen.Selection.Items, type));
    }
}
