namespace GuitarProWizard.Core.Batch;

/// <summary>
/// The question before Process moves exact copies to the Recycle Bin. The window starts it around the run and the copy
/// check asks it once, so the batch code needs no extra parameter. The command line cannot ask: with --move-copies it starts a question that always says yes,
/// without it there is none and the copies stay.
/// </summary>
public sealed class RecycleBinQuestion
{
    private const int MostKeptFilesNamed = 3;

    private static readonly AsyncLocal<RecycleBinQuestion?> CurrentQuestion = new();

    private readonly Func<string, bool> askYesNo;

    /// <param name="askYesNo">Gets the question text; true = move the copies.</param>
    public RecycleBinQuestion(Func<string, bool> askYesNo)
    {
        this.askYesNo = askYesNo;
    }

    /// <summary>The question of the run on this thread (the run's worker threads inherit it); null when there is none.</summary>
    public static RecycleBinQuestion? Current => CurrentQuestion.Value;

    /// <summary>Makes this the question of the runs started from here until the scope is disposed.</summary>
    public IDisposable Use()
    {
        CurrentQuestion.Value = this;
        return new Scope();
    }

    /// <summary>"Move 2 identical copies to the Recycle Bin? Kept: Alpha.atex. Preview lists every copy." (more than 3 kept files: "and 2 more").</summary>
    public static string TextFor(int copyCount, IReadOnlyList<string> keptFileNames)
    {
        string copies = copyCount == 1 ? "1 identical copy" : $"{copyCount} identical copies";
        string kept = string.Join(", ", keptFileNames.Take(MostKeptFilesNamed));
        int more = keptFileNames.Count - MostKeptFilesNamed;
        string andMore = more > 0 ? $" and {more} more" : "";
        return $"Move {copies} to the Recycle Bin? Kept: {kept}{andMore}. Preview lists every copy.";
    }

    /// <summary>True when the copies may be moved.</summary>
    public bool Ask(int copyCount, IReadOnlyList<string> keptFileNames)
    {
        // The time somebody needs to answer is no working time of the run.
        using (RunClock.Current?.Hold())
        {
            return askYesNo(TextFor(copyCount, keptFileNames));
        }
    }

    private sealed class Scope : IDisposable
    {
        public void Dispose() => CurrentQuestion.Value = null;
    }
}
