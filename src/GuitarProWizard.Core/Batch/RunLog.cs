using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Core.Batch;

/// <summary>Thread-safe log with timestamps; written to log.txt at the end of a run.</summary>
public sealed class RunLog
{
    private readonly object gate = new();
    private readonly List<string> lines = [];
    private readonly Action<string>? onLine;

    public RunLog(Action<string>? onLine = null)
    {
        this.onLine = onLine;
    }

    public void Write(string message)
    {
        string line = $"{FileDates.Text(DateTime.Now, "yyyy-MM-dd HH:mm:ss")}  {message}";
        lock (gate)
        {
            lines.Add(line);
        }

        onLine?.Invoke(line);
    }

    public IReadOnlyList<string> Lines
    {
        get
        {
            lock (gate)
            {
                return [.. lines];
            }
        }
    }
}
