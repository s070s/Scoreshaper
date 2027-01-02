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

    private void ShowDemoPlaces()
    {
        if (demoSongs.IsLimited)
        {
            DemoLimitText = DemoLimits.StartPageLine(demoSongs.Read());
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
        DemoLimitText = DemoLimits.StartPageLine(count);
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
