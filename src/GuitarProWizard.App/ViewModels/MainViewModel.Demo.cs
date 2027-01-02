using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Settings;

namespace GuitarProWizard.App.ViewModels;

/// <summary>What the window of the Demo says about the songs it may still save. Nothing of it shows in the full version.</summary>
public sealed partial class MainViewModel
{
    private readonly DemoSongCount demoSongs = new();

    /// <summary>"Demo: 3 of 5 songs used." under the drop zone; "" in the full version.</summary>
    [ObservableProperty]
    private string demoLimitText = "";

    /// <summary>True when every place is used: the Buy link stands under the count.</summary>
    [ObservableProperty]
    private bool demoPlacesAreUsed;

    private void ShowDemoPlaces()
    {
        if (demoSongs.IsLimited)
        {
            ShowDemoPlaces(demoSongs.Read());
        }
    }

    private void ShowDemoPlaces(DemoCount count)
    {
        DemoLimitText = DemoLimits.StartPageLine(count);
        DemoPlacesAreUsed = count.Problem.Length == 0 && count.Left == 0;
    }

    /// <summary>Says that something is part of the full version, with the Buy button; nothing starts.</summary>
    private void OfferFullVersion(FullVersionFeature feature)
    {
        if (Dialogs.Ask(DemoLimits.FeatureSentence(feature), "Buy the full version"))
        {
            BuyFullVersion();
        }
    }

    private void ShowDemoRunCount(bool previewOnly)
    {
        if (!demoSongs.IsLimited || previewOnly)
        {
            DemoRunText = "";
            DemoRunPercent = 0;
            return;
        }

        DemoCount count = demoSongs.Read();
        ShowDemoPlaces(count);
        DemoRunText = DemoLimits.CountLine(count.Used, count.Places);
        DemoRunPercent = Math.Min(count.Used, count.Places) * PercentScale / count.Places;
    }

    /// <summary>The songs of the folder that have a place, and as many others as there are places left.</summary>
    private int? DemoSongsOf(List<string> files)
    {
        if (!demoSongs.IsLimited)
        {
            return null;
        }

        DemoCount count = demoSongs.Read();
        int known = files.Count(count.Has);
        return Math.Min(files.Count, known + count.Left);
    }
}
