using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using Microsoft.Win32;

namespace GuitarProWizard.App;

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

    /// <summary>Returns the typed preset name (trimmed), or null when the musician cancels.</summary>
    public static string? AskPresetName()
    {
        var window = new PresetNameWindow { Owner = Application.Current.MainWindow };
        return window.ShowDialog() == true ? window.PresetName : null;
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
