namespace GuitarProWizard.Core.Editing;

/// <summary>The four lists that keep something for each song file, taken along when the songs folder moves.</summary>
public sealed class MovedSongs(PartStore parts, TrackColourStore colours, TrackRangeStore ranges, BackingAudioStore audio)
{
    public void Follow(FolderMove move)
    {
        parts.Follow(move);
        colours.Follow(move);
        ranges.Follow(move);
        audio.Follow(move);
    }
}
