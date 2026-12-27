using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>
/// The round number of a step on the front page (the look is the StepBadge style in App.xaml). WPF gives a plain ContentControl no place in the
/// screen reader's tree, so it has a peer of its own, which says the step and its state ("Step 1, done").
/// </summary>
public sealed class StepBadge : ContentControl
{
    protected override AutomationPeer OnCreateAutomationPeer() => new StepBadgePeer(this);

    private sealed class StepBadgePeer(StepBadge badge) : FrameworkElementAutomationPeer(badge)
    {
        protected override string GetClassNameCore() => nameof(StepBadge);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        // Many readers leave out the item status, so the state is part of the name.
        protected override string GetNameCore() => $"{AutomationProperties.GetName((DependencyObject)Owner)}, {AutomationProperties.GetItemStatus((DependencyObject)Owner)}";
    }
}
