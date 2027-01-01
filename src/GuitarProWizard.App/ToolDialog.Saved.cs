using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>The saved-items row of the tool dialog: the saved names, and Load, Save, Rename and Delete, which act at once (not on OK).</summary>
public partial class ToolDialog
{
    private ComboBox? savedNames;

    private void AddSavedRow()
    {
        if (request.Tool.SavedItems is not { } saved)
        {
            return;
        }

        string plural = saved.Word + "s";
        savedNames = new ComboBox { ItemsSource = saved.Names, MinWidth = 160 };
        TypedList.Apply(savedNames);
        System.Windows.Automation.AutomationProperties.SetName(savedNames, $"Saved {plural}");
        EnterInNameBox.Runs(savedNames, () => SaveSaved(saved, savedNames.Text.Trim()));
        // Another name typed or chosen: the lines spoke of the one before.
        savedNames.SelectionChanged += (sender, eventArgs) => ClearLines();
        savedNames.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((sender, eventArgs) => ClearLines()));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        foreach (var (label, act) in new (string, Action<ISavedToolItems, string>)[] { ("Load", LoadSaved), ("Save", SaveSaved), ("Rename…", RenameSaved), ("Delete", DeleteSaved) })
        {
            var button = new Button { Content = label, MinWidth = 70, Margin = new Thickness(0, 0, 6, 0) };
            System.Windows.Automation.AutomationProperties.SetName(button, $"{label.TrimEnd('…')} the {saved.Word}");
            button.Click += (sender, eventArgs) => act(saved, savedNames.Text.Trim());
            buttons.Children.Add(button);
        }

        var row = new StackPanel();
        row.Children.Add(new TextBlock { Text = $"Saved {plural}", Margin = new Thickness(0, 12, 0, 4) });
        row.Children.Add(savedNames);
        row.Children.Add(buttons);
        FieldRows.Children.Add(row);
    }

    private void LoadSaved(ISavedToolItems saved, string name)
    {
        var (values, problem) = saved.Load(name, ReadValues());
        if (problem.Length > 0)
        {
            ShowProblem(problem);
            return;
        }

        foreach (var row in rows)
        {
            row.Write(values.Text(row.Field.Key));
        }

        OnChanged();
        LiveText.SayAgain(DoneText, saved.LoadedSentence(name));
    }

    /// <summary>Shows why an item cannot be changed, before anything is asked about it.</summary>
    private bool IsRefused(ISavedToolItems saved, string name)
    {
        string problem = saved.ProblemOfChange(name);
        if (problem.Length == 0)
        {
            return false;
        }

        ShowProblem(problem);
        return true;
    }

    private void SaveSaved(ISavedToolItems saved, string name)
    {
        var values = ReadValues();
        if (ShowsFirstFault(values) || IsRefused(saved, name))
        {
            return;
        }

        bool replaces = saved.Names.Contains(name.Trim(), StringComparer.OrdinalIgnoreCase);
        if (replaces && !Dialogs.Ask($"Replace the {saved.Word} {name.Trim()}?\n\n{DeleteQuestions.SavedAlready(saved.Word)}", "Replace"))
        {
            return;
        }

        Report(saved, saved.Save(name, values.WithDefaultsForHiddenFaults(request.Tool.Fields)), $"Saved the {saved.Word} {name}.", name);
    }

    private void RenameSaved(ISavedToolItems saved, string name)
    {
        if (!saved.Names.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            ShowProblem($"Choose a saved {saved.Word} to rename first.");
            return;
        }

        if (IsRefused(saved, name))
        {
            return;
        }

        string? newName = Dialogs.AskName($"Rename the {saved.Word} {name}", name, typed => typed.Trim().Length == 0 ? "Type a name." : saved.RenameProblem(name, typed));
        if (newName is not null)
        {
            Report(saved, saved.Rename(name, newName), $"Renamed the {saved.Word} {name} to {newName}.", newName);
        }
    }

    private void DeleteSaved(ISavedToolItems saved, string name)
    {
        if (!saved.Names.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            ShowProblem($"Choose a saved {saved.Word} to delete first.");
            return;
        }

        if (IsRefused(saved, name))
        {
            return;
        }

        if (Dialogs.Ask($"Delete the {saved.Word} {name}?\n\nThis cannot be undone.", "Delete", removesFiles: true))
        {
            Report(saved, saved.Delete(name), $"Deleted the {saved.Word} {name}.", "");
        }
    }

    /// <summary>Says how the action went and shows the saved names as they are now.</summary>
    private void Report(ISavedToolItems saved, string problem, string done, string nameAfter)
    {
        if (problem.Length > 0)
        {
            ShowProblem(problem);
            return;
        }

        if (savedNames is not null)
        {
            savedNames.ItemsSource = saved.Names;
            savedNames.Text = nameAfter;
        }

        // Said last: showing the name above empties both lines.
        ProblemText.Text = "";
        LiveText.SayAgain(DoneText, done);
    }

    private void ClearLines()
    {
        DoneText.Text = "";
        ProblemText.Text = "";
    }

    /// <summary>Only the red sentence stays: the green one of an earlier action would contradict it.</summary>
    private void ShowProblem(string text)
    {
        DoneText.Text = "";
        ProblemText.Text = text;
    }
}
