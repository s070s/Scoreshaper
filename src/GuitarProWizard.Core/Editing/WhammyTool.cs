using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Whammy bar dialog: a shape (dive, dip, rise, scoop, slack, continue) and its height, a curve drawn on the graph (Custom curve), or None to take the whammy bar off (<see cref="WhammyCommand"/>).
/// The graph is the bend graph (<see cref="BendGraph"/>) on a grid from 3 tones down to 1 tone up (larger when the move of the song is), so a curve dips below zero; a curve that is one of the first five shapes at a listed height shows as that shape and height,
/// any other as "Custom curve", which writes the curve as it is. The graph's presets are named as Guitar Pro 8's whammy presets (<see cref="Presets"/>).
/// </summary>
public static class WhammyTool
{
    private const string TypeKey = "type";
    private const string HeightKey = "height";
    private const string None = "None";
    private const int QuartersPerTone = 4;
    private const string CurveKey = "curve";
    private const int HalfOffset = WhammyKind.EndOffset / 2;

    private static readonly int[] Heights = [.. Enumerable.Range(WhammySettings.LowestQuarters, WhammySettings.HighestQuarters - WhammySettings.LowestQuarters + 1).Where(quarters => quarters != 0)];

    /// <summary>
    /// The presets of the whammy graph, named as Guitar Pro 8 names them, each made for a height (a size in quarter tones; down presets go below zero, up presets above it). Guitar Pro draws them on its grid so:
    /// Dive goes from the pitch down and stays; Dip goes down and back; Release (up) starts down and rises to the pitch; Inverted dip goes up and back; Return starts up, holds half the beat, then comes back to the pitch;
    /// Release (down) starts up and comes down to the pitch over the whole beat. Every preset is at most three points, so a Guitar Pro file keeps it whole.
    /// </summary>
    public static readonly IReadOnlyList<BendGraphPreset> Presets =
    [
        new("Dive", height => [(0, 0), (WhammyKind.EndOffset, -height)]),
        new("Dip", height => [(0, 0), (HalfOffset, -height), (WhammyKind.EndOffset, 0)]),
        new("Release (up)", height => [(0, -height), (WhammyKind.EndOffset, 0)]),
        new("Inverted dip", height => [(0, 0), (HalfOffset, height), (WhammyKind.EndOffset, 0)]),
        new("Return", height => [(0, height), (HalfOffset, height), (WhammyKind.EndOffset, 0)]),
        new("Release (down)", height => [(0, height), (WhammyKind.EndOffset, 0)]),
    ];

    /// <summary>The settings of the Whammy bar dialog: the type (Continue keeps the height the beat before ended at), its height (down to 3 tones below the note and up to 1 tone above it), and the curve on the graph above them.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(TypeKey, "Type", WhammyKind.Dive.Name, [.. WhammyKind.All.Select(kind => kind.Name), WhammyKind.CustomName, None]).WithKeys("dive", "dip", "rise", "scoop", "slack", "continue", "custom", "none"),
        ToolField.Choice(HeightKey, "Height", HeightWords(WhammySettings.Default.Quarters), [.. Heights.Select(HeightWords)]).WithKeys([.. Heights.Select(quarters => $"quarters{quarters}")])
            .Explained("How far the bar goes from the note's pitch, in tones. Draw any other curve on the graph above.")
            .ShownOnlyWhen(values => values.Text(TypeKey) is not (None or WhammyKind.CustomName) && values.Text(TypeKey) != WhammyKind.Continue.Name),
        (ToolField.Curve(CurveKey, "Whammy curve", BendGraph.TextOf(WhammyKind.Dive.Points(WhammySettings.Default.Quarters)), WhammySettings.LowestQuarters, WhammySettings.HighestQuarters, CurveProblem)
            with { CurveFollowingSettings = CurveFor, SettingsFollowingCurve = SettingsFor, CurvePresets = Presets })
            .ShownOnlyWhen(values => values.Text(TypeKey) != None && values.Text(TypeKey) != WhammyKind.Continue.Name),
    ];

    /// <summary>Opens the dialog on the whammy bar of the first selected beat that has one (its curve, and the shape and height that make it); nothing when no selected beat has one.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        var curved = screen.Selection.ItemsInMusicOrder.Select(item => Selection.Find(screen.Score, item.Position)).FirstOrDefault(beat => beat?.WhammyBarPoints is { Count: >= 2 });
        if (curved is null)
        {
            return [];
        }

        string curve = BendGraph.TextOf(ReadCurve(curved));
        return [(CurveKey, curve), .. SettingsFor(curve)];
    }

    /// <summary>The beat's whammy bar as the window shows it: all its heights, and its own first and last place, on the graph's steps.</summary>
    internal static IReadOnlyList<(int Offset, int Value)> ReadCurve(Beat beat)
    {
        var points = (beat.WhammyBarPoints ?? []).Select(point => ((int)Math.Round(point.Offset), (int)Math.Round(point.Value))).ToList();
        var graph = BendGraph.For(WhammySettings.LowestQuarters, WhammySettings.HighestQuarters, points);
        graph.Load(points, keepsEndPlaces: true);
        return graph.Points;
    }

    /// <summary>Gives the beats of the selected notes the whammy bar of the dialog, or takes it off, as one undo step. A success message names the beats that were skipped and left.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => screen.Apply(new WhammyCommand(screen.Selection.Items, Read(values)));

    /// <summary>"Down 1 tone", "Up 1/4 tone", "Down 1 1/2 tones": the height in quarter tones, in words.</summary>
    public static string HeightWords(int quarters) => $"{(quarters < 0 ? "Down" : "Up")} {ToneWords(Math.Abs(quarters))}";

    /// <summary>"1/4 tone", "1 tone", "1 1/2 tones": a size in quarter tones, in tones as fractions (the Bend dialog lists its heights the same way).</summary>
    public static string ToneWords(int size)
    {
        int whole = size / QuartersPerTone;
        string fraction = (size % QuartersPerTone) switch
        {
            1 => "1/4",
            2 => "1/2",
            3 => "3/4",
            _ => "",
        };
        string amount = whole == 0 ? fraction : fraction.Length == 0 ? $"{whole}" : $"{whole} {fraction}";
        string unit = size > QuartersPerTone ? "tones" : "tone";
        return $"{amount} {unit}";
    }

    /// <summary>The curve of the chosen shape and height as the graph text; null for Continue, Custom curve and None, which keep the graph's own curve.</summary>
    private static string? CurveFor(ToolValues values)
    {
        var kind = WhammyKind.All.FirstOrDefault(entry => entry.Name == values.Text(TypeKey));
        return kind is null || kind == WhammyKind.Continue ? null : BendGraph.TextOf(kind.Points(HeightOf(values)));
    }

    /// <summary>The shape and height that make this curve exactly (Dive, Dip, Rise, Scoop or Slack at a listed height); any other curve is a custom one.</summary>
    private static IReadOnlyList<(string Key, string Text)> SettingsFor(string curveText)
    {
        foreach (var kind in WhammyKind.All.Where(entry => entry != WhammyKind.Continue))
        {
            int? height = Heights.Cast<int?>().FirstOrDefault(quarters => BendGraph.TextOf(kind.Points(quarters!.Value)) == curveText);
            if (height is not null)
            {
                return [(TypeKey, kind.Name), (HeightKey, HeightWords(height.Value))];
            }
        }

        return [(TypeKey, WhammyKind.CustomName)];
    }

    private static string CurveProblem(string text) =>
        BendGraph.TryParse(text, out var curve) ? WhammyKind.Problem(curve) : "Whammy curve: the points are not a curve.";

    private static int HeightOf(ToolValues values) => Heights.FirstOrDefault(entry => HeightWords(entry) == values.Text(HeightKey), WhammySettings.Default.Quarters);

    private static WhammySettings Read(ToolValues values)
    {
        if (values.Text(TypeKey) == WhammyKind.CustomName && BendGraph.TryParse(values.Text(CurveKey), out var curve))
        {
            return WhammySettings.ForCurve(curve);
        }

        var kind = WhammyKind.All.FirstOrDefault(entry => entry.Name == values.Text(TypeKey));
        return new WhammySettings(kind, HeightOf(values));
    }
}
