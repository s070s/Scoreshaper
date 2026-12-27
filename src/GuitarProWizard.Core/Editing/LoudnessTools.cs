using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The dynamics dialog (ppp to fff, or None to take the mark off, on this voice or on every voice of the staff), the two hairpin lines, and the two marks the shared
/// stage 3 rules know (<see cref="Stage3Marks"/>). A Guitar Pro save keeps ppp to fff and the hairpins (probe EXP-010); the marks it would lose (pppp, sfz and the like) are not offered.
/// </summary>
public static class LoudnessTools
{
    private const string DynamicKey = "dynamic";
    private const string ScopeKey = "scope";
    private const string None = "None";
    private const string ThisVoice = "This voice";
    private const string AllVoices = "All voices of the staff";

    /// <summary>The marks the menu offers, softest first: the Guitar Pro file keeps exactly these eight.</summary>
    private static readonly DynamicValue[] Offered =
        [DynamicValue.PPP, DynamicValue.PP, DynamicValue.P, DynamicValue.MP, DynamicValue.MF, DynamicValue.F, DynamicValue.FF, DynamicValue.FFF];

    public static IReadOnlyList<ToolField> DynamicFields { get; } =
    [
        ToolField.Choice(DynamicKey, "Dynamic", Words(DynamicValue.MF), [.. Offered.Select(Words), None]).WithKeys([.. Offered.Select(Words), "none"]),
        ToolField.Choice(ScopeKey, "Applies to", ThisVoice, ThisVoice, AllVoices).WithKeys("voice", "staff"),
    ];

    /// <summary>Dynamic marks of a beat, as the hover tip and the save check read them.</summary>
    public static Stage3Mark Dynamic { get; } = new(
        "dynamic",
        DynamicCommand.MarkOf,
        (beat, value) => beat.Dynamics = Enum.Parse<DynamicValue>(value),
        beat => beat.Dynamics = DynamicCommand.CarriedTo(beat),
        TipWords: value => Words(Enum.Parse<DynamicValue>(value)));

    /// <summary>Hairpin marks of a beat (alphaTab's crescendo type), as the hover tip and the save check read them.</summary>
    public static Stage3Mark Hairpin { get; } = new(
        "hairpin",
        beat => beat.Crescendo == CrescendoType.None ? null : beat.Crescendo.ToString(),
        (beat, value) => beat.Crescendo = Enum.Parse<CrescendoType>(value),
        beat => beat.Crescendo = CrescendoType.None);

    public static EditResult RunDynamic(EditorScreen screen, ToolValues values)
    {
        string chosen = values.Text(DynamicKey);
        var dynamic = Offered.Cast<DynamicValue?>().FirstOrDefault(offered => Words(offered!.Value) == chosen);
        var scope = values.Text(ScopeKey) == AllVoices ? DynamicScope.AllVoices : DynamicScope.ThisVoice;
        return screen.Apply(new DynamicCommand(screen.Selection.Items, dynamic, scope));
    }

    /// <summary>The line sets the hairpin on the selected notes, or takes it off when every note of the hairpin has this one already (the toggle rule of the other marks).</summary>
    public static Func<EditorScreen, ToolValues, EditResult> RunHairpin(CrescendoType type) => (screen, _) =>
    {
        // Taking the line off works from one note; drawing it needs two.
        string problem = HairpinCommand.Ranges(screen.Score, screen.Selection.Items, out var ranges, fewest: 1);
        bool hasIt = problem.Length == 0 && ranges.SelectMany(range => range).Where(beat => !BarRebuild.IsUnused(beat.Voice)).All(beat => beat.Crescendo == type);
        if (hasIt)
        {
            return screen.Apply(new HairpinCommand(screen.Selection.Items, CrescendoType.None));
        }

        problem = HairpinCommand.Ranges(screen.Score, screen.Selection.Items, out ranges);
        return problem.Length > 0 ? EditResult.Refused(problem) : screen.Apply(new HairpinCommand(screen.Selection.Items, type));
    };

    /// <summary>"ppp", "mf": the lower-case name of a dynamic, as musicians write it.</summary>
    private static string Words(DynamicValue dynamic) => dynamic.ToString().ToLowerInvariant();
}
