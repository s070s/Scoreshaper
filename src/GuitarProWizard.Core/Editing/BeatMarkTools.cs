using System.Text.RegularExpressions;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The dialogs of the beat marks the Guitar Pro writer keeps (SS-ED2-PROBED-EXTRAS): Golpe, Rasgueado, Wah-wah and Barre line, each a choice with "None" to take the mark off,
/// and the Circled string number toggle. The beat of each selected note takes the mark; one undo step each.
/// </summary>
public static partial class BeatMarkTools
{
    private const string TypeKey = "type";
    private const string FretKey = "fret";
    private const string None = "None";

    private static readonly (string Words, GolpeType Type)[] Golpes = [("Thumb", GolpeType.Thumb), ("Finger", GolpeType.Finger), (None, GolpeType.None)];

    private static readonly (string Words, WahPedal Pedal)[] Pedals = [("Open", WahPedal.Open), ("Closed", WahPedal.Closed), (None, WahPedal.None)];

    private static readonly (string Words, BarreShape Shape)[] Barres = [("Full", BarreShape.Full), ("Half", BarreShape.Half), (None, BarreShape.None)];

    private static readonly Rasgueado[] Patterns = [.. Enum.GetValues<Rasgueado>().Where(pattern => pattern != Rasgueado.None)];

    public static IReadOnlyList<ToolField> GolpeFields { get; } =
    [
        ToolField.Choice(TypeKey, "Type", Golpes[0].Words, [.. Golpes.Select(entry => entry.Words)]).WithKeys("thumb", "finger", "none"),
    ];

    public static IReadOnlyList<ToolField> RasgueadoFields { get; } =
    [
        ToolField.Choice(TypeKey, "Pattern", PatternWords(Patterns[0]), [.. Patterns.Select(PatternWords), None]).WithKeys([.. Patterns.Select(pattern => pattern.ToString().ToLowerInvariant()), "none"])
            .Explained("The right-hand fingers of the strummed run: p thumb, i index, m middle, a ring, e little finger (c in Fingering)."),
    ];

    public static IReadOnlyList<ToolField> WahFields { get; } =
    [
        ToolField.Choice(TypeKey, "Pedal", Pedals[0].Words, [.. Pedals.Select(entry => entry.Words)]).WithKeys("open", "closed", "none"),
    ];

    public static IReadOnlyList<ToolField> BarreFields { get; } =
    [
        ToolField.Choice(TypeKey, "Barre", Barres[0].Words, [.. Barres.Select(entry => entry.Words)]).WithKeys("full", "half", "none"),
        ToolField.Number(FretKey, "Fret", 1, 1, BarreCommand.HighestFret).ShownOnlyWhen(TypeKey, "Full", "Half"),
    ];

    public static EditResult RunGolpe(EditorScreen screen, ToolValues values) =>
        screen.Apply(new GolpeCommand(screen.Selection.Items, Array.Find(Golpes, entry => entry.Words == values.Text(TypeKey)).Type));

    public static EditResult RunRasgueado(EditorScreen screen, ToolValues values) =>
        screen.Apply(new RasgueadoCommand(screen.Selection.Items, Array.Find(Patterns, pattern => PatternWords(pattern) == values.Text(TypeKey))));

    public static EditResult RunWah(EditorScreen screen, ToolValues values) =>
        screen.Apply(new WahPedalCommand(screen.Selection.Items, Array.Find(Pedals, entry => entry.Words == values.Text(TypeKey)).Pedal));

    public static EditResult RunBarre(EditorScreen screen, ToolValues values) =>
        screen.Apply(new BarreCommand(screen.Selection.Items, Array.Find(Barres, entry => entry.Words == values.Text(TypeKey)).Shape, values.Int(FretKey)));

    /// <summary>The selected notes get the circled string number, or lose it when every one of them has it already (the toggle rule of the other marks).</summary>
    public static Func<EditorScreen, ToolValues, EditResult> RunStringNumber { get; } = (screen, _) =>
    {
        var notesByBeat = new Dictionary<Beat, List<Note>>();
        string problem = MovePlanner.CollectNotes(screen.Score, screen.Selection.Items, notesByBeat);
        if (problem.Length > 0)
        {
            return EditResult.Refused(problem);
        }

        bool isOn = !notesByBeat.Values.SelectMany(notes => notes).All(NoteFlag.StringNumber.Has);
        return screen.Apply(new StringNumberCommand(screen.Selection.Items, isOn));
    };

    /// <summary>"Mii triplet", "Pei anapaest", "Ii": the pattern's name with the rhythm word apart.</summary>
    public static string PatternWords(Rasgueado pattern) => RhythmWord().Replace(pattern.ToString(), " $1").ToLowerInvariant() is var words ? char.ToUpperInvariant(words[0]) + words[1..] : "";

    [GeneratedRegex("(Triplet|Anapaest)")]
    private static partial Regex RhythmWord();
}
