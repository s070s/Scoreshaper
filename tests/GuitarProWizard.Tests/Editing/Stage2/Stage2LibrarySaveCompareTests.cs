using System.Globalization;
using System.Text;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Editing.Stage2;

/// <summary>Runs only when the environment variable <see cref="EnvironmentVariable"/> names a song folder, so the normal test run lists it as skipped.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class LibraryFactAttribute : FactAttribute
{
    public const string EnvironmentVariable = "SCORESHAPER_LIBRARY";

    public LibraryFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(EnvironmentVariable)))
        {
            Skip = $"A library test: set {EnvironmentVariable} to a song folder to run it.";
        }
    }
}

/// <summary>
/// SS-ED2-REOPEN-COMPARE on real songs: every song of a folder is opened the way the Editor opens it and saved as a Guitar Pro file
/// to a temp folder; a song that opens but is refused by the save compare is a false refusal, so the test fails.
/// </summary>
[Collection(AlphaTabCollection.Name)]
public class Stage2LibrarySaveCompareTests
{
    private static readonly string[] SongExtensions = [".gp", ".gpx", ".gp3", ".gp4", ".gp5", ".mid", ".midi", ".musicxml", ".xml", ".mxl"];
    private static readonly string SummaryPath = Path.Combine(Path.GetTempPath(), "claude", "ss-ed2-library-compare.md");

    [LibraryFact]
    public void EverySongThatOpens_IsSaved()
    {
        string library = Environment.GetEnvironmentVariable(LibraryFactAttribute.EnvironmentVariable)!;
        var files = Directory.EnumerateFiles(library, "*", SearchOption.AllDirectories)
            .Where(file => SongExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        using var folder = new TempFolder("library-compare");
        var saver = new SongSaver(null, null, null, false);
        var refused = new List<string>();
        var failed = new List<string>();
        var oldJumps = new List<string>();
        int saved = 0;
        int number = 0;
        foreach (string file in files)
        {
            var opened = EditorSongs.Open(file, library, folder.Path);
            if (opened.Song is null)
            {
                failed.Add($"- {file}: {opened.Message}");
                continue;
            }

            string target = Path.Combine(folder.Path, $"song{number++}.gp");
            string problem = saver.Save(opened.Song.Score, target, null, out string warning);
            if (problem.Length == 0)
            {
                saved++;
                if (warning.Contains("as in the opened file", StringComparison.Ordinal))
                {
                    oldJumps.Add($"- {file}: {warning}");
                }
            }
            else
            {
                refused.Add($"- {file}: {problem}");
            }

            if (File.Exists(target))
            {
                File.Delete(target);
            }
        }

        var summary = new StringBuilder()
            .AppendLine("# Stage 2 save compare on a song library")
            .AppendLine()
            .AppendLine("Folder: " + library)
            .AppendLine(string.Create(CultureInfo.InvariantCulture, $"Songs found: {files.Count}; saved: {saved}; refused: {refused.Count}; failed to open: {failed.Count}; saved with an old jump problem warned: {oldJumps.Count}"))
            .AppendLine()
            .AppendLine("## Refused");
        refused.ForEach(line => summary.AppendLine(line));
        summary.AppendLine().AppendLine("## Saved with a jump problem the file already had");
        oldJumps.ForEach(line => summary.AppendLine(line));
        summary.AppendLine().AppendLine("## Failed to open");
        failed.ForEach(line => summary.AppendLine(line));
        Directory.CreateDirectory(Path.GetDirectoryName(SummaryPath)!);
        File.WriteAllText(SummaryPath, summary.ToString());

        Assert.True(refused.Count == 0, $"{refused.Count} songs were refused; see {SummaryPath}");
    }
}
