namespace GuitarProWizard.Tests;

/// <summary>Deep folders of an exact length, for the tests of long paths.</summary>
public static class LongPaths
{
    private const int LongestSegment = 100;

    /// <summary>A new folder below the root whose full path has exactly this many letters.</summary>
    public static string FolderOfLength(string root, int length)
    {
        string folder = root;
        while (folder.Length < length)
        {
            int room = length - folder.Length - 1;
            // A rest of one letter would hold the separator and no name, so this name leaves two.
            int letters = room <= LongestSegment ? room : room == LongestSegment + 1 ? LongestSegment - 1 : LongestSegment;
            folder = Path.Combine(folder, new string('d', letters));
        }

        Directory.CreateDirectory(folder);
        return folder;
    }
}
