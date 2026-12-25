using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Editing;

/// <summary>The two parts of the Editor's music area that take keys.</summary>
public enum MusicPart
{
    Score,
    Roll,
}

/// <summary>Which part of the music takes the keys when a button, a list or a box gives them back (the split view shows both).</summary>
public static class MusicFocus
{
    /// <summary>The only part on screen; in the split view the roll after a click inside the roll, else the part that had the keys last.</summary>
    public static MusicPart PartFor(MusicViewKind view, MusicPart last, bool isClickFromRoll) => view switch
    {
        MusicViewKind.Score => MusicPart.Score,
        MusicViewKind.Roll => MusicPart.Roll,
        _ => isClickFromRoll ? MusicPart.Roll : last,
    };
}
