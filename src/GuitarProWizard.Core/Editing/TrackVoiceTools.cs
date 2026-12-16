using System.Globalization;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// The settings and the runs of the Edit menu's Merge tracks as voices… (a window: which tracks), Merge voices into chords (no window) and Split into tracks…
/// (a window: split the voices or a chord by pitch).
/// </summary>
public static class TrackVoiceTools
{
    public const string TracksKey = "tracks";
    public const string SplitKey = "split";
    public const string PitchKey = "pitch";
    public const string VoicesChoice = "Voices";
    public const string ChordChoice = "Chord by pitch";

    private const string DefaultSplitPitch = "C4";

    public static IReadOnlyList<ToolField> MergeFields { get; } =
    [
        ToolField.Text(TracksKey, "Tracks", "", CheckTracks)
            .Explained("The numbers of the tracks in the track list, with spaces between, for example 1 3. The first track keeps the others as voices of its staff, and the others leave the song."),
    ];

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
        int count = screen.Score.Tracks.Count;
        int first = Math.Min(screen.Cursor.Track, Math.Max(count - 2, 0));
        return [(TracksKey, string.Join(' ', Enumerable.Range(first, Math.Min(2, count)).Select(index => (index + 1).ToString(CultureInfo.InvariantCulture))))];
    }

    public static EditResult MergeTracksRun(EditorScreen screen, ToolValues values)
    {
        string text = values.Text(TracksKey);
        string problem = CheckTracks(text);
        return problem.Length > 0 ? EditResult.Refused(problem) : screen.Apply(new MergeTracksAsVoicesCommand(ParseTracks(text)));
    }

    public static EditResult MergeVoicesRun(EditorScreen screen) => screen.Apply(new MergeVoicesCommand(screen.Selection.Items));

    public static EditResult SplitRun(EditorScreen screen, ToolValues values) =>
        values.Text(SplitKey) == ChordChoice
            ? screen.Apply(new SplitChordByPitchCommand(screen.Cursor.Track, values.Pitch(PitchKey)))
            : screen.Apply(new SplitVoicesIntoTracksCommand(screen.Cursor.Track));

    /// <summary>"" when the text is track numbers (from 1) with spaces or commas between, else the sentence.</summary>
    public static string CheckTracks(string text)
    {
        var words = Words(text);
        bool allNumbers = words.All(word => int.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out int number) && number > 0);
        return words.Length > 0 && allNumbers ? "" : "Type the numbers of the tracks, for example 1 3.";
    }

    /// <summary>The 0-based track numbers, in the order typed (the first is the track that is kept); the text must pass <see cref="CheckTracks"/>.</summary>
    public static List<int> ParseTracks(string text) => [.. Words(text).Select(word => int.Parse(word, CultureInfo.InvariantCulture) - 1)];

    private static string[] Words(string text) => text.Split([' ', ',', ';'], StringSplitOptions.RemoveEmptyEntries);
}
