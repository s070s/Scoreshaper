using GuitarProWizard.Core.Audio;

namespace GuitarProWizard.Core.Batch;

/// <summary>Why a song was skipped; each reason gets its own chip on the results card.</summary>
public enum SkipKind { None, DemoLimit, ExactCopy, SameMusic, AlreadyThere, WaitingForKey, NothingToSave, NeedsChecking }

/// <summary>Tells the reasons for a skipped song apart, from what the run recorded on the song.</summary>
public static class SkipKinds
{
    public static SkipKind Of(FileReport file)
    {
        if (file.Status != FileStatus.Skipped)
        {
            return SkipKind.None;
        }

        if (file.Reason.StartsWith(BatchProcessor.OverTheLimitStart, StringComparison.Ordinal))
        {
            return SkipKind.DemoLimit;
        }

        if (file.Reason.StartsWith(AudioCheckFile.NeedsCheckingStart, StringComparison.Ordinal))
        {
            return SkipKind.NeedsChecking;
        }

        if (file.ExactCopyOf.Length > 0)
        {
            return SkipKind.ExactCopy;
        }

        bool partsRepeatOtherSongs = file.Parts.Count > 0 && file.Parts.All(part => part.Status == FileStatus.Skipped && part.SameAs.Length > 0);
        if (file.SameMusicAs.Length > 0 || partsRepeatOtherSongs)
        {
            return SkipKind.SameMusic;
        }

        if (file.Parts.Any(part => part.Reason == PartWriter.ExistsReason))
        {
            return SkipKind.AlreadyThere;
        }

        return file.NeedsKeyChoice ? SkipKind.WaitingForKey : SkipKind.NothingToSave;
    }

    /// <summary>The chip word for a reason.</summary>
    public static string Label(SkipKind kind) => kind switch
    {
        SkipKind.DemoLimit => "Demo limit",
        SkipKind.ExactCopy => "Exact copies",
        SkipKind.SameMusic => "Same music",
        SkipKind.AlreadyThere => "Already there",
        SkipKind.WaitingForKey => "Key unclear",
        SkipKind.NothingToSave => "Nothing to save",
        SkipKind.NeedsChecking => "Needs checking",
        _ => "",
    };

    /// <summary>How many songs were skipped for each reason that happened, in the order of <see cref="SkipKind"/>.</summary>
    public static List<(SkipKind Kind, int Songs)> Count(IEnumerable<FileReport> files) =>
        files.Select(Of)
            .Where(kind => kind != SkipKind.None)
            .GroupBy(kind => kind)
            .OrderBy(group => group.Key)
            .Select(group => (group.Key, group.Count()))
            .ToList();
}
