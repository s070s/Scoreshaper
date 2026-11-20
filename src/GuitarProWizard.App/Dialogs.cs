using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace GuitarProWizard.App;

/// <summary>What the buyer chose when asked whether a preset may replace their own settings.</summary>
public enum ReplaceChoice { Cancel, SaveFirst, Replace }

/// <summary>Small windows and Explorer calls used by the view model.</summary>
public static class Dialogs
{
    private const string AppTitle = Core.Settings.ProductInfo.Name;

    /// <summary>Returns the chosen folder, or null when the musician cancels.</summary>
    public static string? PickFolder(string title, string currentFolder)
    {
        var dialog = new OpenFolderDialog { Title = title };
        if (Directory.Exists(currentFolder))
        {
            dialog.InitialDirectory = currentFolder;
        }

        bool? chosen = dialog.ShowDialog(Application.Current.MainWindow);
        return chosen == true ? dialog.FolderName : null;
    }

    /// <summary>
    /// Returns the typed preset name (trimmed), or null when the musician cancels. The window also lists the saved presets
    /// with Rename and Delete; "rename" and "delete" do the change and return "" or the problem in plain words.
    /// </summary>
    public static string? AskPresetName(
        Func<List<string>> savedNames, Func<string, string, string> rename, Func<string, string> delete)
    {
        var window = new PresetNameWindow(savedNames, rename, delete) { Owner = Application.Current.MainWindow };
        return window.ShowDialog() == true ? window.PresetName : null;
    }

    /// <summary>"Replace your settings with ...?" with the buttons "Save mine first", "Replace" and "Cancel" ("Cancel" is the default).</summary>
    public static ReplaceChoice AskReplaceSettings(string presetName)
    {
        var choice = ReplaceChoice.Cancel;
        var window = new Window
        {
            Title = AppTitle,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current.MainWindow,
            Style = (Style)Application.Current.FindResource("WindowStyle"),
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(ChoiceButton("Save mine first…", () => choice = ReplaceChoice.SaveFirst, window, isCancel: false));
        buttons.Children.Add(ChoiceButton("Replace", () => choice = ReplaceChoice.Replace, window, isCancel: false));
        buttons.Children.Add(ChoiceButton("Cancel", () => choice = ReplaceChoice.Cancel, window, isCancel: true));

        var content = new StackPanel { Margin = new Thickness(20), Width = 420 };
        content.Children.Add(new TextBlock { Text = $"Replace your settings with \"{presetName}\"?", FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(new TextBlock
        {
            Text = "You changed the settings, and they are not saved as a preset yet. Choosing this preset replaces all of them.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
        });
        content.Children.Add(buttons);
        window.Content = content;
        window.ShowDialog();
        return choice;
    }

    /// <summary>A question whose button names what it does ("Move to Recycle Bin"), next to "Cancel", which is the default so Enter never does it by accident.</summary>
    public static bool Ask(string message, string actionText)
    {
        bool confirmed = false;
        var window = new Window
        {
            Title = AppTitle,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current.MainWindow,
            Style = (Style)Application.Current.FindResource("WindowStyle"),
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
        buttons.Children.Add(ChoiceButton(actionText, () => confirmed = true, window, isCancel: false));
        buttons.Children.Add(ChoiceButton("Cancel", () => confirmed = false, window, isCancel: true));

        var content = new StackPanel { Margin = new Thickness(20), Width = 460 };
        content.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        content.Children.Add(buttons);
        window.Content = content;
        window.ShowDialog();
        return confirmed;
    }

    private static Button ChoiceButton(string text, Action onChosen, Window window, bool isCancel)
    {
        var button = new Button { Content = text, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0), IsCancel = isCancel, IsDefault = isCancel };
        button.Click += (sender, eventArgs) =>
        {
            onChosen();
            window.Close();
        };
        return button;
    }

    public static void ShowText(string title, string text, string extraButtonText = "", Action? extraAction = null)
    {
        var window = new TextWindow(title, text, extraButtonText, extraAction) { Owner = Application.Current.MainWindow };
        window.ShowDialog();
    }

    public static void ShowAbout()
    {
        var window = new AboutWindow { Owner = Application.Current.MainWindow };
        window.ShowDialog();
    }

    public static void ShowMessage(string message)
    {
        MessageBox.Show(Application.Current.MainWindow, message, AppTitle, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    public static void ShowProblem(string message)
    {
        MessageBox.Show(Application.Current.MainWindow, message, AppTitle, MessageBoxButton.OK, MessageBoxImage.Error);
    }

    /// <summary>Yes/No question; "No" is the default so Enter never deletes by accident.</summary>
    public static bool Confirm(string message)
    {
        var answer = MessageBox.Show(
            Application.Current.MainWindow, message, AppTitle, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        return answer == MessageBoxResult.Yes;
    }

    private static DetailsWindow? detailsWindow;

    /// <summary>Opens the Details page (the log); when it is open already, brings it to the front.</summary>
    public static void ShowDetails(ViewModels.MainViewModel viewModel)
    {
        if (detailsWindow != null)
        {
            detailsWindow.Activate();
            return;
        }

        detailsWindow = new DetailsWindow(viewModel) { Owner = Application.Current.MainWindow };
        detailsWindow.Closed += (_, _) => detailsWindow = null;
        detailsWindow.Show();
    }

    /// <summary>Opens the folder in Explorer. Returns "" on success, otherwise the problem (naming the folder as "folderName").</summary>
    public static string OpenFolder(string folder, string folderName)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
            return "";
        }
        catch (Win32Exception exception)
        {
            return $"Could not open {folderName}: {exception.Message}";
        }
    }
}
