using System.Globalization;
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

    /// <summary>Every window opens on the bar the musician is in, never on the bar of the last run.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [BarKey];

    /// <summary>As <see cref="ForgottenKeys"/>; Delete bars also forgets the number of bars, which decides how much goes.</summary>
    public static IReadOnlyList<string> DeleteForgottenKeys { get; } = [BarKey, CountKey];

    /// <summary>The first selected bar, else the cursor's bar.</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        var selected = SelectedBars(screen);
        int first = selected.Count > 0 ? selected.Min() : screen.Cursor.BarInSong;
        return [(BarKey, Text(first + FirstBarNumber))];
    }

    /// <summary>As <see cref="StartWith"/>, with the number of selected bars (first to last, else 1).</summary>
    public static IReadOnlyList<(string Key, string Text)> StartDeleteWith(EditorScreen screen)
    {
        var selected = SelectedBars(screen);
        int count = selected.Count > 0 ? selected.Max() - selected.Min() + 1 : 1;
        return [.. StartWith(screen), (CountKey, Text(count))];
    }

    public static string PreviewInsert(EditorScreen screen, ToolValues values)
    {
        int bar = values.Int(BarKey);
        int count = values.Int(CountKey);
        int barCount = screen.Score.MasterBars.Count;
        if (bar > barCount + 1)
        {
            return BarLayout.NoSuchBar(screen.Score);
        }

        string bars = count == 1 ? "1 empty bar goes" : $"{count} empty bars go";
        return bar > barCount ? $"{bars} in at the end of the song." : $"{bars} in before bar {bar}.";
    }

    public static string PreviewDelete(EditorScreen screen, ToolValues values)
    {
        int first = values.Int(BarKey);
        int barCount = screen.Score.MasterBars.Count;
        if (first > barCount)
        {
            return BarLayout.NoSuchBar(screen.Score);
        }

        int last = Math.Min(first + values.Int(CountKey) - 1, barCount);
        return last == first ? $"Bar {first} is taken out of every track." : $"Bars {first} to {last} are taken out of every track.";
    }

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
        screen.Apply(new InsertBarsCommand(values.Int(BarKey) - FirstBarNumber, values.Int(CountKey), cutsHeldNotes: true, isChosenByUser: true));

    public static EditResult DeleteBars(EditorScreen screen, ToolValues values)
    {
        int first = values.Int(BarKey) - FirstBarNumber;
        return screen.Apply(new DeleteBarsCommand(first, first + values.Int(CountKey) - 1));
    }

    private static List<int> SelectedBars(EditorScreen screen) => [.. screen.Selection.Items.Select(item => item.Position.Bar)];

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
