namespace GuitarProWizard.Core.Library;

/// <summary>
/// Which songs a page of All settings has read, so the same songs are not read again. A reading that is stopped before its end
/// is forgotten, so opening the page again reads them.
/// </summary>
public sealed class ReadingMark
{
    private string key = "";
    private bool isFinished;

    public bool IsNeeded(string wanted) => key != wanted;

    public void Start(string wanted)
    {
        key = wanted;
        isFinished = false;
    }

    public void Finish() => isFinished = true;

    /// <summary>A finished reading stays; one still at work is forgotten.</summary>
    public void Stop()
    {
        if (!isFinished)
        {
            key = "";
        }
    }

    public void Forget() => key = "";
}
