using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Editing;

/// <summary>One line of the Song check window: the kind, where it is (track name, bar and voice counted from 1) and what is wrong.</summary>
public sealed record SongCheckRow(SongCheckProblem Problem, string TrackName)
{
    public string Kind => Problem.KindName;

    public int Bar => Problem.BarIndex + 1;

    public int Voice => Problem.VoiceIndex + 1;

    /// <summary>The beat and what is wrong there, and for a long bar that Fix all cannot change, why it is left.</summary>
    public string Text => Problem.NotFixedReason.Length > 0 ? $"{Where}{Problem.Detail}. {Problem.NotFixedReason}" : $"{Where}{Problem.Detail}";

    private string Where => Problem.BeatIndex < 0 ? "" : $"beat {Problem.BeatNumber}: ";

    /// <summary>What a screen reader reads for the row.</summary>
    public override string ToString() => $"{Kind}, {TrackName}, bar {Bar}, voice {Voice}, {Text}";
}

/// <summary>
/// The logic of the Song check window (Check menu): the problems of the open song as rows, at most <see cref="SongCheck.MostLines"/>, a click goes to the note,
/// and Fix all runs <see cref="FixBarLengthsCommand"/> (one undo step) and reads the rows again. With <paramref name="onlyBarLengths"/> (Check bar lengths, F4)
/// only the wrong bar lengths are listed. The song is only read until Fix all.
/// </summary>
public sealed class SongCheckWindowState
{
    private readonly EditorScreen screen;
    private readonly bool onlyBarLengths;
    private int wrongCount;
    private int unusualCount;

    public SongCheckWindowState(EditorScreen screen, bool onlyBarLengths = false)
    {
        this.screen = screen;
        this.onlyBarLengths = onlyBarLengths;
        Refresh();
    }

    /// <summary>The first <see cref="SongCheck.MostLines"/> problems, in the order of <see cref="SongCheckKind"/>, then song order.</summary>
    public IReadOnlyList<SongCheckRow> Rows { get; private set; } = [];

    /// <summary>How many lines there are, also those that are not listed.</summary>
    public int Total => wrongCount + unusualCount;

    /// <summary>True when some listed bar length can be fixed (the Fix all button works).</summary>
    public bool CanFix { get; private set; }

    /// <summary>The sentence above the list; it says when only the bar lengths were looked at.</summary>
    public string Heading
    {
        get
        {
            string name = onlyBarLengths ? "Song check, bar lengths only" : "Song check";
            string otherFaults = onlyBarLengths ? $" {EditorMenuBar.CheckSongLine} looks for other faults." : "";
            string problems = wrongCount == 0 ? "no problems found" : Counts.Of(wrongCount, "problem");
            string unusual = unusualCount == 0 ? "" : $", {Counts.Of(unusualCount, "unusual place")}";
            string listed = Total > SongCheck.MostLines ? $" Showing the first {SongCheck.MostLines}." : "";
            return $"{name}: {problems}{unusual}.{listed}{(Total == 0 ? otherFaults : "")}";
        }
    }

    /// <summary>
    /// Puts the cursor on the row's beat and string, in its track, staff and voice; for a bar length on the first beat of the voice. At the start
    /// of the bar when the voice or the beat is not there any more.
    /// </summary>
    public void GoTo(SongCheckRow row)
    {
        screen.Selection.Clear();
        screen.Cursor.GoToBar(row.Problem.BarIndex, row.Problem.TrackIndex, row.Problem.StaffIndex);
        int beatIndex = Math.Max(row.Problem.BeatIndex, 0);
        var voice = SongCheck.VoiceOf(screen.Score, row.Problem);
        if (voice is null || beatIndex >= voice.Beats.Count)
        {
            return;
        }

        screen.Cursor.SetVoice(row.Voice);
        int? noteString = row.Problem.NoteString > 0 ? row.Problem.NoteString : null;
        screen.Cursor.MoveTo(voice.Beats[beatIndex], null, noteString, null);
    }

    /// <summary>Fixes every wrong bar length that can be fixed, as one undo step; refused with a plain sentence when none can.</summary>
    public EditResult FixAll()
    {
        var command = new FixBarLengthsCommand(SongCheck.BarLengths(screen.Score));
        var result = screen.Apply(command);
        Refresh();
        Rows = [.. Rows.Select(row => command.Refusals.TryGetValue(row.Problem, out string? reason) ? row with { Problem = row.Problem with { NotFixedReason = reason } } : row)];
        return result;
    }

    /// <summary>Checks the song again (after Fix all, or an undo made meanwhile).</summary>
    public void Refresh()
    {
        var problems = onlyBarLengths ? SongCheck.BarLengths(screen.Score) : SongCheck.Run(screen.Score);
        wrongCount = problems.Count(problem => problem.IsWrong);
        unusualCount = problems.Count - wrongCount;
        CanFix = problems.Any(problem => problem.IsFixable);
        var names = ShownTrackNames.Of(screen.Score);
        Rows = [.. problems.Take(SongCheck.MostLines).Select(problem => new SongCheckRow(problem, names[problem.TrackIndex]))];
    }
}
