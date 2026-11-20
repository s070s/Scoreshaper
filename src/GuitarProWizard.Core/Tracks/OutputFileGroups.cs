using AlphaTab.Model;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Core.Tracks;

/// <summary>OWNER: module C. Spec 7.2 "Output files".</summary>
public static class OutputFileGroups
{
    /// <summary>
    /// AllTogether → one group with Name "" and all output tracks; OnePerTrack → one group per track (track name);
    /// OnePerFamily → one group per instrument family present (family name), in first-appearance order.
    /// </summary>
    public static IReadOnlyList<TrackGroup> Build(Score score, IReadOnlyList<int> outputTrackIndexes, OutputFilesMode mode)
    {
        if (mode == OutputFilesMode.OnePerTrack)
        {
            return OnePerTrack(score, outputTrackIndexes);
        }

        if (mode == OutputFilesMode.OnePerFamily)
        {
            return OnePerFamily(score, outputTrackIndexes);
        }

        return [new TrackGroup("", outputTrackIndexes.ToList())];
    }

    /// <summary>
    /// True when "Instrument folders (Guitars, Bass...)" already is the group's folder (files per family: the group is "Bass" and
    /// the first folder is "Bass"), so a second folder of the same name is not made.
    /// </summary>
    public static bool InstrumentFolderNamesGroup(string groupName, string instrument, bool instrumentFirst) =>
        instrumentFirst && groupName.Length > 0 && groupName.Equals(instrument, StringComparison.OrdinalIgnoreCase);

    private static List<TrackGroup> OnePerTrack(Score score, IReadOnlyList<int> outputTrackIndexes)
    {
        var groups = new List<TrackGroup>();
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (int trackIndex in outputTrackIndexes)
        {
            string name = UniqueName(TrackName(score.Tracks[trackIndex]), usedNames);
            groups.Add(new TrackGroup(name, [trackIndex]));
        }

        return groups;
    }

    private static List<TrackGroup> OnePerFamily(Score score, IReadOnlyList<int> outputTrackIndexes)
    {
        var familyOrder = new List<InstrumentFamily>();
        var indexesByFamily = new Dictionary<InstrumentFamily, List<int>>();
        foreach (int trackIndex in outputTrackIndexes)
        {
            var family = InstrumentFamilies.Of(score.Tracks[trackIndex]);
            if (!indexesByFamily.TryGetValue(family, out var indexes))
            {
                indexes = [];
                indexesByFamily[family] = indexes;
                familyOrder.Add(family);
            }

            indexes.Add(trackIndex);
        }

        return familyOrder.Select(family => new TrackGroup(family.ToString(), indexesByFamily[family])).ToList();
    }

    private static string TrackName(Track track)
    {
        string name = (track.Name ?? "").Trim();
        return name.Length > 0 ? name : $"Track {(int)track.Index + 1}";
    }

    /// <summary>Two tracks with the same name would write over each other's files, so later ones get " (2)", " (3)".</summary>
    private static string UniqueName(string name, HashSet<string> usedNames)
    {
        string candidate = name;
        int number = 2;
        while (!usedNames.Add(candidate))
        {
            candidate = $"{name} ({number})";
            number++;
        }

        return candidate;
    }
}
