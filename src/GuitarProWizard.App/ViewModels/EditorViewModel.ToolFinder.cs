using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App.ViewModels;

/// <summary>One tool in the "Find a tool" list: its menu words, its group and key, and whether it can run now.</summary>
public sealed record ToolFinderRow(EditorAction Action, string Label, string Group, string KeyText, bool IsEnabled, string OffReason);

/// <summary>"Find a tool" (Ctrl+Q, first line of the Tools menu): a box under the menu bar; typing narrows the list of tools, Enter runs the chosen one.</summary>
public sealed partial class EditorViewModel
{
    private const string NeedsSelectionReason = "Select some music first.";

    [ObservableProperty]
    private bool isToolFinderOpen;

    [ObservableProperty]
    private string toolFinderText = "";

    [ObservableProperty]
    private ToolFinderRow? chosenFoundTool;

    /// <summary>The sentence under the list: why the chosen tool cannot run now, or that nothing matches.</summary>
    [ObservableProperty]
    private string toolFinderMessage = "";

    public ObservableCollection<ToolFinderRow> FoundTools { get; } = [];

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
        RunAction(row.Action);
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
        var state = MenuBarState();
        FoundTools.Clear();
        foreach (var tool in ToolSearch.Find(EditorTools.Registry, ToolFinderText))
        {
            bool isEnabled = EditorTools.IsEnabled(tool, state);
            var line = new MenuBarItem(tool.MenuLabel, tool.Action);
            string offReason = EditorMenuBar.DisabledTip(line, state) is { Length: > 0 } tip ? tip : NeedsSelectionReason;
            FoundTools.Add(new ToolFinderRow(tool.Action, tool.MenuLabel, tool.Group, line.KeyText, isEnabled, isEnabled ? "" : offReason));
        }

        ChosenFoundTool = FoundTools.FirstOrDefault(row => row.IsEnabled) ?? FoundTools.FirstOrDefault();
        ToolFinderMessage = FoundTools.Count == 0 ? "No tool has these words in its name." : "";
    }
}
