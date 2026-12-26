using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Loading;

/// <summary>Bends and whammy bar moves of a .gp file whose middle points are lost: counted and said.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class SimplifiedCurveTests
{
    private const string Lost = " of this song is played and saved without its middle points.";

    /// <summary>A .gp file with these Properties blocks, each curve given as its file numbers.</summary>
    private static byte[] GuitarPro(params (string Kind, double Start, double Middle, double Place, double End)[] curves)
    {
        var blocks = curves.Select(curve => new XElement("Properties",
            Number(curve.Kind + "OriginValue", curve.Start), Number(curve.Kind + "MiddleValue", curve.Middle),
            Number(curve.Kind + "MiddleOffset1", curve.Place), Number(curve.Kind + "DestinationValue", curve.End)));
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = zip.CreateEntry("Content/score.gpif").Open();
            new XDocument(new XElement("GPIF", blocks)).Save(entry);
        }

        return output.ToArray();
    }

    private static XElement Number(string name, double value) =>
        new("Property", new XAttribute("name", name), new XElement("Float", value.ToString(CultureInfo.InvariantCulture)));

    [Fact]
    public void AWhammyMoveWithAMiddleOffTheLine_IsNamedOnce()
    {
        Assert.Equal("1 whammy bar move" + Lost, SimplifiedCurves.Sentence(GuitarPro(("WhammyBar", 0, -400, 83, -800))));
    }

    [Theory]
    // A straight middle, a dip (a peak keeps its shape) and a bend held at its end height.
    [InlineData("WhammyBar", 0, -400, 50, -800)]
    [InlineData("WhammyBar", 0, -400, 50, 0)]
    [InlineData("Bend", 0, 100, 20, 100)]
    public void ACurveThatKeepsItsShape_IsNotNamed(string kind, double start, double middle, double place, double end)
    {
        Assert.Equal("", SimplifiedCurves.Sentence(GuitarPro((kind, start, middle, place, end))));
    }

    [Fact]
    public void BendsAndWhammyMoves_AreNamedTogether()
    {
        var bytes = GuitarPro(("Bend", 0, 50, 90, 100), ("Bend", 0, 50, 10, 100), ("Bend", 0, 50, 90, 100), ("WhammyBar", 0, -400, 83, -800), ("WhammyBar", 0, -400, 10, -800));

        Assert.Equal("3 bends and 2 whammy bar moves of this song are played and saved without their middle points.", SimplifiedCurves.Sentence(bytes));
    }

    [Fact]
    public void AnOpenedSong_CarriesTheSentenceAsInformation()
    {
        string folder = Directory.CreateTempSubdirectory("ss-curves").FullName;
        string path = Path.Combine(folder, "song.gp");
        var score = TestSongs.FromAlphaTex("\\title \"T\" . \\track \"A\" 3.3.4 |");
        File.WriteAllBytes(path, WithWhammyMove(Core.Export.GuitarProWriter.ToBytes(score)));

        var opened = EditorSongs.Open(path, folder, folder);

        Assert.Equal("1 whammy bar move" + Lost, opened.Song!.Information);
        Directory.Delete(folder, recursive: true);
    }

    /// <summary>The first beat gets a whammy bar move down in two steps, as Guitar Pro writes one.</summary>
    private static byte[] WithWhammyMove(byte[] guitarPro)
    {
        using var output = new MemoryStream();
        output.Write(guitarPro);
        using (var zip = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            var entry = zip.GetEntry("Content/score.gpif")!;
            XDocument score;
            using (var from = entry.Open())
            {
                score = XDocument.Load(from);
            }

            var beat = score.Descendants("Beats").Elements("Beat").First();
            beat.Add(new XElement("Properties",
                new XElement("Property", new XAttribute("name", "WhammyBar"), new XElement("Enable")),
                Number("WhammyBarOriginValue", 0), Number("WhammyBarMiddleValue", -400), Number("WhammyBarMiddleOffset1", 83),
                Number("WhammyBarMiddleOffset2", 83), Number("WhammyBarDestinationValue", -800)));
            entry.Delete();
            using var to = zip.CreateEntry("Content/score.gpif").Open();
            score.Save(to);
        }

        return output.ToArray();
    }

    [Fact]
    public void TheWhammyRefusal_BlamesScoreShaper()
    {
        Assert.Equal(
            "ScoreShaper plays and saves such a whammy curve as a straight line: take the middle points off, or move one above or below both ends.",
            WhammyKind.Problem([(0, 0), (30, -2), (60, -8)]));
    }
}
