using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Bend dialog: a kind (bend, bend and release, pre-bend, pre-bend and release, release, hold) and a height in tones (<see cref="GuitarBendCommand"/>), or "No bend" to take the bends off the selected notes (<see cref="NoBendCommand"/>).
/// The dialog's graph (<see cref="BendGraph"/>) draws the curve and shows it in the Bend curve setting: a curve that is one of the first four kinds at a listed height shows as that kind and height, any other as "Custom curve", which writes the curve as it is.
/// </summary>
public static class GuitarBendTool
{
    private const string TypeKey = "type";
    private const string HeightKey = "height";
    private const int SlightBend = 1;
    private const string NoBend = "No bend";
    private const string CurveKey = "curve";

    /// <summary>The id of the tool Shape in piano roll, listed under Bend in the Technique menu.</summary>
    public const string ShapeInRollId = "shape-bend-in-roll";

    /// <summary>The settings of the Bend dialog: the kind, and its height (a release and a hold take theirs from the bend before them).</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(TypeKey, "Type", GuitarBendKind.Bend.Name, [.. GuitarBendKind.All.Select(kind => kind.Name), GuitarBendKind.CustomName, NoBend]).WithKeys("bend", "bend-release", "pre-bend", "pre-bend-release", "release", "hold", "unison", "custom", "none"),
        ToolField.Choice(HeightKey, "Height", HeightWords(GuitarBendSettings.Default.Quarters), [.. GuitarBendSettings.Heights.Select(HeightWords)]).WithKeys([.. GuitarBendSettings.Heights.Select(quarters => $"quarters{quarters}")])
            .Explained("How far the note is bent up, in tones. A pre-bend is 1/2, 1 or 1 1/2 tones; draw any other curve on the graph above.")
            .ShownOnlyWhen(values => !HasNoHeight(values)),
        (ToolField.Curve(CurveKey, "Bend curve", BendGraph.TextOf(GuitarBendKind.Bend.Points(GuitarBendSettings.Default.Quarters)), 0, BendGraph.HighestQuarters, CurveProblem)
            with { CurveFollowingSettings = CurveFor, SettingsFollowingCurve = SettingsFor })
            .ShownOnlyWhen(values => values.Text(TypeKey) != NoBend),
    ];

    /// <summary>Gives the selected notes the bend of the dialog, as one undo step. A success message names the beats that were skipped and left.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values) => values.Text(TypeKey) == NoBend
        ? screen.Apply(new NoBendCommand(screen.Selection.Items))
        : screen.Apply(new GuitarBendCommand(screen.Selection.Items, Read(values)));

    /// <summary>Shape in piano roll (the Bend lines of the Technique menu): the cursor goes to the first selected note and the roll opens on it with the Point tool, so a point of its bend can be dragged; each drag is one undo step and repaints its bar.</summary>
    public static EditResult ShapeInRoll(EditorScreen screen, ToolValues values)
    {
        // A note selected as a whole beat counts too; a rest has no note key.
        var item = Selection.Atoms(screen.Score, screen.Selection.ItemsInMusicOrder).FirstOrDefault(atom => atom.NoteKey is not null);
        var beat = item is null ? null : Selection.Find(screen.Score, item.Position);
        if (beat is null)
        {
            return EditResult.Refused("Select a note to shape its bend.");
        }

        var staff = beat.Voice.Bar.Staff;
        if (staff.IsPercussion)
        {
            return EditResult.Refused("A drum track has no bends.");
        }

        if (!staff.IsStringed)
        {
            return EditResult.Refused("A keyboard track has no strings, so it has no bends.");
        }

        if (screen.RollView is not { } roll)
        {
            return EditResult.Refused(RollViewTools.ShowRollFirst);
        }

        screen.Cursor.MoveTo(beat, null, null, null);
        return roll.ShapeBendInRoll();
    }

    /// <summary>Reads the first selected note that has a bend (the curve and its kind and height for the dialog to open on); none when no selected note is bent.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        var bent = BendSlideExclusion.Selected(screen.Score, screen.Selection.Items).FirstOrDefault(note => note.BendPoints is { Count: >= 2 });
        if (bent is null)
        {
            return [];
        }

        string curve = BendGraph.TextOf(BendGraph.ReadPoints(bent));
        return [(CurveKey, curve), .. SettingsFor(curve)];
    }

    /// <summary>"Slight bend (1/4 tone)", "1/2 tone", "1 1/2 tones": a height in quarter tones, in words.</summary>
    public static string HeightWords(int quarters) => quarters == SlightBend ? $"Slight bend ({WhammyTool.ToneWords(quarters)})" : WhammyTool.ToneWords(quarters);

    /// <summary>The curve of the chosen kind and height as the graph text; null for No bend and Custom curve, which keep the graph's own curve.</summary>
    private static string? CurveFor(ToolValues values)
    {
        var kind = GuitarBendKind.All.FirstOrDefault(entry => entry.Name == values.Text(TypeKey));
        return kind is null ? null : BendGraph.TextOf(kind.Points(HasNoHeight(values) ? GuitarBendSettings.Default.Quarters : QuartersOf(values)));
    }

    /// <summary>The kind and height that make this curve in the song (see <see cref="BendGraph.ForFile"/>; a release, a hold and a unison bend are not offered: they need a bend or a second note); any other curve is a custom one.</summary>
    private static IReadOnlyList<(string Key, string Text)> SettingsFor(string curveText)
    {
        if (!BendGraph.TryParse(curveText, out var parsed))
        {
            return [];
        }

        var curve = BendGraph.ForFile(parsed);

        foreach (var kind in new[] { GuitarBendKind.Bend, GuitarBendKind.BendAndRelease, GuitarBendKind.PreBend, GuitarBendKind.PreBendAndRelease })
        {
            int? height = (kind.IsPreBend ? GuitarBendSettings.PreBendHeights : GuitarBendSettings.Heights).Cast<int?>().FirstOrDefault(quarters => BendGraph.ForFile(kind.Points(quarters!.Value)).SequenceEqual(curve));
            if (height is not null)
            {
                return [(TypeKey, kind.Name), (HeightKey, HeightWords(height.Value))];
            }
        }

        return [(TypeKey, GuitarBendKind.CustomName)];
    }

    private static string CurveProblem(string text) =>
        BendGraph.TryParse(text, out var curve) ? BendGraph.Problem(curve) : "Bend curve: the points are not a curve.";

    private static int QuartersOf(ToolValues values) =>
        GuitarBendSettings.Heights.FirstOrDefault(entry => HeightWords(entry) == values.Text(HeightKey), GuitarBendSettings.Default.Quarters);

    /// <summary>A release and a hold take their height from the bend before them, a unison bend from the gap between its two notes, a custom curve from its points, and No bend has none.</summary>
    private static bool HasNoHeight(ToolValues values) =>
        values.Text(TypeKey) is NoBend or GuitarBendKind.CustomName || GuitarBendKind.All.FirstOrDefault(kind => kind.Name == values.Text(TypeKey)) is { IsContinuation: true } or { IsUnison: true };

    private static GuitarBendSettings Read(ToolValues values)
    {
        if (values.Text(TypeKey) == GuitarBendKind.CustomName && BendGraph.TryParse(values.Text(CurveKey), out var curve))
        {
            return GuitarBendSettings.ForCurve(curve);
        }

        var kind = GuitarBendKind.All.FirstOrDefault(entry => entry.Name == values.Text(TypeKey));
        return new GuitarBendSettings(kind, QuartersOf(values));
    }
}
