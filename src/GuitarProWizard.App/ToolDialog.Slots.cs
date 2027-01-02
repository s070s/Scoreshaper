using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;
using GuitarProWizard.Core.Help;
using GuitarProWizard.Core.Music;

namespace GuitarProWizard.App;

/// <summary>A step pattern or an order list as a row of drop-downs, one per step, with + (a step more) and - (the last step off).</summary>
public partial class ToolDialog
{
    private const int MostSlotsShownEmpty = 0;

    private (FrameworkElement, Control, Func<string>, Action<string>) MakeSlots(ToolField field, string text)
    {
        var slots = new WrapPanel();
        var add = new Button { Content = "+", MinWidth = 36, Margin = new Thickness(0, 0, 4, 4) };
        var remove = new Button { Content = "-", MinWidth = 36, Margin = new Thickness(0, 0, 4, 4) };
        System.Windows.Automation.AutomationProperties.SetName(add, $"{field.Label}: a step more");
        System.Windows.Automation.AutomationProperties.SetName(remove, $"{field.Label}: the last step off");
        var boxes = new List<ComboBox>();
        int most = field.Kind == ToolFieldKind.StepPattern ? field.Max : field.SlotChoices.Count;

        void AddSlot(string value)
        {
            var box = new ComboBox { ItemsSource = field.SlotChoices, SelectedItem = value, MinWidth = 50, Margin = new Thickness(0, 0, 4, 4) };
            System.Windows.Automation.AutomationProperties.SetName(box, $"{field.Label} step {boxes.Count + 1}");
            box.SelectionChanged += (sender, eventArgs) => OnChanged();
            boxes.Add(box);
            slots.Children.Insert(slots.Children.Count - 2, box);
        }

        void Write(string written)
        {
            foreach (var box in boxes)
            {
                slots.Children.Remove(box);
            }

            boxes.Clear();
            foreach (string slot in field.SlotsOf(written))
            {
                AddSlot(slot);
            }

            ShowLimit(add, remove, boxes.Count, most);
            OnChanged();
        }

        slots.Children.Add(add);
        slots.Children.Add(remove);
        SayLimit(add, most, field.Kind == ToolFieldKind.StepPattern ? "steps" : "numbers");
        add.Click += (sender, eventArgs) =>
        {
            if (boxes.Count < most)
            {
                AddSlot(boxes.Count == MostSlotsShownEmpty ? field.SlotChoices[0] : NextSlot(field, boxes[^1].SelectedItem as string));
                ShowLimit(add, remove, boxes.Count, most);
                OnChanged();
            }
        };
        remove.Click += (sender, eventArgs) =>
        {
            if (boxes.Count > 0)
            {
                slots.Children.Remove(boxes[^1]);
                boxes.RemoveAt(boxes.Count - 1);
                ShowLimit(add, remove, boxes.Count, most);
                OnChanged();
            }
        };
        Write(text);
        return (slots, add.IsEnabled ? add : remove, () => field.TextOfSlots(boxes.Select(box => box.SelectedItem as string ?? "")), Write);
    }

    /// <summary>A list of notes as rows of a note and an octave, with + (a note more, a fourth above the last) and - (the last note off).</summary>
    private (FrameworkElement, Control, Func<string>, Action<string>) MakeNoteList(ToolField field, string text)
    {
        const int FirstNote = 40;
        const int StepUp = 5;
        var panel = new StackPanel();
        var notes = new StackPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        var add = new Button { Content = "+", MinWidth = 36, Margin = new Thickness(0, 0, 4, 0) };
        var remove = new Button { Content = "-", MinWidth = 36 };
        System.Windows.Automation.AutomationProperties.SetName(add, $"{field.Label}: a note more");
        System.Windows.Automation.AutomationProperties.SetName(remove, $"{field.Label}: the last note off");
        var reads = new List<Func<string>>();

        void AddNote(string name)
        {
            var (picker, _, read, _) = MakePitch(field with { Label = $"{field.Label} note {reads.Count + 1}" }, name);
            picker.Margin = new Thickness(0, 0, 0, 4);
            notes.Children.Add(picker);
            reads.Add(read);
        }

        void Write(string written)
        {
            notes.Children.Clear();
            reads.Clear();
            foreach (string name in field.SlotsOf(written))
            {
                AddNote(name);
            }

            ShowLimit(add, remove, reads.Count, field.Max);
            OnChanged();
        }

        SayLimit(add, field.Max, "notes");
        add.Click += (sender, eventArgs) =>
        {
            if (reads.Count >= field.Max)
            {
                return;
            }

            int next = reads.Count > 0 && NoteNames.TryParse(reads[^1](), out int last) ? last + StepUp : FirstNote;
            AddNote(NoteNames.ToName(next));
            ShowLimit(add, remove, reads.Count, field.Max);
            OnChanged();
        };
        remove.Click += (sender, eventArgs) =>
        {
            if (reads.Count > 0)
            {
                notes.Children.RemoveAt(notes.Children.Count - 1);
                reads.RemoveAt(reads.Count - 1);
                ShowLimit(add, remove, reads.Count, field.Max);
                OnChanged();
            }
        };
        buttons.Children.Add(add);
        buttons.Children.Add(remove);
        panel.Children.Add(notes);
        panel.Children.Add(buttons);
        Write(text);
        return (panel, add.IsEnabled ? add : remove, () => field.TextOfSlots(reads.Select(read => read())), Write);
    }

    /// <summary>The tooltip of + says the limit; both tooltips are shown while the button is greyed.</summary>
    private static void SayLimit(Button add, int most, string things)
    {
        add.ToolTip = ListButtons.AddTip(most, things);
        ToolTipService.SetShowOnDisabled(add, true);
    }

    /// <summary>Greys + at the longest list and - at the empty one; a button that greys itself hands the keyboard to the other.</summary>
    private static void ShowLimit(Button add, Button remove, int count, int most)
    {
        bool isOnAdd = add.IsKeyboardFocused;
        bool isOnRemove = remove.IsKeyboardFocused;
        add.IsEnabled = ListButtons.CanAdd(count, most);
        remove.IsEnabled = ListButtons.CanRemove(count);
        remove.ToolTip = ListButtons.RemoveTip(count);
        ToolTipService.SetShowOnDisabled(remove, true);
        if (isOnAdd && !add.IsEnabled)
        {
            remove.Focus();
        }
        else if (isOnRemove && !remove.IsEnabled)
        {
            add.Focus();
        }
    }

    /// <summary>A note set as twelve buttons, the steps above the root (1 is the root); kept as the bit mask the field keeps.</summary>
    private (FrameworkElement, Control, Func<string>, Action<string>) MakeNoteSet(ToolField field, string text)
    {
        var panel = new WrapPanel();
        var buttons = new List<System.Windows.Controls.Primitives.ToggleButton>();
        foreach (string step in ScaleText.StepChoices)
        {
            var button = new System.Windows.Controls.Primitives.ToggleButton { Content = step, MinWidth = 40, Margin = new Thickness(0, 0, 4, 4) };
            System.Windows.Automation.AutomationProperties.SetName(button, $"{field.Label}: step {step}");
            buttons.Add(button);
            panel.Children.Add(button);
        }

        void Write(string written)
        {
            int mask = int.TryParse(written, out int parsed) ? parsed : 0;
            for (int step = 0; step < buttons.Count; step++)
            {
                buttons[step].IsChecked = (mask & (1 << step)) != 0;
            }
        }

        string Read() => buttons.Select((button, step) => button.IsChecked == true ? 1 << step : 0).Sum()
            .ToString(System.Globalization.CultureInfo.InvariantCulture);

        Write(text);
        buttons.ForEach(button => Ticks.WhenTicked(button, OnChanged));
        return (panel, buttons[0], Read, Write);
    }

    /// <summary>A new step copies the last one in a pattern; in an order list it is the next number down (6 5 4...), else the first.</summary>
    private static string NextSlot(ToolField field, string? last)
    {
        if (field.Kind != ToolFieldKind.OrderList || !int.TryParse(last, out int number) || number <= field.Min)
        {
            return last ?? field.SlotChoices[0];
        }

        return (number - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
}
