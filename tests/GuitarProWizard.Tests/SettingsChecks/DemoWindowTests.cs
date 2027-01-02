using GuitarProWizard.Tests.Editing;

namespace GuitarProWizard.Tests.SettingsChecks;

/// <summary>The window of the Demo: the watch folder only offers the full version, and the Buy link comes with the last place.</summary>
public sealed class DemoWindowTests
{
    [Fact]
    public void TheWatchButton_OffersTheFullVersion_BeforeAnythingStarts()
    {
        string watch = AppSource.File("ViewModels", "MainViewModel.Watch.cs");
        int offer = watch.IndexOf("OfferFullVersion(FullVersionFeature.WatchFolder);\n            return;", StringComparison.Ordinal);

        Assert.InRange(offer, 1, watch.IndexOf("        StartWatching();", StringComparison.Ordinal));
        Assert.Contains("IsWatching || ProductInfo.IsDemo ||", watch);
        Assert.Contains("Dialogs.Ask(DemoLimits.FeatureSentence(feature), \"Buy the full version\")", AppSource.File("ViewModels", "MainViewModel.Demo.cs"));
    }

    [Fact]
    public void TheStartPage_ShowsTheBuyLink_OnlyWithNoPlaceLeft()
    {
        string window = AppSource.File("MainWindow.xaml");

        Assert.Contains("Visibility=\"{Binding DemoPlacesAreUsed, Converter={StaticResource ShowWhenTrue}}\"", window);
        Assert.Contains("DemoPlacesAreUsed = count.Problem.Length == 0 && count.Left == 0;", AppSource.File("ViewModels", "MainViewModel.Demo.cs"));
    }
}
