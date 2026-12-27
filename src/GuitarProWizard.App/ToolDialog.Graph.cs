using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GuitarProWizard.Core.Editing;

namespace GuitarProWizard.App;

/// <summary>
/// A curve setting as a graph (<see cref="BendGraphControl"/>) with a drop-down of preset curves, at the top of the dialog. The graph and the other settings follow each other: a change of the graph
/// writes the settings the field names (<see cref="ToolField.SettingsFollowingCurve"/>), a change of those redraws the graph (<see cref="ToolField.CurveFollowingSettings"/>).
/// </summary>
public partial class ToolDialog
{
    private const string PresetHint = "Presets set the curve; drag a point, click the line to add one, right-click a point to delete it.";

    // True while the graph and the other settings are being matched to each other, so the writes of one do not start the other.
    private bool isSyncing;
    private string settingsSeen = "";

    private (FrameworkElement, Control, Func<string>, Action<string>) MakeCurve(ToolField field, string text)
    {
        // The graph holds the curve the window opens with, also where it goes beyond the field's usual range.
        var opened = BendGraph.TryParse(text, out var parsed) ? parsed : [];
        var editor = new BendGraphEditor(BendGraph.For(field.Min, field.Max, opened));
        SetCurve(editor, text);
        var presetList = field.CurvePresets ?? BendGraphPreset.All;
        var presets = new ComboBox { ItemsSource = presetList.Select(preset => preset.Name), Margin = new Thickness(0, 8, 0, 0) };
        System.Windows.Automation.AutomationProperties.SetName(presets, "Curve preset");
        var pointLine = new TextBlock { Style = (Style)FindResource("Caption"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        LiveText.SetAnnounces(pointLine, true);
        var graph = new BendGraphControl(editor);
        graph.Said += sentence => LiveText.SayAgain(pointLine, sentence);
        // The list names the curve on the graph, and nothing for a curve of one's own; showing that name must not load the preset again.
        bool isShowingPreset = false;
        void ShowPresetOfCurve()
        {
            isShowingPreset = true;
            presets.SelectedIndex = editor.PresetIndexOf(presetList);
            isShowingPreset = false;
        }

        ShowPresetOfCurve();
        editor.Changed += () =>
        {
            OnGraphChanged(field, editor);
            ShowPresetOfCurve();
        };
        presets.SelectionChanged += (sender, eventArgs) =>
        {
            if (!isShowingPreset && presets.SelectedIndex >= 0)
            {
                editor.LoadPreset(presetList[presets.SelectedIndex]);
                LiveText.SayAgain(pointLine, editor.ChosenText);
            }
        };
        presets.PreviewMouseWheel += (sender, eventArgs) => eventArgs.Handled = !presets.IsDropDownOpen;
        presets.PreviewKeyDown += (sender, eventArgs) =>
        {
            bool isPlainKey = (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt)) == 0;
            if (!presets.IsDropDownOpen && presets.SelectedIndex < 0 && isPlainKey && BendGraphEditor.KeyWouldChooseAPreset(eventArgs.Key.ToString()))
            {
                presets.IsDropDownOpen = true;
                eventArgs.Handled = true;
            }
        };
        var panel = new StackPanel();
        panel.Children.Add(graph);
        panel.Children.Add(pointLine);
        panel.Children.Add(presets);
        panel.Children.Add(new TextBlock { Text = PresetHint, Style = (Style)FindResource("Hint"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
        return (panel, presets, () => editor.Graph.ToText(), curveText => SetCurve(editor, curveText));
    }

    /// <summary>A text that is no curve leaves the graph as it is.</summary>
    private static void SetCurve(BendGraphEditor editor, string text)
    {
        if (BendGraph.TryParse(text, out var curve))
        {
            editor.SetCurve(curve, keepsEndPlaces: true);
        }
    }

    /// <summary>The graph changed by hand or by a preset: the settings that follow it are written, then the dialog updates as for any change.</summary>
    private void OnGraphChanged(ToolField field, BendGraphEditor editor)
    {
        if (isSyncing)
        {
            return;
        }

        isSyncing = true;
        try
        {
            foreach (var (key, text) in field.SettingsFollowingCurve?.Invoke(editor.Graph.ToText()) ?? [])
            {
                rows.FirstOrDefault(row => row.Field.Key == key)?.Write(text);
            }

            settingsSeen = SettingsText();
        }
        finally
        {
            isSyncing = false;
        }

        OnChanged();
    }

    /// <summary>A setting other than the curve changed: the graph shows the curve the settings make now (nothing when they keep the graph's own, as Custom curve does).</summary>
    private void FollowSettingsWithGraph(ToolValues values)
    {
        string seen = SettingsText();
        var curveRow = rows.FirstOrDefault(row => row.Field.Kind == ToolFieldKind.Curve);
        if (curveRow is null || seen == settingsSeen)
        {
            return;
        }

        settingsSeen = seen;
        string? curve = curveRow.Field.CurveFollowingSettings?.Invoke(values);
        if (curve is null)
        {
            return;
        }

        isSyncing = true;
        try
        {
            curveRow.Write(curve);
        }
        finally
        {
            isSyncing = false;
        }
    }

    /// <summary>The settings that are not the curve, as one text, to tell when one of them changed.</summary>
    private string SettingsText() => string.Join('|', rows.Where(row => row.Field.Kind != ToolFieldKind.Curve).Select(row => row.Read()));
}
