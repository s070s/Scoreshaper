using AlphaTab.Model;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Playback;

namespace GuitarProWizard.Core.Editing;

/// <summary>One audio file of an export: where it goes and the track it holds (null: the whole mix).</summary>
public sealed record AudioFilePlan(string Path, int? Track);

/// <summary>What the Export as audio window asked for: only the selected bars (else the whole song), and a file for each track (else one file with everything).</summary>
public sealed record AudioChoices(bool SelectedBarsOnly, bool EachTrack);

/// <summary>
/// The File menu's Export as audio…: the names and files of the export (the sound is made by the app's sampled engine, so it is not here). Like every export it is
/// off in the Demo. One file holds the whole mix named after the song; with a file for each track they are named "Song - Track". A name that is taken is asked about
/// first: Replace, or Keep both (the new files get " 2", " 3" ... after the song's name).
/// </summary>
public static class EditorAudioExport
{
    public const string Extension = ".wav";

    public const string DemoLine = "The Demo does not export audio. The full version does.";

    private const string NameSeparator = " - ";
    private const string UnnamedSong = "Untitled";
    private const int FirstCopyNumber = 2;
    private const int MostOlderFilesNamed = 3;

    /// <summary>The tooltip of Whole song in the Export as audio window: with the repeats, or straight through when Play repeats is off.</summary>
    public static string WholeSongTip(bool playsRepeats) => playsRepeats
        ? "The song from the first bar to the last, with its repeats as written."
        : "The song from the first bar to the last, straight through: Play repeats is off.";

    /// <summary>The line under the choices of the window: said only while Play repeats is off.</summary>
    public static string RepeatsNote(bool playsRepeats) => playsRepeats ? "" : "Play repeats is off, so the repeats are left out.";

    /// <summary>"" when the song can be exported, else the sentence of why not (asked before the window opens).</summary>
    public static string Check(bool isDemo) => isDemo ? DemoLine : "";

    /// <summary>
    /// The name, without ending, that the four exports of the File menu start with: the open file's, else the song's title; with the bars when
    /// only some are exported.
    /// </summary>
    public static string ExportName(string openPath, string songTitle, (int First, int Last)? bars = null) =>
        (openPath.Length > 0 ? Path.GetFileNameWithoutExtension(openPath) : songTitle) + EditorExport.BarsPart(bars);

    /// <summary>The name the audio save window starts with: <see cref="ExportName"/> and the ending, "Song.wav".</summary>
    public static string SuggestedName(string songName) => NameOf(songName) + Extension;

    /// <summary>The tracks that sound now (not muted, or soloed away): the track number and its name; a track with no name is called "Track 3".</summary>
    public static IReadOnlyList<(int Track, string Name)> AudibleTracks(Score score, IReadOnlyList<int> silentChunks) =>
        [.. AllTracks(score).Where(track => !silentChunks.Contains(PlaybackMix.ChunkOf(track.Track)))];

    /// <summary>Every track of the song with its number and name: the names of the files are made from all of them, so a track without a file moves no other name.</summary>
    public static IReadOnlyList<(int Track, string Name)> AllTracks(Score score) =>
        [.. Enumerable.Range(0, score.Tracks.Count)
            .Select(track => (track, string.IsNullOrWhiteSpace(score.Tracks[track].Name) ? $"Track {track + 1}" : score.Tracks[track].Name.Trim()))];

    /// <summary>The numbers of the tracks that get a file: those whose MIDI track has a note in what is exported.</summary>
    public static IReadOnlyList<int> TracksWithNotes(IReadOnlyList<(int Track, string Name)> tracks, IReadOnlySet<int> chunksWithNotes) =>
        [.. tracks.Where(track => chunksWithNotes.Contains(PlaybackMix.ChunkOf(track.Track))).Select(track => track.Track)];

    /// <summary>The MIDI tracks that stay silent when only one track is heard (every track but that one).</summary>
    public static IReadOnlyList<int> SilentExcept(int trackCount, int track) =>
        [.. Enumerable.Range(0, trackCount).Where(other => other != track).Select(PlaybackMix.ChunkOf)];

    /// <summary>
    /// The files of an export in a folder: the one file "Name.wav", or "Name - Track.wav" for each of the tracks (two tracks with one name get " 2" after it).
    /// <paramref name="written"/> says which tracks get a file (null: all); the names are given to all tracks first.
    /// </summary>
    public static IReadOnlyList<AudioFilePlan> Plan(string folder, string baseName, bool eachTrack, IReadOnlyList<(int Track, string Name)> tracks, IReadOnlyList<int>? written = null)
    {
        string name = NameOf(baseName);
        if (!eachTrack)
        {
            return [new AudioFilePlan(Path.Combine(folder, name + Extension), null)];
        }

        var used = new List<string>();
        var files = new List<AudioFilePlan>();
        foreach (var (track, trackName) in tracks)
        {
            string fileName = name + NameSeparator + NameOf(trackName);
            for (int number = FirstCopyNumber; used.Contains(fileName, StringComparer.OrdinalIgnoreCase); number++)
            {
                fileName = $"{name}{NameSeparator}{NameOf(trackName)} {number}";
            }

            used.Add(fileName);
            if (written is null || written.Contains(track))
            {
                files.Add(new AudioFilePlan(Path.Combine(folder, fileName + Extension), track));
            }
        }

        return files;
    }

    /// <summary>The files of the plan that exist already.</summary>
    public static IReadOnlyList<string> Taken(IEnumerable<AudioFilePlan> plan) => [.. plan.Select(file => file.Path).Where(File.Exists)];

    /// <summary>The same export under the first name where none of its files exists: "Name 2", "Name 3" ... (Keep both).</summary>
    public static IReadOnlyList<AudioFilePlan> KeepBoth(string folder, string baseName, bool eachTrack, IReadOnlyList<(int Track, string Name)> tracks, IReadOnlyList<int>? written = null)
    {
        for (int number = FirstCopyNumber; ; number++)
        {
            var plan = Plan(folder, $"{NameOf(baseName)} {number}", eachTrack, tracks, written);
            if (Taken(plan).Count == 0)
            {
                return plan;
            }
        }
    }

    /// <summary>The question when files are taken: the names, and the two answers the window offers.</summary>
    public static string TakenQuestion(IReadOnlyList<string> taken) =>
        taken.Count == 1
            ? $"Replace {Path.GetFileName(taken[0])}?\n\nA file with this name already exists. The old file is replaced for good. Replace it, or keep both and save the new one under another name."
            : $"Replace {taken.Count} files?\n\nFiles with these names already exist. The old files are replaced for good. Replace them, or keep both and save the new ones under other names.";

    /// <summary>The sound files in the folder named "Name - something.wav" that this export did not make, in name order.</summary>
    public static IReadOnlyList<string> OlderFiles(string folder, string baseName, IReadOnlyList<string> made)
    {
        string start = NameOf(baseName) + NameSeparator;
        try
        {
            return [.. Directory.EnumerateFiles(folder)
                .Where(path => Path.GetFileName(path).StartsWith(start, StringComparison.OrdinalIgnoreCase) && path.EndsWith(Extension, StringComparison.OrdinalIgnoreCase))
                .Where(path => !made.Contains(path, StringComparer.OrdinalIgnoreCase))
                .Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The files are made; a folder that cannot be listed only means nothing more is said.
            return [];
        }
    }

    /// <summary>The line after an export: the files made, the tracks that have no file because they have no notes, and the older files that are still there.</summary>
    public static string DoneSentence(IReadOnlyList<string> made, IReadOnlyList<string> tracksWithoutNotes, IReadOnlyList<string> olderFiles)
    {
        var sentences = new List<string> { EditorExport.DoneLine(made) };
        if (tracksWithoutNotes.Count > 0)
        {
            string rest = tracksWithoutNotes.Count == 1 ? "has no notes there, so it has no file." : "have no notes there, so they have no file.";
            sentences.Add($"{Counts.Listed(tracksWithoutNotes)} {rest}");
        }

        if (olderFiles.Count > 0)
        {
            string names = string.Join(", ", olderFiles.Take(MostOlderFilesNamed).Select(Path.GetFileName));
            string more = olderFiles.Count > MostOlderFilesNamed ? $" and {olderFiles.Count - MostOlderFilesNamed} more" : "";
            sentences.Add($"Older files of this name are still in the folder: {names}{more}.");
        }

        return string.Join(" ", sentences);
    }

    private static string NameOf(string name) => FileNamer.SafeName(string.IsNullOrWhiteSpace(name) ? UnnamedSong : name.Trim());
}
