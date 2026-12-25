using AlphaTab.Model;
using GuitarProWizard.Core.Editing.PianoRoll;
using GuitarProWizard.Core.Export;
using GuitarProWizard.Core.Music;
using GuitarProWizard.Core.Settings;
using GuitarProWizard.Core.Sheets;

namespace GuitarProWizard.Tests.Sheets;

/// <summary>A section with a letter and a name is called by both on the sheet, in the parts and in the piano roll.</summary>
public class SheetSectionLetterTests
{
    private static Score Song()
    {
        var score = TestSongs.FromAlphaTex("\\title \"Riff\" . :4 0.6 0.6 0.6 0.6 | 3.6 3.6 3.6 3.6 | 5.6 5.6 5.6 5.6 |");
        score.MasterBars[0].Section = new Section { Marker = "A", Text = "Verse" };
        score.MasterBars[1].Section = new Section { Marker = "B", Text = "" };
        score.MasterBars[2].Section = new Section { Marker = "", Text = "Chorus" };
        return score;
    }

    private static readonly string[] Names = ["A Verse", "B", "Chorus"];

    [Fact]
    public void TheSheet_LabelsASectionWithItsLetterAndName()
    {
        var drawing = SheetWriter.Draw(GuitarProWriter.ToBytes(Song()), new SheetSettings { BarsPerLine = 4 });

        var labels = drawing.Pieces.Single(piece => piece.FirstBar == 0).Labels;
        Assert.Equal(Names, labels.Select(label => label.Text));
    }

    [Fact]
    public void ThePartsAndTheRuler_UseTheSameNames()
    {
        Assert.Equal(Names, BarInfoReader.Read(Song()).Select(bar => bar.Marker));
        Assert.Equal(Names, RollRulerMarks.From(Song()).Sections.Select(section => section.Text));
    }
}
