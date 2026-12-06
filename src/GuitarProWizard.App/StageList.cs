using System.Collections.Specialized;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace GuitarProWizard.App;

public enum StageState { Upcoming, Current, Done }

/// <summary>
/// Numbered stages in a row (the look is StageListStyle in App.xaml): the Items are the stage names, CurrentStage (1 for the
/// first) is the one now. Earlier stages show a green tick. Each stage is named for a screen reader, like
/// "Stage 2 of 4, What is in it, current".
/// </summary>
public sealed class StageList : ItemsControl
{
    public static readonly DependencyProperty CurrentStageProperty = DependencyProperty.Register(
        nameof(CurrentStage), typeof(int), typeof(StageList), new PropertyMetadata(1, (sender, _) => ((StageList)sender).ShowStates()));

    public static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
        "State", typeof(StageState), typeof(StageList), new PropertyMetadata(StageState.Upcoming));

    public static readonly DependencyProperty NumberProperty = DependencyProperty.RegisterAttached(
        "Number", typeof(int), typeof(StageList), new PropertyMetadata(0));

    public StageList()
    {
        SetResourceReference(StyleProperty, "StageListStyle");
    }

    public int CurrentStage
    {
        get => (int)GetValue(CurrentStageProperty);
        set => SetValue(CurrentStageProperty, value);
    }

    public static StageState GetState(DependencyObject stage) => (StageState)stage.GetValue(StateProperty);

    public static int GetNumber(DependencyObject stage) => (int)stage.GetValue(NumberProperty);

    /// <summary>What a screen reader says for one stage; number counts from 1.</summary>
    public static string Describe(int number, int total, string name, StageState state)
    {
        string ending = state switch { StageState.Current => ", current", StageState.Done => ", done", _ => "" };
        return $"Stage {number} of {total}, {name}{ending}";
    }

    protected override bool IsItemItsOwnContainerOverride(object item) => item is ContentControl;

    protected override DependencyObject GetContainerForItemOverride() => new ContentControl();

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);
        ShowState(element, ItemContainerGenerator.IndexFromContainer(element), item);
    }

    protected override void OnItemsChanged(NotifyCollectionChangedEventArgs e)
    {
        base.OnItemsChanged(e);
        ShowStates();
    }

    private void ShowStates()
    {
        for (int index = 0; index < Items.Count; index++)
        {
            if (ItemContainerGenerator.ContainerFromIndex(index) is { } container)
            {
                ShowState(container, index, Items[index]);
            }
        }
    }

    private void ShowState(DependencyObject container, int index, object? item)
    {
        int number = index + 1;
        StageState state = number < CurrentStage ? StageState.Done : number == CurrentStage ? StageState.Current : StageState.Upcoming;
        container.SetValue(NumberProperty, number);
        container.SetValue(StateProperty, state);
        AutomationProperties.SetName(container, Describe(number, Items.Count, item?.ToString() ?? "", state));
    }
}
