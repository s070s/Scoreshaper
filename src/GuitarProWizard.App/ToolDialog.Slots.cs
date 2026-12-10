using System.Windows;
using System.Windows.Controls;
using GuitarProWizard.Core.Editing;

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

            OnChanged();
        }

        slots.Children.Add(add);
        slots.Children.Add(remove);
        add.Click += (sender, eventArgs) =>
        {
            if (boxes.Count < most)
            {
                AddSlot(boxes.Count == MostSlotsShownEmpty ? field.SlotChoices[0] : NextSlot(field, boxes[^1].SelectedItem as string));
                OnChanged();
            }
        };
        remove.Click += (sender, eventArgs) =>
        {
            if (boxes.Count > 0)
            {
                slots.Children.Remove(boxes[^1]);
                boxes.RemoveAt(boxes.Count - 1);
                OnChanged();
            }
        };
        Write(text);
        return (slots, add, () => field.TextOfSlots(boxes.Select(box => box.SelectedItem as string ?? "")), Write);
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
