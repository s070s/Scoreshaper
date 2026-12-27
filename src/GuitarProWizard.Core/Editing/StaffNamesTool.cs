using AlphaTab.Model;

namespace GuitarProWizard.Core.Editing;

/// <summary>How the track names are written at the start of each line.</summary>
public enum StaffNameChoice
{
    /// <summary>The full name on the first line, the short name on the others.</summary>
    Full,

    /// <summary>The short name on every line.</summary>
    Short,

    /// <summary>No names.</summary>
    None,
}

/// <summary>
/// The song's own display rules for the track names and the tuning shown above the first line (alphaTab's <see cref="RenderStylesheet"/>), which a Guitar Pro save keeps.
/// A Guitar Pro file keeps no tuning choice for one track, so only the whole song is offered.
/// </summary>
public sealed record StaffNameStyle(
    TrackNamePolicy SingleTrackPolicy, TrackNamePolicy MultiTrackPolicy, TrackNameMode FirstSystemMode, TrackNameMode OtherSystemsMode,
    TrackNameOrientation FirstSystemOrientation, TrackNameOrientation OtherSystemsOrientation, bool ShowTunings)
{
    /// <summary>The rules the song has now.</summary>
    public static StaffNameStyle Of(Score score)
    {
        var style = score.Stylesheet;
        return new StaffNameStyle(style.SingleTrackTrackNamePolicy, style.MultiTrackTrackNamePolicy, style.FirstSystemTrackNameMode, style.OtherSystemsTrackNameMode,
            style.FirstSystemTrackNameOrientation, style.OtherSystemsTrackNameOrientation, style.GlobalDisplayTuning);
    }

    /// <summary>The rules of a choice: names across the line (long names written sideways overlap each other), one name or none.</summary>
    public static StaffNameStyle For(StaffNameChoice names, bool showTunings) => names switch
    {
        StaffNameChoice.None => new(TrackNamePolicy.Hidden, TrackNamePolicy.Hidden, TrackNameMode.ShortName, TrackNameMode.ShortName,
            TrackNameOrientation.Horizontal, TrackNameOrientation.Horizontal, showTunings),
        StaffNameChoice.Full => new(TrackNamePolicy.FirstSystem, TrackNamePolicy.AllSystems, TrackNameMode.FullName, TrackNameMode.ShortName,
            TrackNameOrientation.Horizontal, TrackNameOrientation.Horizontal, showTunings),
        _ => new(TrackNamePolicy.FirstSystem, TrackNamePolicy.AllSystems, TrackNameMode.ShortName, TrackNameMode.ShortName,
            TrackNameOrientation.Horizontal, TrackNameOrientation.Horizontal, showTunings),
    };

    public void ApplyTo(Score score)
    {
        var style = score.Stylesheet;
        style.SingleTrackTrackNamePolicy = SingleTrackPolicy;
        style.MultiTrackTrackNamePolicy = MultiTrackPolicy;
        style.FirstSystemTrackNameMode = FirstSystemMode;
        style.OtherSystemsTrackNameMode = OtherSystemsMode;
        style.FirstSystemTrackNameOrientation = FirstSystemOrientation;
        style.OtherSystemsTrackNameOrientation = OtherSystemsOrientation;
        style.GlobalDisplayTuning = ShowTunings;
    }
}

/// <summary>
/// The track name choice of a song. A song counts as having one when it is exactly one of the three looks of <see cref="StaffNameStyle.For"/> (all of them write the names across
/// the line; a reader gives a song without a choice names written sideways), so the choice survives a save and a song nobody chose for draws and prints exactly as before.
/// </summary>
public static class StaffNames
{
    /// <summary>The song's choice, or null when it has none.</summary>
    public static StaffNameChoice? Of(Score score)
    {
        var style = StaffNameStyle.Of(score);
        foreach (var choice in Enum.GetValues<StaffNameChoice>())
        {
            if (style with { ShowTunings = true } == StaffNameStyle.For(choice, true))
            {
                return choice;
            }
        }

        return null;
    }
}

/// <summary>
/// Chooses the track names (full, short or none; null leaves the names as the song has them) and whether the tuning shows above the first line, for the whole
/// song. One undo step.
/// </summary>
public sealed class StaffNamesCommand(StaffNameChoice? names, bool showTunings) : IEditCommand
{
    private StaffNameStyle? before;

    /// <summary>Valid after Apply: the undo list shows only commands that were applied.</summary>
    public string Description => "Set track names";

    public EditResult Apply(Score score)
    {
        before = StaffNameStyle.Of(score);
        var wanted = names is { } choice ? StaffNameStyle.For(choice, showTunings) : before with { ShowTunings = showTunings };
        if (before == wanted)
        {
            return EditResult.Refused("The track names and tunings are set like this already.");
        }

        wanted.ApplyTo(score);
        return EditResult.Done([.. Enumerable.Range(0, score.MasterBars.Count)]);
    }

    public void Undo(Score score) => before?.ApplyTo(score);
}

/// <summary>The settings and the run of the Track names window (View menu).</summary>
public static class StaffNamesTool
{
    internal const string NamesKey = "names";
    internal const string TuningsKey = "tunings";
    private const string ShowWords = "Show";
    private const string HideWords = "Hide";

    private static readonly (string Words, string Key, StaffNameChoice Choice)[] Choices =
    [
        ("Full", "full", StaffNameChoice.Full),
        ("Short", "short", StaffNameChoice.Short),
        ("None", "none", StaffNameChoice.None),
    ];

    /// <summary>The settings of the window.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Choice(NamesKey, "Track names", Choices[1].Words, [JumpTool.KeepChoice, .. Choices.Select(choice => choice.Words)])
            .WithKeys(["keep", .. Choices.Select(choice => choice.Key)])
            .Explained("The names at the start of each line, on the sheet and in print. Full writes the whole name on the first line and the short name after it."),
        ToolField.Choice(TuningsKey, "Tunings", ShowWords, [ShowWords, HideWords]).WithKeys(["show", "hide"])
            .Explained("The tuning of a track with an unusual tuning, written above the first line."),
    ];

    /// <summary>The window opens on the song's choice, never on what was typed last.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [NamesKey, TuningsKey];

    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        // A song without one of the three looks keeps its own: the window must not show it as one of them.
        var current = StaffNames.Of(screen.Score);
        string names = current is null ? JumpTool.KeepChoice : Choices.First(choice => choice.Choice == current).Words;
        return [(NamesKey, names), (TuningsKey, screen.Score.Stylesheet.GlobalDisplayTuning ? ShowWords : HideWords)];
    }

    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        string words = values.Text(NamesKey);
        var choice = Choices.FirstOrDefault(offered => offered.Words == words);
        if (choice.Words is null && words != JumpTool.KeepChoice)
        {
            return EditResult.Refused("Choose full names, short names or no names.");
        }

        StaffNameChoice? names = choice.Words is null ? null : choice.Choice;
        return screen.Apply(new StaffNamesCommand(names, values.Text(TuningsKey) != HideWords));
    }
}
