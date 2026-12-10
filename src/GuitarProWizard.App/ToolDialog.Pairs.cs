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
        var pickers = new List<(int From, Control Focus, Func<string> Read, Action<string> Write)>();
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
            pickers.Add((pitch, focus, read, write));
        }

        panel.Children.Add(keptText);

        void Write(string rules)
        {
            var (rows, keptRules) = RemapRows.Read(rules, request.Found);
            kept = keptRules;
            keptText.Text = kept.Length == 0 ? "" : $"Other rules, kept: {kept}";
            foreach (var (picker, row) in pickers.Zip(rows))
            {
                picker.Write(NoteNames.ToName(row.To));
            }
        }

        string Read() => RemapRows.Write([.. pickers.Select(picker => new RemapRow(picker.From, NoteNames.TryParse(picker.Read(), out int to) ? to : picker.From))], kept);

        Write(text);
        return (panel, pickers[0].Focus, Read, Write);
    }
}
