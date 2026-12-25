using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Loading;
using GuitarProWizard.Tests.Editing.Stage2;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Export;

/// <summary>A saved Guitar Pro file is XML every program can read, whatever letters the song's texts and drum names hold.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class DrumNameFileTests : IDisposable
{
    private readonly TempFolder folder = new("gpiftext");

    public void Dispose() => folder.Dispose();

    /// <summary>Saves as the Editor does, loads score.gpif with a strict XML reader and returns the song as read back.</summary>
    private Score SavedAndReopened(Score score)
    {
        string path = Path.Combine(folder.Path, "song.gp");
        string problem = new SongSaver(file => { File.Delete(file); return ""; }, _ => true, null, false).Save(score, path, null, out _);
        Assert.Equal("", problem);
        using (var zip = ZipFile.OpenRead(path))
        using (var reader = XmlReader.Create(zip.GetEntry("Content/score.gpif")!.Open(), new XmlReaderSettings { CloseInput = true }))
        {
            XDocument.Load(reader);
        }

        return ScoreReader.LoadFile(path);
    }

    /// <summary>A copy with the new name: every song without its own kit shares the drums of alphaTab's standard list.</summary>
    private static InstrumentArticulation Renamed(InstrumentArticulation drum, string name) =>
        new(name, drum.StaffLine, drum.OutputMidiNumber, drum.NoteHeadDefault, drum.NoteHeadHalf, drum.NoteHeadWhole, drum.TechniqueSymbol, drum.TechniqueSymbolPlacement, drum.Id);

    [Fact]
    public void DrumNamesAndATempoWord_WithAmpersandsAndAngles_SurviveASave()
    {
        string[] names = ["Crash & Ride", "Tom <high>", "A &amp; B"];
        var screen = KitMapWindowTests.OpenNewDrums();
        var track = screen.Score.Tracks[1];
        for (int index = 0; index < names.Length; index++)
        {
            track.PercussionArticulations[index] = Renamed(track.PercussionArticulations[index], names[index]);
        }

        var master = screen.Score.MasterBars[0];
        master.TempoAutomations.Clear();
        master.TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = 90, Text = "Slow & <soft>" });

        var reopened = SavedAndReopened(screen.Score);

        Assert.Equal(names, reopened.Tracks[1].PercussionArticulations.Take(names.Length).Select(drum => drum.ElementType));
        Assert.Equal("Slow & <soft>", reopened.MasterBars[0].TempoAutomations[0].Text);
    }

    [Fact]
    public void ATitleAndABeatText_WithTheEndOfACdataBlock_ComeBackWhole()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 r r r |");
        score.Title = "A ]]> B";
        score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Text = "A ]]> B";

        var reopened = SavedAndReopened(score);

        Assert.Equal("A ]]> B", reopened.Title);
        Assert.Equal("A ]]> B", reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats[0].Text);
    }

    [Fact]
    public void LettersXmlCannotHold_AreLeftOut_AndTheOthersStay()
    {
        const string Kept = "\U0001F600\ta\nb";
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 2.6 r r |");
        score.Title = "Ti\u0011tle";
        score.Tracks[0].Name = "Gui\u0011tar";
        score.MasterBars[0].Section = new Section { Marker = "A", Text = "Ver\u0011se" };
        var beats = score.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        beats[0].Text = "So\u0011lo";
        beats[1].Text = Kept;

        var reopened = SavedAndReopened(score);

        var read = reopened.Tracks[0].Staves[0].Bars[0].Voices[0].Beats;
        Assert.Equal(("Title", "Guitar", "Verse", "Solo", Kept), (reopened.Title, reopened.Tracks[0].Name, reopened.MasterBars[0].Section!.Text, read[0].Text, read[1].Text));
    }

    [Fact]
    public void ATitleWithHalfAnEmoji_IsSaved()
    {
        var score = TestSongs.FromAlphaTex("\\title \"T\" . :4 0.6 r r r |");
        score.Title = "Half " + '\uD83C';

        var reopened = SavedAndReopened(score);

        Assert.StartsWith("Half", reopened.Title, StringComparison.Ordinal);
        Assert.DoesNotContain(reopened.Title, char.IsSurrogate);
    }
}
