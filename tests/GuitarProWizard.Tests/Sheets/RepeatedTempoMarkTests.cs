using System.Xml.Linq;
using AlphaTab.Model;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Tests.Tracks;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>A tempo mark that only repeats the tempo in force is not printed; the song keeps it.</summary>
[Collection(AlphaTabCollection.Name)]
public sealed class RepeatedTempoMarkTests
{
    /// <summary>One bar for each tempo, with that mark at its start.</summary>
    private static Score Song(params int[] tempos)
    {
        var score = TestSongs.FromBarFrets(new int[tempos.Length]);
        foreach (var (masterBar, tempo) in score.MasterBars.Zip(tempos))
        {
            masterBar.TempoAutomations.Clear();
            masterBar.TempoAutomations.Add(new Automation { Type = AutomationType.Tempo, Value = tempo });
        }

        return score;
    }

    private static List<bool> Visible(Score score) => [.. score.MasterBars.Select(masterBar => masterBar.TempoAutomations[0].IsVisible)];

    private static List<bool> OnSheet(Score score)
    {
        var hidden = TempoMarkRoom.HideForSheet(score);
        var shown = Visible(score);
        TempoMarkRoom.Restore(hidden);
        return shown;
    }

    [Fact]
    public void ARepeatedTempo_IsDrawnOnce_AndTheSongKeepsItsMarks()
    {
        var score = Song(208, 208, 208);

        Assert.Equal([true, false, false], OnSheet(score));
        Assert.Equal([true, true, true], Visible(score));
        // The Editor's page still has a click field for each mark.
        using var page = new EditorPage(score, [0], EditorLayout.Page, 1200);
        var fieldBars = page.DrawWindow(0).SelectMany(line => line.Fields).Where(field => field.Kind == FieldKind.Tempo).Select(field => field.Bar).Order().ToList();
        Assert.Equal([0, 1, 2], fieldBars);
    }

    [Fact]
    public void ARealChange_AWord_AndTheFirstMarkOfARepeat_Stay()
    {
        Assert.Equal([true, true, true], OnSheet(Song(208, 140, 208)));
        var withWord = Song(120, 120);
        withWord.MasterBars[1].TempoAutomations[0].Text = "Steady";
        Assert.Equal([true, true], OnSheet(withWord));
        var repeated = Song(120, 120, 140);
        repeated.MasterBars[1].IsRepeatStart = true;
        repeated.MasterBars[2].RepeatCount = 2;
        Assert.Equal([true, true, true], OnSheet(repeated));
    }

    [Fact]
    public void MusicXml_WritesARepeatedTempoAsNotPrinted()
    {
        var score = Song(208, 208, 140);

        using var stream = new MemoryStream(MusicXmlWriter.Write(score).Bytes);
        var printed = XDocument.Load(stream).Descendants("metronome").Select(metronome => metronome.Attribute("print-object")?.Value).ToList();

        Assert.Equal([null, "no", null], printed);
        Assert.Equal([true, true, true], Visible(score));
    }
}
