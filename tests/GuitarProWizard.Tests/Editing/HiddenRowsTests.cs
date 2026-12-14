using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.Tests.Editing;

/// <summary>Rows that do nothing with the other settings are hidden, and their labels carry no bracket notes (QA-L09-010).</summary>
public class HiddenRowsTests
{
    private static ToolField Field(IReadOnlyList<ToolField> fields, string label) => fields.Single(field => field.Label == label);

    private static bool IsShown(ToolField field, ToolValues values) => field.ShownWhen?.Invoke(values) ?? true;

    [Fact]
    public void SelectByPitch_ShowsTheSecondPitchOnlyForBetween_AndTheReferenceOnlyWhenItIsNotTakenFromTheNote()
    {
        var defaults = ToolValues.Defaults(PitchSelect.Fields);
        var second = Field(PitchSelect.Fields, "Second pitch");
        var reference = Field(PitchSelect.Fields, "Reference pitch");

        Assert.False(IsShown(second, defaults));
        Assert.True(IsShown(second, defaults.With("kind", "Between")));
        Assert.True(IsShown(reference, defaults));
        Assert.False(IsShown(reference, defaults.With("fromSelected", ToolField.ToggleText(true))));
    }

    [Fact]
    public void SelectByCriteria_ShowsTheStepSizesOnlyWithAStepDirection_AndTheKeyswitchNoteOnlyForThisNote()
    {
        var defaults = ToolValues.Defaults(SelectBy.Fields);
        var smallest = Field(SelectBy.Fields, "Smallest step in semitones");
        var largest = Field(SelectBy.Fields, "Largest step in semitones");
        var keyswitchNote = Field(SelectBy.Fields, "Keyswitch note");

        Assert.False(IsShown(smallest, defaults) || IsShown(largest, defaults) || IsShown(keyswitchNote, defaults));
        var stepping = defaults.With("interval", "Up");
        Assert.True(IsShown(smallest, stepping) && IsShown(largest, stepping));
        Assert.True(IsShown(keyswitchNote, defaults.With("keyswitch", "This note")));
    }

    [Fact]
    public void Harmonize_HidesIntervalGoesForTriadAndSeventhChord_AndItsLabelHasNoNote()
    {
        var defaults = ToolValues.Defaults(HarmonizeTool.Fields);
        var direction = Field(HarmonizeTool.Fields, "Interval goes");

        Assert.True(IsShown(direction, defaults));
        Assert.False(IsShown(direction, defaults.With("add", "Triad")));
        Assert.False(IsShown(direction, defaults.With("add", "Seventh chord")));
        Assert.True(IsShown(direction, defaults.With("add", "Octave")));
    }

    [Fact]
    public void ChordBuilder_HidesTheRootOctaveForTheGuitarShape()
    {
        var defaults = ToolValues.Defaults(ChordBuilderTool.Fields);
        var octave = Field(ChordBuilderTool.Fields, "Root octave (middle C is C4)");

        Assert.False(IsShown(octave, defaults));
        Assert.True(IsShown(octave, defaults.With("voicing", "Close")));
    }

    [Fact]
    public void InvertIntervals_LabelsTheDiatonicRowsWithoutBracketNotes()
    {
        Assert.Contains(InvertTool.Fields, field => field.Label == "Scale");
        Assert.Contains(InvertTool.Fields, field => field.Label == "Root note");
    }
}
