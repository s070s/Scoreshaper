using System.Windows.Input;

namespace GuitarProWizard.App;

/// <summary>The two icons on a file tree row (FileTree style in App.xaml). The screen adds a CommandBinding for each on the tree; the row is the command target.</summary>
public static class FileTreeCommands
{
    public static readonly RoutedUICommand Rename = new("Rename", nameof(Rename), typeof(FileTreeCommands));
    public static readonly RoutedUICommand Delete = new("Delete", nameof(Delete), typeof(FileTreeCommands));
}
