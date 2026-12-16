using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Chooses which bar numbers the sheet and the print show, for the whole song: every bar, the first bar of each line, or none. The choice is the song's own display
/// rule, so a Guitar Pro save keeps it. A Guitar Pro file keeps no number choice for one bar. alphaTab counts a pickup bar as bar 1. One undo step.
/// </summary>
public sealed class BarNumbersCommand(BarNumberDisplay display) : IEditCommand
{
    private BarNumberDisplay before;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => "Set bar numbers";

    public EditResult Apply(Score score)
    {
        before = score.Stylesheet.BarNumberDisplay;
        if (before == display)
        {
            return EditResult.Refused($"The bar numbers are set to {BarNumberTool.WordsOf(display)} already.");
        }

        score.Stylesheet.BarNumberDisplay = display;
        return EditResult.Done([.. Enumerable.Range(0, score.MasterBars.Count)]);
    }

    public void Undo(Score score) => score.Stylesheet.BarNumberDisplay = before;
}

/// <summary>The settings and the run of the Bar numbers window (View menu).</summary>
public static class BarNumberTool
{
    internal const string DisplayKey = "numbers";

    private static readonly (string Words, string Key, BarNumberDisplay Display)[] Choices =
    [
        ("Every bar", "every", BarNumberDisplay.AllBars),
        ("First bar of each line", "line", BarNumberDisplay.FirstOfSystem),
        ("Never", "never", BarNumberDisplay.Hide),
    ];

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(DisplayKey, "Show bar numbers", Choices[1].Words, [.. Choices.Select(choice => choice.Words)]).WithKeys([.. Choices.Select(choice => choice.Key)])
            .Explained("Small numbers above the staff, on the sheet and in print. A pickup bar counts as bar 1."),
    ];

    /// <summary>The window opens on the song's choice, never on what was typed last.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [DisplayKey];

    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen) => [(DisplayKey, WordsOf(screen.Score.Stylesheet.BarNumberDisplay))];

    public static string WordsOf(BarNumberDisplay display) => Choices.First(choice => choice.Display == display).Words;

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var choice = Choices.FirstOrDefault(offered => offered.Words == values.Text(DisplayKey));
        return choice.Words is null ? EditResult.Refused("Choose every bar, the first bar of each line, or never.") : screen.Apply(new BarNumbersCommand(choice.Display));
    }
}
