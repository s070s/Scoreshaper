using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.Loading;

/// <summary>A results folder chosen as songs folder gives each part once, as its Guitar Pro file.</summary>
public sealed class ResultsAsSongsFolderTests : IDisposable
{
    private readonly TempFolder temp = new("results-as-songs");
    private readonly string results;

    public ResultsAsSongsFolderTests()
    {
        results = Path.Combine(temp.Path, "Song - ScoreShaper");
        string report = Path.Combine(results, "_reports", "2026-12-01_10-00-00");
        Directory.CreateDirectory(report);
        File.WriteAllText(Path.Combine(report, "report.csv"),
            "Song,New files,Bars\r\nSong.gp,A 1.gp | A 1.mid | B 1.gp | B 1.mid | C 1.gp | C 1.mid,1-4\r\n");
        File.WriteAllText(Path.Combine(report, "log.txt"), "x");
        Write(results, "A 1.gp", "A 1.mid", "B 1.gp", "B 1.mid", "C 1.gp", "C 1.mid");
        Write(Path.Combine(results, "MIDI for dragging"), "Drag.mid");
    }

    public void Dispose() => temp.Dispose();

    private static void Write(string folder, params string[] names)
    {
        Directory.CreateDirectory(folder);
        foreach (string name in names)
        {
            File.WriteAllText(Path.Combine(folder, name), "x");
        }
    }

    private List<string> Found(InputSettings input, SkippedFiles? skipped = null) =>
        SourceScanner.Scan(input, Path.Combine(temp.Path, "out"), skipped: skipped).Select(file => Path.GetFileName(file)).ToList();

    [Fact]
    public void EachPartIsOneSong_AndTheMidiFilesAreCounted()
    {
        var skipped = new SkippedFiles();

        var found = Found(new InputSettings { InputFolder = results }, skipped);

        Assert.Equal(["A 1.gp", "B 1.gp", "C 1.gp"], found);
        Assert.Equal("Left out: 3 MIDI files of parts that are read as Guitar Pro files.", skipped.MadeByScoreShaperText);
    }

    [Fact]
    public void WithGuitarProUnticked_TheMidiFilesAreRead()
    {
        var found = Found(new InputSettings { InputFolder = results, FileTypes = [InputFileTypes.Midi] });

        Assert.Equal(["A 1.mid", "B 1.mid", "C 1.mid"], found);
    }

    [Fact]
    public void OwnFilesInTheResultsFolder_AreBothRead()
    {
        Write(results, "Own.gp", "Own.mid");

        var found = Found(new InputSettings { InputFolder = results });

        Assert.Equal(["A 1.gp", "B 1.gp", "C 1.gp", "Own.gp", "Own.mid"], found);
    }

    [Fact]
    public void ANormalFolder_GivesBothFiles()
    {
        string songs = Path.Combine(temp.Path, "songs");
        Write(songs, "Own.gp", "Own.mid");

        Assert.Equal(["Own.gp", "Own.mid"], Found(new InputSettings { InputFolder = songs }));
    }

    [Fact]
    public void APartOfAResultsFolder_KeepsItsNameWithoutTheFileType()
    {
        var settings = BuiltInPresets.Create(BuiltInPresets.OneBarRiffsPresetName);
        settings.Input.InputFolder = results;
        var processor = new SongProcessor(settings, previewOnly: true, new HashSet<string>(StringComparer.OrdinalIgnoreCase));

        Assert.Equal("A 1", processor.WholeSongName(Path.Combine(results, "A 1.gp")));
    }
}
