using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The piano roll's song-structure tools as score tools (<see cref="EditorTools"/>), also the lines of the ruler's right-click menu: a time signature from a bar
/// (FR-S17), a key signature from a bar (FR-S18) and bars put in or taken out (FR-S19). Each is the Editor's own command (<see cref="TimeSignatureCommand"/>,
/// <see cref="KeySignatureCommand"/>, <see cref="InsertBarsCommand"/>, <see cref="DeleteBarsCommand"/>) for every track, so a whole change is one undo step.
/// Bars are counted from 1, as the ruler counts them.
/// </summary>
public static class RollBarTools
{
    public const string BarKey = "bar";
    public const string BeatsKey = "beats";
    public const string UnitKey = "unit";
    public const string KeyKey = "key";
    public const string CountKey = "count";

    private const int FirstBarNumber = 1;
    private const int MostBarNumber = 99999;
    private const int MostBeats = 32;
    private const int MostBarsAtOnce = 999;
    private const string DefaultUnit = "4";

    /// <summary>The note values a time signature's lower number can be.</summary>
    public static IReadOnlyList<string> Units { get; } = ["1", "2", "4", "8", "16", "32"];

    /// <summary>Every key the key list offers, as the Editor's key pickers word it ("C Major", "A Minor").</summary>
    public static IReadOnlyList<string> KeyChoices { get; } =
        [.. KeyPick.Qualities.SelectMany(quality => KeyPick.Roots.Select(root => new KeyPick(root, quality).Text))];

    public static IReadOnlyList<ToolField> TimeSignatureFields { get; } =
    [
        ToolField.Number(BarKey, "From bar", FirstBarNumber, FirstBarNumber, MostBarNumber),
        ToolField.Number(BeatsKey, "Beats in a bar", 4, 1, MostBeats),
        ToolField.Choice(UnitKey, "Note value of a beat", DefaultUnit, Units).NamesAreData(),
    ];

    public static IReadOnlyList<ToolField> KeySignatureFields { get; } =
    [
        ToolField.Number(BarKey, "From bar", FirstBarNumber, FirstBarNumber, MostBarNumber),
        ToolField.Choice(KeyKey, "Key", KeyPick.CMajor.Text, KeyChoices).NamesAreData(),
    ];

    public static IReadOnlyList<ToolField> InsertFields { get; } =
    [
        ToolField.Number(BarKey, "Before bar", FirstBarNumber, FirstBarNumber, MostBarNumber),
        ToolField.Number(CountKey, "How many bars", 1, 1, MostBarsAtOnce),
    ];

    public static IReadOnlyList<ToolField> DeleteFields { get; } =
    [
        ToolField.Number(BarKey, "First bar to delete", FirstBarNumber, FirstBarNumber, MostBarNumber),
        ToolField.Number(CountKey, "How many bars", 1, 1, MostBarsAtOnce),
    ];

    public static EditResult SetTimeSignature(EditorScreen screen, ToolValues values) =>
        screen.Apply(new TimeSignatureCommand(values.Int(BarKey) - FirstBarNumber, values.Int(BeatsKey), values.Int(UnitKey)));

    public static EditResult SetKeySignature(EditorScreen screen, ToolValues values)
    {
        if (KeyPick.Parse(values.Text(KeyKey)) is not { } pick)
        {
            return EditResult.Refused("Choose a key from the list, like G major.");
        }

        return screen.Apply(new KeySignatureCommand(values.Int(BarKey) - FirstBarNumber, pick.Key, pick.IsMinor));
    }

    public static EditResult InsertBars(EditorScreen screen, ToolValues values) =>
        screen.Apply(new InsertBarsCommand(values.Int(BarKey) - FirstBarNumber, values.Int(CountKey), cutsHeldNotes: true));

    public static EditResult DeleteBars(EditorScreen screen, ToolValues values)
    {
        int first = values.Int(BarKey) - FirstBarNumber;
        return screen.Apply(new DeleteBarsCommand(first, first + values.Int(CountKey) - 1));
    }
}
