using System.Globalization;
using System.Runtime.CompilerServices;
using AlphaTab.Model;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// Chooses how many bars a line of the sheet holds, for the whole song: Auto (as many as fit) or 1 to 8. The choice is the song's own systems layout
/// (<see cref="Score.DefaultSystemsLayout"/>), which a Guitar Pro save keeps. A page with one instrument follows the track's own number, and a list may name the
/// bars of single lines, so a chosen number goes into every track too and empties the lists. A Guitar Pro file keeps no line breaks, page size, margins,
/// scale or first-line indent, so none of those is offered. One undo step.
/// </summary>
public sealed class BarsPerLineCommand(int barsPerLine) : IEditCommand
{
    private double before;
    private bool wasChosen;
    private IList<double> linesBefore = [];
    private List<(double Default, IList<double> Lines)> tracksBefore = [];

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => "Set bars per line";

    public EditResult Apply(Score score)
    {
        before = score.DefaultSystemsLayout;
        wasChosen = BarsPerLineChoice.IsChosen(score);
        if (barsPerLine == BarsPerLineChoice.Of(score))
        {
            return EditResult.Refused(barsPerLine == 0 ? "The bars per line are on Auto already." : $"The bars per line are set to {barsPerLine} already.");
        }

        linesBefore = score.SystemsLayout;
        tracksBefore = [.. score.Tracks.Select(track => (track.DefaultSystemsLayout, track.SystemsLayout))];
        SetNumbers(score, barsPerLine == 0 ? BarsPerLineChoice.ReaderDefault : barsPerLine);
        // Auto leaves the lists: they are what the maker of the file set line by line.
        if (barsPerLine != 0)
        {
            EmptyLineLists(score);
        }

        BarsPerLineChoice.SetChosen(score, barsPerLine != 0);
        return EditResult.Done([.. Enumerable.Range(0, score.MasterBars.Count)]);
    }

    public void Undo(Score score)
    {
        score.DefaultSystemsLayout = before;
        score.SystemsLayout = linesBefore;
        foreach (var (track, old) in score.Tracks.Zip(tracksBefore))
        {
            track.DefaultSystemsLayout = old.Default;
            track.SystemsLayout = old.Lines;
        }

        BarsPerLineChoice.SetChosen(score, wasChosen);
    }

    private static void SetNumbers(Score score, int bars)
    {
        score.DefaultSystemsLayout = bars;
        foreach (var track in score.Tracks)
        {
            track.DefaultSystemsLayout = bars;
        }
    }

    private static void EmptyLineLists(Score score)
    {
        score.SystemsLayout = new List<double>();
        foreach (var track in score.Tracks)
        {
            track.SystemsLayout = new List<double>();
        }
    }
}

/// <summary>
/// The bars per line the user chose for this song. A file keeps only the number: alphaTab reads 3 for a file without one and Guitar Pro writes 4 into its songs,
/// chosen or not. A 3 or 4 therefore counts only when the user chose it in the app, which a save remembers beside the file (<see cref="PartStore"/>); every other
/// number counts by itself.
/// </summary>
public static class BarsPerLineChoice
{
    /// <summary>What alphaTab reads for a song that has no bars per line.</summary>
    internal const int ReaderDefault = 3;

    private const int GuitarProDefault = 4;

    /// <summary>A number a file may hold although nobody chose it.</summary>
    internal static bool IsUnclear(int bars) => bars is ReaderDefault or GuitarProDefault;

    private static readonly ConditionalWeakTable<Score, object> Chosen = [];

    public static bool IsChosen(Score score) => Chosen.TryGetValue(score, out _);

    internal static void SetChosen(Score score, bool chosen)
    {
        if (chosen)
        {
            Chosen.TryAdd(score, new object());
        }
        else
        {
            Chosen.Remove(score);
        }
    }

    /// <summary>The song's own bars per line, 1 to 8, or 0 (Auto) when it has none.</summary>
    public static int Of(Score score)
    {
        int bars = (int)score.DefaultSystemsLayout;
        bool isChosen = IsChosen(score) || !IsUnclear(bars);
        return isChosen && bars is >= 1 and <= SheetRules.MostBarsPerLine ? bars : 0;
    }

    /// <summary>The sheet settings with the song's own bars per line where the song has one; the same object when it has none.</summary>
    public static SheetSettings Apply(Score score, SheetSettings sheet)
    {
        int bars = Of(score);
        return bars == 0 ? sheet : sheet.WithBarsPerLine(bars);
    }
}

/// <summary>The settings and the run of the Bars per line window (View menu).</summary>
public static class BarsPerLineTool
{
    internal const string BarsKey = "bars";
    private const string AutoWords = "Auto";

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(BarsKey, "Bars per line", AutoWords, [AutoWords, .. Enumerable.Range(1, SheetRules.MostBarsPerLine).Select(bars => bars.ToString(CultureInfo.InvariantCulture))])
            .WithKeys(["auto", .. Enumerable.Range(1, SheetRules.MostBarsPerLine).Select(bars => bars.ToString(CultureInfo.InvariantCulture))])
            .Explained("How many bars each line of the sheet and the print holds. Auto fits as many as look good."),
    ];

    /// <summary>The window opens on the song's choice, never on what was typed last.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [BarsKey];

    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        int bars = BarsPerLineChoice.Of(screen.Score);
        return [(BarsKey, bars == 0 ? AutoWords : bars.ToString(CultureInfo.InvariantCulture))];
    }

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        string text = values.Text(BarsKey);
        if (text == AutoWords)
        {
            return screen.Apply(new BarsPerLineCommand(0));
        }

        bool isNumber = int.TryParse(text, CultureInfo.InvariantCulture, out int bars) && bars is >= 1 and <= SheetRules.MostBarsPerLine;
        return isNumber ? screen.Apply(new BarsPerLineCommand(bars)) : EditResult.Refused($"Choose Auto or a number of bars from 1 to {SheetRules.MostBarsPerLine}.");
    }
}
