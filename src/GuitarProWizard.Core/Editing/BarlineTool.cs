using System.Globalization;
using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Makes the line at the end of a bar a double barline, or a normal one again, for every track. Only the double barline is offered: a Guitar Pro file keeps
/// that one (the other styles come back as a normal line) and the last bar always ends with the final line. A repeat sign has its own window (Repeat).
/// </summary>
public sealed class SetBarlineCommand(int barIndex, bool isDouble) : IEditCommand
{
    private bool wasDouble;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => isDouble ? "Set double barline" : "Set normal barline";

    /// <summary>Whether the line at the end of the bar is a double barline (alphaTab marks the flag obsolete, but its Guitar Pro reader, writer and drawing still use it).</summary>
    public static bool IsDouble(MasterBar masterBar) => DoubleBarFlag().GetValue(masterBar) is true;

    /// <summary>Sets or clears the double barline flag of a bar; the song's other code (a copied section) uses it too.</summary>
    public static void SetDouble(MasterBar masterBar, bool value) => DoubleBarFlag().SetValue(masterBar, value);

    public EditResult Apply(Score score)
    {
        if (barIndex < 0 || barIndex >= score.MasterBars.Count)
        {
            return EditResult.Refused(BarLayout.NoSuchBar(score));
        }

        var masterBar = score.MasterBars[barIndex];
        if (barIndex == score.MasterBars.Count - 1)
        {
            return EditResult.Refused("The last bar ends with the final barline already.");
        }

        wasDouble = IsDouble(masterBar);
        if (wasDouble == isDouble)
        {
            return EditResult.Refused($"Bar {barIndex + 1} ends with a {(isDouble ? "double" : "normal")} barline already.");
        }

        SetDouble(masterBar, isDouble);
        return EditResult.Done([barIndex]);
    }

    public void Undo(Score score) => SetDouble(score.MasterBars[barIndex], wasDouble);

    // Reflection keeps the obsolete-member warning rule as it is; the property is the only way to a double barline a Guitar Pro file keeps.
    private static System.Reflection.PropertyInfo DoubleBarFlag() => typeof(MasterBar).GetProperty("IsDoubleBar")!;
}

/// <summary>The settings and the run of the Barline window (Bar menu): the bar and its line, Normal or Double.</summary>
public static class BarlineTool
{
    internal const string BarKey = "bar";
    internal const string TypeKey = "type";
    internal const string Normal = "Normal";
    internal const string Double = "Double";

    private const int MostBars = 99999;

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(BarKey, "Bar", 1, 1, MostBars).Explained("The bar whose end line changes."),
        ToolField.Choice(TypeKey, "Barline", Normal, [Normal, Double]).WithKeys(["normal", "double"])
            .Explained("The line at the end of the bar. The last bar always ends with the final barline."),
    ];

    /// <summary>The window opens on the cursor's bar and the line it has now, never on what was typed last.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [BarKey, TypeKey];

    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen) =>
    [
        (BarKey, (screen.Cursor.BarInSong + 1).ToString(CultureInfo.InvariantCulture)),
        (TypeKey, SetBarlineCommand.IsDouble(screen.Score.MasterBars[screen.Cursor.BarInSong]) ? Double : Normal),
    ];

    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new SetBarlineCommand(values.Int(BarKey) - 1, values.Text(TypeKey) == Double));
}
