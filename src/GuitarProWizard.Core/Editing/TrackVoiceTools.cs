using System.Globalization;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the runs of the Voice menu's Merge tracks as voices… (a window: which tracks), Merge voices into chords (no window) and the Edit menu's Split into tracks…
/// (a window: split the voices or a chord by pitch).
/// </summary>
public static class TrackVoiceTools
{
    public const string KeepKey = "keep";
    public const string AddKey = "add";
    public const string SplitKey = "split";
    public const string PitchKey = "pitch";
    public const string VoicesChoice = "Voices";
    public const string ChordChoice = "Chord by pitch";

    private const string DefaultSplitPitch = "C4";
    private const string ChooseKept = "Choose the track that stays.";
    private const string KeptAddedToItself = "The track that stays cannot be added to itself.";

    public static IReadOnlyList<ToolField> MergeFields { get; } =
    [
        ToolField.SongChoice(KeepKey, "Keep").Explained("This track keeps the others as voices of its staff."),
        ToolField.SongTicks(AddKey, "Add as voices")
            .Explained("The ticked tracks become voices of the kept track, in the order of the song, and leave the song as tracks."),
    ];

    /// <summary>The window opens with the tracks of the open song, never with those chosen in another one.</summary>
    public static IReadOnlyList<string> ForgottenKeys { get; } = [KeepKey, AddKey];

    /// <summary>Every track by number and name, for the drop-down and for the tick boxes.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> SongChoices(EditorScreen screen)
    {
        var choices = screen.Score.Tracks.Select((track, index) => string.Create(CultureInfo.InvariantCulture, $"{index + 1}: {track.Name}")).ToList();
        return new Dictionary<string, IReadOnlyList<string>> { [KeepKey] = choices, [AddKey] = choices };
    }

    public static IReadOnlyList<ToolField> SplitFields { get; } =
    [
        ToolField.Choice(SplitKey, "Split", VoicesChoice, VoicesChoice, ChordChoice).WithKeys("voices", "chord")
            .Explained("Voices: voice 2, 3 and 4 each go to a new track, named after the track. Chord by pitch: the notes from the pitch up go to one new track, the rest stay."),
        ToolField.Pitch(PitchKey, "Split at", DefaultSplitPitch).ShownOnlyWhen(SplitKey, ChordChoice)
            .Explained("The notes from this pitch up go to the new track."),
    ];

    /// <summary>The window opens on the cursor's track and the next one (the last track alone: the one before it).</summary>
    public static IReadOnlyList<(string Key, string Text)> StartWith(EditorScreen screen)
    {
        var choices = SongChoices(screen)[KeepKey];
        int first = Math.Min(screen.Cursor.Track, Math.Max(choices.Count - 2, 0));
        string next = choices.Count > 1 ? (first + 2).ToString(CultureInfo.InvariantCulture) : "";
        return [(KeepKey, choices[first]), (AddKey, next)];
    }

    public static EditResult MergeTracksRun(EditorScreen screen, ToolValues values)
    {
        // The choice is "2: Bass"; the ticks are numbers such as "1 3".
        int kept = NumberAtStart(values.Text(KeepKey));
        if (kept == 0)
        {
            return EditResult.Refused(ChooseKept);
        }

        var added = values.Text(AddKey).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(NumberAtStart).Order().Distinct().ToList();
        if (added.Contains(kept))
        {
            return EditResult.Refused(KeptAddedToItself);
        }

        return screen.Apply(new MergeTracksAsVoicesCommand([kept - 1, .. added.Select(number => number - 1)]));
    }

    public static EditResult MergeVoicesRun(EditorScreen screen) => screen.Apply(new MergeVoicesCommand(screen.Selection.Items));

    public static EditResult SplitRun(EditorScreen screen, ToolValues values) =>
        values.Text(SplitKey) == ChordChoice
            ? screen.Apply(new SplitChordByPitchCommand(screen.Cursor.Track, values.Pitch(PitchKey)))
            : screen.Apply(new SplitVoicesIntoTracksCommand(screen.Cursor.Track));

    /// <summary>The number a text starts with; 0 when it does not start with one.</summary>
    private static int NumberAtStart(string text)
    {
        string digits = new([.. text.TakeWhile(char.IsAsciiDigit)]);
        return int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ? number : 0;
    }
}
