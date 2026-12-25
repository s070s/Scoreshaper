using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.ViewModels;

/// <summary>"Find a tool" (Ctrl+Q, first line of the Tools menu): a box under the menu bar; typing narrows the list of tools and menu lines, Enter runs the chosen one as its menu line does.</summary>
public sealed partial class EditorViewModel
{
    [ObservableProperty]
    private bool isToolFinderOpen;

    [ObservableProperty]
    private string toolFinderText = "";

    [ObservableProperty]
    private FoundItem? chosenFoundTool;

    /// <summary>The sentence under the list: why the chosen tool cannot run now, or that nothing matches.</summary>
    [ObservableProperty]
    private string toolFinderMessage = "";

    /// <summary>What a screen reader is told about the choice (<see cref="ToolSearch.SpokenChoice"/>).</summary>
    [ObservableProperty]
    private string toolFinderSpoken = "";

    public ObservableCollection<FoundItem> FoundTools { get; } = [];

    /// <summary>The ids (<see cref="ToolSearch.IdOf"/>) of the items run from the box, latest first; they rank first among equal matches.</summary>
    private readonly List<string> recentFoundIds = [];

    /// <summary>Opens the box with an empty entry and every tool listed.</summary>
    public void OpenToolFinder()
    {
        ToolFinderText = "";
        FillFoundTools();
        IsToolFinderOpen = true;
    }

    partial void OnToolFinderTextChanged(string value) => FillFoundTools();

    /// <summary>Enter or a click on a row: runs the chosen tool when it can run now, else says why and leaves the box open.</summary>
    public void RunFoundTool()
    {
        if (ChosenFoundTool is not { } row)
        {
            return;
        }

        if (!row.IsEnabled)
        {
            ToolFinderMessage = row.OffReason;
            return;
        }

        IsToolFinderOpen = false;
        RememberFound(ToolSearch.IdOf(row.Line));
        RunMenuBarItem(row.Line);
    }

    private void RememberFound(string id)
    {
        recentFoundIds.Remove(id);
        recentFoundIds.Insert(0, id);
        if (recentFoundIds.Count > ToolSearch.MostRecentKept)
        {
            recentFoundIds.RemoveAt(recentFoundIds.Count - 1);
        }
    }

    /// <summary>Moves the choice in the list by one row (Up or Down in the box), skipping nothing; stays at the ends.</summary>
    public void MoveFoundToolChoice(int step)
    {
        if (FoundTools.Count == 0)
        {
            return;
        }

        int index = ChosenFoundTool is { } row ? FoundTools.IndexOf(row) : -1;
        ChosenFoundTool = FoundTools[Math.Clamp(index + step, 0, FoundTools.Count - 1)];
    }

    private void FillFoundTools()
    {
        FoundTools.Clear();
        foreach (var item in ToolSearch.FindItems(EditorTools.Registry, ToolFinderText, MenuBarState(), recentFoundIds))
        {
            FoundTools.Add(item);
        }

        ChosenFoundTool = FoundTools.FirstOrDefault(row => row.IsEnabled) ?? FoundTools.FirstOrDefault();
        if (FoundTools.Count == 0)
        {
            ToolFinderMessage = ToolSearch.NothingFound;
        }

        SayFoundChoice();
    }

    private void SayFoundChoice() => ToolFinderSpoken = ToolSearch.SpokenChoice(FoundTools, ChosenFoundTool);

    /// <summary>A greyed row says why it cannot run as soon as it is chosen; any other row clears the sentence.</summary>
    partial void OnChosenFoundToolChanged(FoundItem? value)
    {
        ToolFinderMessage = value is { IsEnabled: false } ? value.OffReason : "";
        SayFoundChoice();
    }
}
