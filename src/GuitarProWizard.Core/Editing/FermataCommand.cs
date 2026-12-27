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

    private const int QuarterTicks = 960;

    /// <summary>A Guitar Pro file keeps a fermata's place as a fraction of a quarter note with at most this bottom number.</summary>
    private const int LargestBottomNumber = 9;

    private readonly List<(int MasterBar, double Offset, Fermata? Before)> changed = [];

    public string Description => type is null ? "Remove fermata" : "Add fermata";

    public EditResult Apply(Score score)
    {
        if (items.Count == 0)
        {
            return EditResult.Refused("Nothing is selected.");
        }

        var places = new SortedSet<(int MasterBar, double Offset)>();
        var barsNotKept = new SortedSet<int>();
        foreach (var item in items)
        {
            var beat = Selection.Find(score, item.Position);
            if (beat is null)
            {
                return EditResult.Refused("A selected note is no longer in the song.");
            }

            AddPlaces(beat, places, barsNotKept);
        }

        string notKept = barsNotKept.Count == 0 ? "" : $"Bar {string.Join(", ", barsNotKept)}: a Guitar Pro file cannot keep a fermata at this place.";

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
            string already = type is null ? "The selected beats have no fermata." : "The selected beats have this fermata already.";
            return EditResult.Refused(notKept.Length > 0 ? notKept : already);
        }

        var barIndexes = changed.Select(entry => entry.MasterBar).Distinct().Order().ToList();
        Refinish(score, barIndexes);
        return new EditResult(true, notKept, barIndexes);
    }

    /// <summary>
    /// The place of a fermata is the written start of the beat (grace notes on it make it sound later). Taking it off also takes the entry at the
    /// sounding start, which a song saved earlier can have, and works at every place.
    /// </summary>
    private void AddPlaces(Beat beat, SortedSet<(int MasterBar, double Offset)> places, SortedSet<int> barsNotKept)
    {
        var main = beat.Voice.Beats.Skip((int)beat.Index).FirstOrDefault(other => other.GraceType == GraceType.None) ?? beat;
        int masterBar = (int)main.Voice.Bar.Index;
        if (type is null)
        {
            places.Add((masterBar, main.DisplayStart));
            places.Add((masterBar, main.PlaybackStart));
        }
        else if (FileCanKeep(main.DisplayStart))
        {
            places.Add((masterBar, main.DisplayStart));
        }
        else
        {
            barsNotKept.Add(masterBar + 1);
        }
    }

    internal static bool FileCanKeep(double offset) =>
        Enumerable.Range(1, LargestBottomNumber).Any(bottom => offset * bottom % QuarterTicks == 0);

    public void Undo(Score score)
    {
        foreach (var (masterBarIndex, offset, before) in Enumerable.Reverse(changed))
        {
            Set(score, masterBarIndex, offset, before);
        }

        Refinish(score, changed.Select(entry => entry.MasterBar).Distinct().ToList());
    }

    internal static Fermata? FermataAt(MasterBar masterBar, double offset) => masterBar.Fermata is { } map && map.Has(offset) ? map.Get(offset) : null;

    /// <summary>Sets or takes off the fermata in the bar's list and on every beat of every track that starts at that time (a Guitar Pro file keeps both the same).</summary>
    internal static void Set(Score score, int masterBarIndex, double offset, Fermata? fermata)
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

        // Taking it off also reaches a grace note written at this place but heard earlier: a mark left on it would bring the fermata back.
        foreach (var beat in BeatsOf(score, masterBarIndex).Where(beat => beat.PlaybackStart == offset || (fermata is null && beat.DisplayStart == offset)))
        {
            beat.Fermata = fermata;
        }
    }

    private static IEnumerable<Beat> BeatsOf(Score score, int masterBarIndex) =>
        score.Tracks.SelectMany(track => track.Staves)
            .Select(staff => staff.Bars[masterBarIndex])
            .SelectMany(bar => bar.Voices)
            .SelectMany(voice => voice.Beats);

    internal static void Refinish(Score score, IReadOnlyList<int> barIndexes)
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
