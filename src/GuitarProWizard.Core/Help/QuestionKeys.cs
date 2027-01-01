namespace GuitarProWizard.Core.Help;

/// <summary>
/// A question that a running job asks comes up at any time, over any page: a key meant for what was in front must not
/// answer it. Used for Enter, Space and Esc.
/// </summary>
public static class QuestionKeys
{
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(1);

    /// <summary>True for a key the question does not take: one held down from before, or one that comes too soon.</summary>
    public static bool IsIgnored(TimeSpan sinceShown, bool isRepeat) => isRepeat || sinceShown < Wait;
}
