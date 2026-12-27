using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.Tests.Editing;

/// <summary>The tuning chosen in the Add track window stays chosen when the list is filled again for another sound.</summary>
public sealed class AddTrackTuningTests
{
    [Fact]
    public void AGuitarSoundAfterAGuitarSound_KeepsTheSevenStringTuning()
    {
        var seven = AddTrackChoices.TuningsFor(InstrumentFamily.Guitars).First(tuning => tuning.Name.StartsWith("7 strings", StringComparison.Ordinal));
        var again = AddTrackChoices.TuningsFor(InstrumentFamily.Guitars);

        Assert.Equal(seven.Name, again[AddTrackChoices.IndexOfTuning(again, seven)].Name);
    }

    [Fact]
    public void AnotherKindOfInstrument_StartsAtItsFirstLine_AndOneWithoutStringsHasNone()
    {
        var sixStringGuitar = AddTrackChoices.TuningsFor(InstrumentFamily.Guitars)[0];

        Assert.Equal(0, AddTrackChoices.IndexOfTuning([.. AddTrackChoices.TuningsFor(InstrumentFamily.Bass)], sixStringGuitar));
        Assert.Equal(-1, AddTrackChoices.IndexOfTuning(AddTrackChoices.TuningsFor(InstrumentFamily.Keys), sixStringGuitar));
    }

    [Fact]
    public void TheWindow_KeepsTheChosenTuning() =>
        Assert.Contains("TuningBox.SelectedIndex = AddTrackChoices.IndexOfTuning(tunings, chosen);", AppSource.File("AddTrackWindow.xaml.cs"), StringComparison.Ordinal);
}
