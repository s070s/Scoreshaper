using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Pitch;

namespace GuitarProWizard.App;

/// <summary>
/// A chord list as one row of drop-downs per chord (root, kind, added note, inversion, slash bass) with buttons to add a chord, take one off, and add one of
/// the chords that fit the dialog's scale. A list that holds words that are no chord stays a text box, so nothing typed is lost.
/// </summary>
public partial class ToolDialog
{
    private const string NoSlashBass = "No slash bass";
    private static readonly string[] InversionNames = ["Root lowest", "1st inversion", "2nd inversion", "3rd inversion"];

    private (FrameworkElement, Control, Func<string>, Action<string>) MakeChordList(ToolField field, string text)
    {
        var tokens = ChordToken.ParseAll(text, out var unknown);
        if (unknown.Count > 0)
        {
            return MakeText(field, text);
        }

        var panel = new StackPanel();
        var chords = new StackPanel();
        var buttons = new WrapPanel();
        var add = new Button { Content = "+ Chord", MinWidth = 70, Margin = new Thickness(0, 0, 4, 4) };
        var fit = new Button { Content = "Chords that fit…", MinWidth = 70, Margin = new Thickness(0, 0, 4, 4) };
        System.Windows.Automation.AutomationProperties.SetName(add, $"{field.Label}: a chord more");
        System.Windows.Automation.AutomationProperties.SetName(fit, $"{field.Label}: chords that fit the scale");
        var reads = new List<Func<ChordToken>>();

        void AddChord(ChordToken token)
        {
            var (row, read) = MakeChordRow(field, token, reads.Count + 1, remove: rowToRemove =>
            {
                int index = chords.Children.IndexOf(rowToRemove);
                chords.Children.RemoveAt(index);
                reads.RemoveAt(index);
                OnChanged();
            });
            chords.Children.Add(row);
            reads.Add(read);
        }

        void Write(string written)
        {
            chords.Children.Clear();
            reads.Clear();
            foreach (var token in ChordToken.ParseAll(written, out _))
            {
                AddChord(token);
            }

            OnChanged();
        }

        add.Click += (sender, eventArgs) =>
        {
            AddChord(reads.Count > 0 ? reads[^1]() : new ChordToken("C", ChordQualities.All[0].Name));
            OnChanged();
        };
        fit.Click += (sender, eventArgs) => ShowChordsThatFit(field, fit, token =>
        {
            AddChord(token);
            OnChanged();
        });
        buttons.Children.Add(add);
        if (field.ChordScaleKeys is not null)
        {
            buttons.Children.Add(fit);
        }

        panel.Children.Add(chords);
        panel.Children.Add(buttons);
        foreach (var token in tokens)
        {
            AddChord(token);
        }

        return (panel, add, () => ChordToken.Join(reads.Select(read => read())), Write);
    }

    /// <summary>One chord's drop-downs and its remove button; the function reads the chord as chosen now.</summary>
    private (FrameworkElement Row, Func<ChordToken> Read) MakeChordRow(ToolField field, ChordToken token, int number, Action<FrameworkElement> remove)
    {
        string name = $"{field.Label} chord {number}";
        List<string> roots = [.. field.AllowsNoChord ? [ChordToken.NoChord] : Array.Empty<string>(), .. ChordToken.NoteNames, .. ChordToken.Numerals];
        var root = ChordBox(roots, token.Root, $"{name} root", 70);
        var kind = ChordBox([.. ChordQualities.All.Select(quality => quality.Name)], token.IsNoChord ? ChordQualities.All[0].Name : token.Quality, $"{name} kind", 130);
        var added = ChordBox(ChordQualities.AdditionNames, token.Added, $"{name} added note", 70);
        var inversion = ChordBox(InversionNames, InversionNames[Math.Clamp(token.Inversion, 0, InversionNames.Length - 1)], $"{name} inversion", 110);
        var bass = ChordBox([NoSlashBass, .. ChordToken.NoteNames], token.Bass.Length > 0 ? token.Bass : NoSlashBass, $"{name} slash bass", 110);
        var removeButton = new Button { Content = "x", MinWidth = 28, Margin = new Thickness(0, 0, 4, 4) };
        System.Windows.Automation.AutomationProperties.SetName(removeButton, $"{name}: take it off");
        var row = new WrapPanel();
        foreach (var part in new Control[] { root, kind, added, inversion, bass, removeButton })
        {
            row.Children.Add(part);
        }

        void ShowParts()
        {
            bool isChord = root.SelectedItem as string != ChordToken.NoChord;
            kind.IsEnabled = added.IsEnabled = inversion.IsEnabled = isChord;
            bass.IsEnabled = isChord && !ChordToken.Numerals.Contains(root.SelectedItem as string ?? "");
        }

        root.SelectionChanged += (sender, eventArgs) => ShowParts();
        removeButton.Click += (sender, eventArgs) => remove(row);
        ShowParts();

        ChordToken Read()
        {
            string rootText = root.SelectedItem as string ?? ChordToken.NoChord;
            if (rootText == ChordToken.NoChord)
            {
                return ChordToken.NoChordToken;
            }

            string bassText = bass.IsEnabled && bass.SelectedItem is string chosen && chosen != NoSlashBass ? chosen : "";
            return new ChordToken(rootText, kind.SelectedItem as string ?? "", added.SelectedItem as string ?? ChordQualities.NoAddition, bassText, inversion.SelectedIndex);
        }

        return (row, Read);
    }

    private ComboBox ChordBox(IReadOnlyList<string> choices, string chosen, string name, double width)
    {
        var box = new ComboBox { ItemsSource = choices, SelectedItem = chosen, MinWidth = width, Margin = new Thickness(0, 0, 4, 4) };
        System.Windows.Automation.AutomationProperties.SetName(box, name);
        box.SelectionChanged += (sender, eventArgs) => OnChanged();
        return box;
    }

    /// <summary>A menu of the chords that fit the scale chosen in the dialog now; picking one adds it to the list.</summary>
    private void ShowChordsThatFit(ToolField field, Button button, Action<ChordToken> pick)
    {
        var menu = new ContextMenu { PlacementTarget = button, MaxHeight = SystemParameters.WorkArea.Height * 0.6 };
        foreach (var token in ChordFit.For(field, ReadValues(), request.SongRoot, request.SongScaleName))
        {
            var item = new MenuItem { Header = token.Text };
            item.Click += (sender, eventArgs) => pick(token);
            menu.Items.Add(item);
        }

        if (menu.Items.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "No common chord fits this scale", IsEnabled = false });
        }

        menu.IsOpen = true;
    }
}
