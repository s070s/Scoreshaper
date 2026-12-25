using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.App;

/// <summary>A pair list as rows: each pitch found in the selection, and a note and an octave it becomes; the rules no row shows are named under them and kept.</summary>
public partial class ToolDialog
{
    private (FrameworkElement, Control, Func<string>, Action<string>) MakePairList(ToolField field, string text)
    {
        var panel = new StackPanel();
        var pickers = new List<(int From, bool IsDrum, Control Focus, Func<string> Read, Action<string> Write)>();
        var keptText = new TextBlock { Style = (Style)FindResource("Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        string kept = "";
        foreach (int pitch in request.Found)
        {
            string from = NoteNames.ToName(pitch);
            var (picker, focus, read, write) = MakePitch(field with { Label = $"{from} becomes" }, from);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var label = new TextBlock { Text = $"{from} becomes", MinWidth = 90, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(label, Dock.Left);
            row.Children.Add(label);
            row.Children.Add(picker);
            panel.Children.Add(row);
            pickers.Add((pitch, false, focus, read, write));
        }

        // Drums have rows of their own, also when a note of the selection has the same number.
        foreach (int sound in request.FoundDrums)
        {
            string from = DrumKit.NameOf(sound);
            var names = EuclidTool.DrumSounds.Select(entry => entry.Words).Append(from).Distinct().ToList();
            var box = new ComboBox { ItemsSource = names, SelectedItem = from };
            System.Windows.Automation.AutomationProperties.SetName(box, $"{from} becomes");
            box.SelectionChanged += (sender, eventArgs) => OnChanged();
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            var label = new TextBlock { Text = $"{from} becomes", MinWidth = 90, VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(label, Dock.Left);
            row.Children.Add(label);
            row.Children.Add(box);
            panel.Children.Add(row);
            pickers.Add((sound, true, box, () => NoteNames.ToName(SoundOf(box.SelectedItem as string, sound)), text => box.SelectedItem = NoteNames.TryParse(text, out int to) ? DrumKit.NameOf(to) : from));
        }

        panel.Children.Add(keptText);

        void Write(string rules)
        {
            var (rows, keptRules) = RemapRows.Read(rules, request.Found, request.FoundDrums);
            kept = keptRules;
            keptText.Text = kept.Length == 0 ? "" : $"Other rules, kept: {kept}";
            foreach (var (picker, row) in pickers.Zip(rows))
            {
                picker.Write(NoteNames.ToName(row.To));
            }
        }

        string Read() => RemapRows.Write([.. pickers.Select(picker => new RemapRow(picker.From, NoteNames.TryParse(picker.Read(), out int to) ? to : picker.From, picker.IsDrum))], kept);

        Write(text);
        return (panel, pickers[0].Focus, Read, Write);
    }

    /// <summary>Named notes as a row per name (a technique): a check box and the note it gets; only ticked rows are kept.</summary>
    private (FrameworkElement, Control, Func<string>, Action<string>) MakeNamedNotes(ToolField field, string text)
    {
        const string FirstNote = "C1";
        var panel = new StackPanel();
        var rows = new List<(string Name, CheckBox Box, Func<string> Read, Action<string> Write)>();
        foreach (string name in field.Choices!)
        {
            var box = new CheckBox { Content = name, MinWidth = 130, VerticalAlignment = VerticalAlignment.Center };
            box.Click += (sender, eventArgs) => OnChanged();
            var (picker, _, read, write) = MakePitch(field with { Label = $"{name} note" }, FirstNote);
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
            DockPanel.SetDock(box, Dock.Left);
            row.Children.Add(box);
            row.Children.Add(picker);
            panel.Children.Add(row);
            rows.Add((name, box, read, write));
        }

        void Write(string written)
        {
            var pairs = ToolField.NamedNotesOf(written);
            foreach (var row in rows)
            {
                var pair = pairs.FirstOrDefault(pair => string.Equals(pair.Name, row.Name, StringComparison.OrdinalIgnoreCase));
                row.Box.IsChecked = pair.Name is not null;
                row.Write(pair.Note ?? FirstNote);
            }
        }

        Write(text);
        return (panel, rows[0].Box, () => string.Join(", ", rows.Where(row => row.Box.IsChecked == true).Select(row => $"{row.Name}={row.Read()}")), Write);
    }

    /// <summary>The sound number of a drum name of the list; the sound itself when the name is not in the common kit.</summary>
    private static int SoundOf(string? name, int sound) =>
        EuclidTool.DrumSounds.Where(entry => entry.Words == name).Select(entry => entry.Sound).DefaultIfEmpty(sound).First();
}
