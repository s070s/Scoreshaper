using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.Tests.SettingsChecks;

public sealed class SectionRulesTests
{
    [Theory]
    [InlineData(SplitMethod.WholeSong, false)]
    [InlineData(SplitMethod.EveryNBeats, false)]
    [InlineData(SplitMethod.EveryNBars, true)]
    [InlineData(SplitMethod.BySections, true)]
    [InlineData(SplitMethod.ByRepeats, true)]
    [InlineData(SplitMethod.EqualParts, true)]
    [InlineData(SplitMethod.ByEmptyBars, true)]
    public void MethodUsesSections_IsFalseOnlyForWholeSongAndEveryNBeats(SplitMethod method, bool expected)
    {
        Assert.Equal(expected, SectionRules.MethodUsesSections(method));
    }
}
