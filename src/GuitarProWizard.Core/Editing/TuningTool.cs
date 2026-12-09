using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the run of the Tuning tool: the number of strings (3 to 10) and the pitch of each string of the cursor's track, as one undo step
/// (<see cref="SetTuningCommand"/> through <see cref="TuningWindowState"/>, which the tuning window uses too). The notes keep their sound (frets and strings
/// move) or their frets (they sound different). Notes that no longer fit a string are listed by bar and beat and nothing is written.
/// </summary>
public static class TuningTool
{
    /// <summary>The group of the instrument setup tools in the Tools menus.</summary>
    public const string Group = "Instrument";

    private const string StringsKey = "strings";
    private const string EndKey = "end";
    private const string TuningKey = "tuning";
    private const string KeepKey = "keep";
    private const string LowEnd = "Low end";
    private const string HighEnd = "High end";
    private const string KeepSound = "Keep the sound";
    private const string KeepFrets = "Keep the frets";
    private const int AsNow = 0;

    /// <summary>The settings of the Tuning dialog.</summary>
    public static IReadOnlyList<ToolField> Fields { get; } =
    [
        ToolField.Number(StringsKey, $"Strings ({AsNow} = as now, else {Tunings.MinimumStrings}-{Tunings.MostStrings})", AsNow, AsNow, Tunings.MostStrings),
        ToolField.Choice(EndKey, "Add or remove strings at", LowEnd, LowEnd, HighEnd),
        ToolField.Text(TuningKey, "Tuning (notes, lowest string first; empty = as now)", "", CheckTuning),
        ToolField.Choice(KeepKey, "Notes", KeepSound, KeepSound, KeepFrets),
    ];

    /// <summary>Sets the strings of the cursor's track, as one undo step.</summary>
    public static EditResult Run(EditorScreen screen, ToolValues values)
    {
        var state = new TuningWindowState(screen.Score, screen.ActiveTrack);
        var planned = Plan(state, values);
        return planned.Success ? state.ApplyWithoutQuestion(screen) : planned;
    }

    /// <summary>The sentence under the settings: the strings the track gets and how the notes are kept.</summary>
    public static string Preview(EditorScreen screen, ToolValues values)
    {
        var state = new TuningWindowState(screen.Score, screen.ActiveTrack);
        var planned = Plan(state, values);
        if (!planned.Success)
        {
            return planned.Message;
        }

        string notes = string.Join(" ", Enumerable.Range(0, state.StringCount).Select(state.NoteName));
        string kept = values.Text(KeepKey) == KeepFrets ? "the notes keep their frets" : "the notes keep their sound";
        return $"{state.StringCount} strings, {state.TuningName} ({notes}); {kept}.";
    }

    /// <summary>Puts the settings into the state: the typed tuning, else the new number of strings. A plain sentence when it cannot.</summary>
    private static EditResult Plan(TuningWindowState state, ToolValues values)
    {
        if (state.StringCount == 0)
        {
            return EditResult.Refused("This instrument has no strings, so it has no tuning.");
        }

        state.Keep = values.Text(KeepKey) == KeepFrets ? TuningKeep.Frets : TuningKeep.Sound;
        int strings = values.Int(StringsKey);
        string typed = values.Text(TuningKey).Trim();
        if (typed.Length == 0)
        {
            return strings == AsNow ? EditResult.Done([]) : state.SetStringCount(strings, values.Text(EndKey) == LowEnd);
        }

        if (!Tunings.TryParseCustom(typed, out int[] pitches, out string error))
        {
            return EditResult.Refused(error);
        }

        bool disagrees = strings != AsNow && strings != pitches.Length;
        return disagrees ? EditResult.Refused($"Strings says {strings}, but the tuning lists {pitches.Length} notes.") : state.SetTuning(pitches);
    }

    private static string CheckTuning(string text) => text.Trim().Length == 0 || Tunings.TryParseCustom(text, out _, out string error) ? "" : error;
}
