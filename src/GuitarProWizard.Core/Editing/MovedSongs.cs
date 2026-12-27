namespace GuitarProWizard.Core.Editing;

/// <summary>The four lists that keep something for each song file, taken along when the songs folder moves or a copy goes away.</summary>
public sealed class MovedSongs(PartStore parts, TrackColourStore colours, TrackRangeStore ranges, BackingAudioStore audio)
{
    /// <summary>The lists of the window, the command line and the Editor.</summary>
    public static MovedSongs OfTheApp => new(SongParts.Store, TrackColours.Store, TrackRanges.Store, BackingAudioStore.Store);

    /// <summary>
    /// The file that stays takes what the moved copy had and it lacks; its own entries stay. True when it has entries of its own that differ.
    /// </summary>
    public bool Carry(string copyPath, string keptPath)
    {
        // Every list is asked, also after one of them already differs.
        return parts.Carry(copyPath, keptPath)
            | colours.Carry(copyPath, keptPath)
            | ranges.Carry(copyPath, keptPath)
            | audio.Carry(copyPath, keptPath);
    }

    /// <summary>The paths of all songs any of the lists keeps something for.</summary>
    public IEnumerable<string> Paths => parts.Paths.Concat(colours.Paths).Concat(ranges.Paths).Concat(audio.Paths);

    public void Follow(FolderMove move)
    {
        parts.Follow(move);
        colours.Follow(move);
        ranges.Follow(move);
        audio.Follow(move);
    }
}
