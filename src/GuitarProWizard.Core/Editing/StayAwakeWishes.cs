namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What keeps the PC awake: the screen while a song plays where it can be seen, and the PC itself (the screen may go dark) while work goes on.
/// <paramref name="ask"/> takes the flags of Windows' SetThreadExecutionState and is called only when their sum changes. Use it from one thread.
/// </summary>
public sealed class StayAwakeWishes(Action<uint> ask)
{
    public const uint Continuous = 0x80000000;
    public const uint SystemRequired = 0x00000001;
    public const uint DisplayRequired = 0x00000002;

    private bool wantsScreen;
    private int jobs;
    private int questions;
    private uint asked = Continuous;

    /// <summary>True while a song plays where the person can see it.</summary>
    public void WantScreen(bool isWanted)
    {
        wantsScreen = isWanted;
        AskWhenChanged();
    }

    /// <summary>A run or another long job began; each needs its <see cref="EndWork"/>.</summary>
    public void BeginWork()
    {
        jobs++;
        AskWhenChanged();
    }

    public void EndWork()
    {
        jobs = Math.Max(0, jobs - 1);
        AskWhenChanged();
    }

    /// <summary>Asks the person something for a job: while it waits for the answer that job does not keep the PC awake.</summary>
    public T WhileAsking<T>(Func<T> question)
    {
        questions++;
        AskWhenChanged();
        try
        {
            return question();
        }
        finally
        {
            questions--;
            AskWhenChanged();
        }
    }

    private void AskWhenChanged()
    {
        uint wanted = Continuous;
        if (wantsScreen)
        {
            wanted |= DisplayRequired | SystemRequired;
        }

        if (jobs > questions)
        {
            wanted |= SystemRequired;
        }

        if (wanted == asked)
        {
            return;
        }

        asked = wanted;
        ask(wanted);
    }
}
