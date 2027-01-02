using System.IO.Compression;
using System.Text;
using GuitarProWizard.Core.Batch;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Capella files are not read; the song says so and names the way round it.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class CapellaFileTests : IDisposable
{
    private const string CannotReadCapella = "ScoreShaper cannot read Capella files. In Capella export the song as MusicXML and open that file.";

    private const string Score = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><score xmlns=\"http://www.capella.de/CapXML/2.0\"><systems><system><staves>" +
        "<staff layout=\"Voice\"><voices><voice><noteObjects>" +
        "<clefSign clef=\"treble\"/>" +
        "<chord><duration base=\"1/2\"/><heads><head pitch=\"C5\"/><head pitch=\"E5\"/></heads></chord>" +
        "<rest><duration base=\"1/2\"/></rest><barline type=\"single\"/>" +
        "<chord><duration base=\"1/2\"/><heads><head pitch=\"C5\"><tie begin=\"true\"/></head></heads></chord>" +
        "<chord><duration base=\"1/2\"/><heads><head pitch=\"C5\"><tie end=\"true\"/></head></heads></chord>" +
        "</noteObjects></voice></voices></staff></staves></system></systems></score>";

    private readonly TempFolder folder = new("capella");

    public void Dispose() => folder.Dispose();

    private string Write(string name)
    {
        string path = Path.Combine(folder.Path, name);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using var entry = zip.CreateEntry("score.xml").Open();
        entry.Write(Encoding.UTF8.GetBytes(Score));
        return path;
    }

    [Theory]
    [InlineData("song.capx")]
    [InlineData("renamed.gp")]
    public void TheEditor_SaysThatCapellaCannotBeRead(string fileName)
    {
        var result = EditorSongs.Open(Write(fileName), "", "");

        Assert.Null(result.Song);
        Assert.Equal($"{fileName}: {CannotReadCapella}", result.Message);
    }

    [Theory]
    [InlineData("song.capx")]
    [InlineData("renamed.gp")]
    public void ARun_SaysThatCapellaCannotBeRead(string fileName)
    {
        string path = Write(fileName);
        var settings = BuiltInPresets.Create(BuiltInPresets.ConvertOnlyPresetName);
        settings.Input.InputFolder = folder.Path;
        settings.Output.OutputFolder = Path.Combine(folder.Path, "out");

        var report = new SongProcessor(settings, false, new HashSet<string>()).Process(path, fileName, _ => { }, CancellationToken.None);

        Assert.Equal(FileStatus.Failed, report.Status);
        Assert.Equal(CannotReadCapella, report.Reason);
    }
}
