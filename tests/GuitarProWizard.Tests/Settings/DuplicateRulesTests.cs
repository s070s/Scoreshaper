using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

public sealed class DuplicateRulesTests
{
    [Theory]
    [InlineData(DuplicateRemovalMode.Off, false, false)]
    [InlineData(DuplicateRemovalMode.Off, true, true)]
    [InlineData(DuplicateRemovalMode.InWholeSong, false, true)]
    [InlineData(DuplicateRemovalMode.RepeatedParts, true, true)]
    [InlineData(DuplicateRemovalMode.AfterSplitting, false, true)]
    [InlineData(DuplicateRemovalMode.Both, false, true)]
    public void RepeatRowsAreUsed_WhenRemoveIsNotOffOrAcrossSongsIsOn(DuplicateRemovalMode mode, bool acrossSongs, bool expected)
    {
        Assert.Equal(expected, DuplicateRules.RepeatRowsAreUsed(mode, acrossSongs));
    }
}
