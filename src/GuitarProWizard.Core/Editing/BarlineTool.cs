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
    private List<(Bar Bar, BarLineStyle Left, BarLineStyle Right)> oldLines = [];

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => isDouble ? "Set double barline" : "Set normal barline";

    /// <summary>Whether the line at the end of the bar is a double barline (alphaTab marks the flag obsolete, but its Guitar Pro reader, writer and drawing still use it).</summary>
    public static bool IsDouble(MasterBar masterBar) => DoubleBarFlag().GetValue(masterBar) is true;

    /// <summary>Sets or clears the double barline flag of a bar; the song's other code (a copied section) uses it too.</summary>
    public static void SetDouble(MasterBar masterBar, bool value) => DoubleBarFlag().SetValue(masterBar, value);

    /// <summary>
    /// Whether a double barline stands at the end of the bar: the flag, or a line that an opened file gave only to the bars of the staves
    /// (at the end of the bar, or at the start of the next one).
    /// </summary>
    public static bool IsShownDouble(Score score, int barIndex)
    {
        if (IsDouble(score.MasterBars[barIndex]))
        {
            return true;
        }

        if (barIndex == score.MasterBars.Count - 1 || score.Tracks.Count == 0)
        {
            return false;
        }

        var staff = score.Tracks[0].Staves[0];
        return staff.Bars[barIndex].GetActualBarLineRight() == BarLineStyle.LightLight || staff.Bars[barIndex + 1].BarLineLeft == BarLineStyle.LightLight;
    }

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

        if (IsShownDouble(score, barIndex) == isDouble)
        {
            return EditResult.Refused($"Bar {barIndex + 1} ends with a {(isDouble ? "double" : "normal")} barline already.");
        }

        wasDouble = IsDouble(masterBar);
        var staves = BarLayout.StavesOf(score);
        var lineBars = staves.SelectMany(staff => new[] { staff.Bars[barIndex], staff.Bars[barIndex + 1] });
        oldLines = lineBars.Select(bar => (bar, bar.BarLineLeft, bar.BarLineRight)).ToList();
        SetDouble(masterBar, isDouble);
        // The line of each staff's bar is drawn before the flag is looked at, so it must not say anything of its own.
        staves.ForEach(staff => staff.Bars[barIndex].BarLineRight = BarLineStyle.Automatic);
        if (!isDouble)
        {
            var next = staves.Select(staff => staff.Bars[barIndex + 1]).Where(bar => bar.BarLineLeft == BarLineStyle.LightLight).ToList();
            next.ForEach(bar => bar.BarLineLeft = BarLineStyle.Automatic);
        }

        return EditResult.Done([barIndex]);
    }

    public void Undo(Score score)
    {
        SetDouble(score.MasterBars[barIndex], wasDouble);
        oldLines.ForEach(old => (old.Bar.BarLineLeft, old.Bar.BarLineRight) = (old.Left, old.Right));
    }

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
        (TypeKey, SetBarlineCommand.IsShownDouble(screen.Score, screen.Cursor.BarInSong) ? Double : Normal),
    ];

    public static EditResult Run(EditorScreen screen, ToolValues values) =>
        screen.Apply(new SetBarlineCommand(values.Int(BarKey) - 1, values.Text(TypeKey) == Double));
}
