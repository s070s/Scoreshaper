using AlphaTab.Model;

namespace GuitarProWizard.Core.Loading;

/// <summary>
/// An old Guitar Pro file stores both hands as soon as one is given, and "none" for the other. alphaTab reads that as the mark of an open string and draws a
/// 0 beside the note, so it becomes "no finger given".
/// </summary>
internal static class UnknownFingerFixer
{
    public static void Fix(Score score)
    {
        foreach (var note in Building.ScoreFacts.AllNotes(score))
        {
            if (note.LeftHandFinger == Fingers.NoOrDead)
            {
                note.LeftHandFinger = Fingers.Unknown;
            }

            if (note.RightHandFinger == Fingers.NoOrDead)
            {
                note.RightHandFinger = Fingers.Unknown;
            }
        }
    }
}
