using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Batch;

namespace GuitarProWizard.App.ViewModels;

/// <summary>"3 of 12 songs" beside the search box of the results table, and when a screen reader hears it.</summary>
public sealed partial class MainViewModel
{
    /// <summary>The line is written this long after the last letter, so typing is not talked over.</summary>
    private static readonly TimeSpan SearchCountDelay = TimeSpan.FromMilliseconds(500);

    private DispatcherTimer? searchCountTimer;

    [ObservableProperty]
    private string searchCountText = "";

    /// <summary>Set only after a search or another view, so rows that arrive later change the number without being spoken.</summary>
    [ObservableProperty]
    private string spokenSearchCount = "";

    private void SearchOrViewChanged()
    {
        searchCountTimer?.Stop();
        if (ResultSearch.Trim().Length == 0)
        {
            SearchCountText = "";
            SpokenSearchCount = "";
            return;
        }

        if (searchCountTimer is null)
        {
            searchCountTimer = new DispatcherTimer { Interval = SearchCountDelay };
            searchCountTimer.Tick += (_, _) => SayTheSearchCount();
        }

        searchCountTimer.Start();
    }

    private void SayTheSearchCount()
    {
        searchCountTimer?.Stop();
        ShowSearchCount();
        // Emptied first, so the same sentence is said again after another search.
        SpokenSearchCount = "";
        SpokenSearchCount = SearchCountText;
    }

    /// <summary>The rows changed: a line that is on screen follows them.</summary>
    private void RefreshSearchCount()
    {
        if (SearchCountText.Length > 0 && searchCountTimer is not { IsEnabled: true })
        {
            ShowSearchCount();
        }
    }

    partial void OnChipCountsChanged(ResultChipCounts value) => RefreshSearchCount();

    private void ShowSearchCount()
    {
        int shownSongs = Results.Count(row => row.IsSongRow && IsShown(row));
        SearchCountText = RunInfoTexts.SearchCountLine(ResultSearch, shownSongs, ChipCounts.Of(ChosenChip));
    }
}
