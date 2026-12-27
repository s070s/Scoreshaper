using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The chord rows of a tool window are named for their place, also after one is taken off (R10-U09-004).</summary>
public class ChordRowNameTests
{
    [Fact]
    public void ARowAndItsRemoveButton_AreNamedForTheirPlace()
    {
        Assert.Equal("Chords chord 3", ChordToken.RowName("Chords", 3));
        Assert.Equal("Chords chord 3: take it off", ChordToken.RemoveRowName("Chords", 3));
    }

    [Theory]
    [InlineData("void AddChord(ChordToken token)", "NameChordRows(chords, field.Label);\r\n                OnChanged();")]
    [InlineData("void AddChord(ChordToken token)", "reads.Add(read);\r\n            NameChordRows(chords, field.Label);")]
    public void AddingAndTakingOff_NameAllRowsAgain(string method, string calls)
    {
        string body = AppSource.Method(AppSource.File("ToolDialog.Chords.cs"), method);

        Assert.Contains(calls.ReplaceLineEndings("\n"), body.ReplaceLineEndings("\n"));
    }
}
