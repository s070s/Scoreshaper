using AlphaTab.Model;
using GuitarProWizard.Core.Building;
using GuitarProWizard.Core.Validation;

namespace GuitarProWizard.Core.Editing;

/// <summary>
/// What is kept beside a song because a Guitar Pro file cannot hold it, for a copy made by writing and reading such a file: the exact values of the
/// notes (the swing is one of them), the trill speeds, each track's keyswitch map, pitch range, colour and own mixer levels, the volume and pan changes inside the song, and the jump faults the song was opened with.
/// </summary>
internal static class EditorExtras
{
    /// <summary>Gives the copy all of it. Call this right after the copy is read, while its tracks and notes are still those of the source.</summary>
    public static void CopyAll(Score source, Score target)
    {
        NotePerformances.CopyAll(source, target);
        CopyTrillSpeeds(source, target);
        CopyTrackValues(source, target);
        JumpCheck.CopyOpened(source, target);
        SongLevelChanges.Replace(target, SongLevelChanges.Of(source));
    }

    private static void CopyTrillSpeeds(Score source, Score target)
    {
        var sourceNotes = ScoreFacts.AllNotes(source).ToList();
        var targetNotes = ScoreFacts.AllNotes(target).ToList();
        if (sourceNotes.Count != targetNotes.Count)
        {
            return;
        }

        for (int index = 0; index < sourceNotes.Count; index++)
        {
            if (sourceNotes[index].IsTrill)
            {
                targetNotes[index].TrillSpeed = sourceNotes[index].TrillSpeed;
            }
        }
    }

    private static void CopyTrackValues(Score source, Score target)
    {
        for (int index = 0; index < Math.Min(source.Tracks.Count, target.Tracks.Count); index++)
        {
            KeyswitchMaps.Set(target.Tracks[index], KeyswitchMaps.Of(source.Tracks[index]));
            TrackRanges.Set(target.Tracks[index], TrackRanges.Custom(source.Tracks[index]));
            TrackColours.Set(target.Tracks[index], TrackColours.Of(source.Tracks[index]));
            TrackOwnLevels.HandOver(source.Tracks[index], target.Tracks[index]);
            CopyDrumKit(source.Tracks[index], target.Tracks[index]);
        }
    }

    // Reading a Guitar Pro file sets the sound number of a drum track to 0, which is the standard kit.
    private static void CopyDrumKit(Track source, Track target)
    {
        if (target.IsPercussion)
        {
            target.PlaybackInfo.Program = source.PlaybackInfo.Program;
        }
    }
}
