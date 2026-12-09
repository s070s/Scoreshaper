using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// The one dialog of every score tool: a row per <see cref="ToolField"/> (a text box, a drop-down or a check box), the preview sentence
/// and OK / Cancel. Keyboard only: Tab walks the rows, Enter is OK, Esc is Cancel. OK closes it with the chosen values (<see cref="Chosen"/>);
/// a value that does not suit its field keeps the window open and says why. The tool's own work is not here (ToolRunner runs it).
/// </summary>
public partial class ToolDialog : Window
{
    private readonly ToolRequest request;
    private readonly List<(ToolField Field, Control Control)> rows = [];

    public ToolDialog(ToolRequest request)
    {
        this.request = request;
        InitializeComponent();
        Title = request.Tool.Label;
        foreach (var field in request.Tool.Fields)
        {
            rows.Add((field, AddRow(field, request.Values.Text(field.Key))));
        }

        ShowPreview();
        Loaded += (sender, eventArgs) => FocusRow(rows[0].Control);
    }

    /// <summary>The settings of the OK press; null when the dialog was cancelled.</summary>
    public ToolValues? Chosen { get; private set; }

    private Control AddRow(ToolField field, string text)
    {
        Control control = field.Kind switch
        {
            ToolFieldKind.Choice => MakeChoice(field, text),
            ToolFieldKind.Toggle => MakeToggle(field, text),
            _ => MakeNumber(text),
        };
        System.Windows.Automation.AutomationProperties.SetName(control, field.Label);
        if (field.Kind == ToolFieldKind.Toggle)
        {
            control.Margin = new Thickness(0, 6, 0, 0);
            FieldRows.Children.Add(control);
            return control;
        }

        var label = new TextBlock { Text = field.Label, Margin = new Thickness(0, 8, 0, 4) };
        FieldRows.Children.Add(label);
        FieldRows.Children.Add(field.Key == HumanizeNotes.SeedKey && control is TextBox seedBox ? WithRollButton(seedBox) : control);
        return control;
    }

    /// <summary>The seed box with a Roll button beside it: Roll puts a new random seed in the box, so OK runs the tool on a new roll of the dice.</summary>
    private static DockPanel WithRollButton(TextBox seedBox)
    {
        var button = new Button { Content = "Roll", MinWidth = 70, Margin = new Thickness(8, 0, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(button, "Roll");
        button.Click += (sender, eventArgs) => seedBox.Text = HumanizeNotes.RollSeed(Random.Shared).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var panel = new DockPanel();
        DockPanel.SetDock(button, Dock.Right);
        panel.Children.Add(button);
        panel.Children.Add(seedBox);
        return panel;
    }

    private TextBox MakeNumber(string text)
    {
        var box = new TextBox { Text = text };
        box.TextChanged += (sender, eventArgs) => ShowPreview();
        return box;
    }

    private ComboBox MakeChoice(ToolField field, string text)
    {
        var box = new ComboBox { ItemsSource = field.Choices, SelectedItem = text };
        box.SelectionChanged += (sender, eventArgs) => ShowPreview();
        return box;
    }

    private CheckBox MakeToggle(ToolField field, string text)
    {
        var box = new CheckBox { Content = field.Label, IsChecked = text == ToolField.ToggleText(true) };
        box.Click += (sender, eventArgs) => ShowPreview();
        return box;
    }

    private static string TextOf(Control control) => control switch
    {
        TextBox box => box.Text.Trim(),
        ComboBox box => box.SelectedItem as string ?? "",
        CheckBox box => ToolField.ToggleText(box.IsChecked == true),
        _ => "",
    };

    private ToolValues ReadValues() => new(rows.ToDictionary(row => row.Field.Key, row => TextOf(row.Control)));

    /// <summary>The preview sentence for the settings as typed now; none while a setting does not suit its field.</summary>
    private void ShowPreview()
    {
        if (rows.Count == 0)
        {
            return;
        }

        var values = ReadValues();
        bool isReady = values.Problem(request.Tool.Fields).Length == 0;
        PreviewText.Text = isReady ? request.Preview(values) : "";
        ProblemText.Text = "";
    }

    private void OnOkClick(object sender, RoutedEventArgs eventArgs)
    {
        var values = ReadValues();
        foreach (var (field, control) in rows)
        {
            string problem = field.Problem(values.Text(field.Key));
            if (problem.Length > 0)
            {
                ProblemText.Text = problem;
                FocusRow(control);
                return;
            }
        }

        Chosen = values;
        DialogResult = true;
    }

    private static void FocusRow(Control control)
    {
        control.Focus();
        if (control is TextBox box)
        {
            box.SelectAll();
        }
    }
}
