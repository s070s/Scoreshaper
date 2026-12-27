using System.Globalization;
using GuitarProWizard.Core.Export;

namespace GuitarProWizard.Core.Watching;

/// <summary>
/// The songs the watch folder has reported and no run has taken yet. While the save drive is too full for any run they stay here and
/// are tried again, so none has to be copied in a second time.
/// </summary>
public sealed class WaitingSongs
{
    private const long BytesPerMegabyte = 1024 * 1024;

    private readonly HashSet<string> songs = new(StringComparer.OrdinalIgnoreCase);

    public int Count => songs.Count;

    public void Add(IEnumerable<string> arrived) => songs.UnionWith(arrived);

    public void Clear() => songs.Clear();

    /// <summary>All waiting songs, once; none while there is no room, and they keep waiting.</summary>
    public IReadOnlyList<string> Take(bool hasRoom)
    {
        if (!hasRoom)
        {
            return [];
        }

        List<string> taken = [.. songs];
        songs.Clear();
        return taken;
    }

    /// <summary>Unknown free space counts as room, as it does before every run.</summary>
    public static bool HasRoom(long? freeBytes) => DiskSpace.Of(freeBytes).Answer != DiskSpaceAnswer.Refuse;

    /// <summary>The free bytes of the save folder's drive, or null when that cannot be told.</summary>
    public static long? FreeBytes(string saveFolder) => DiskSpace.FreeBytes(saveFolder);

    /// <summary>The notice while songs wait for room.</summary>
    public static string NoRoomText(long freeBytes, int waiting)
    {
        string free = (freeBytes / BytesPerMegabyte).ToString(CultureInfo.InvariantCulture);
        string needed = (DiskSpace.LeastFreeBytes / BytesPerMegabyte).ToString(CultureInfo.InvariantCulture);
        string songsThen = waiting == 1
            ? "the 1 waiting song is then made by itself"
            : $"the {waiting.ToString(CultureInfo.InvariantCulture)} waiting songs are then made by themselves";
        return $"The drive of the save folder is nearly full ({free} MB free). Free up at least {needed} MB: {songsThen}.";
    }
}
