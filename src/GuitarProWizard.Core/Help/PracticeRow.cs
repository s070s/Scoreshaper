namespace GuitarProWizard.Core.Help;

/// <summary>Which row the practice controls (marked bars, line, picture, Loop, Speed) belong to.</summary>
public static class PracticeRow
{
    /// <summary>
    /// The chosen row, else the playing one: a search can take the choice away while the part still sounds. A part that starts again
    /// (a new speed or loop) plays no row for a moment, so the controls keep theirs.
    /// </summary>
    public static T? Of<T>(T? chosen, T? playing, T? current, bool isRestarting)
        where T : class => chosen ?? playing ?? (isRestarting ? current : null);
}
