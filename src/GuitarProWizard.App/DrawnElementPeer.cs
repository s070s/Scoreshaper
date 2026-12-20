using System.Windows;
using System.Windows.Automation.Peers;

namespace GuitarProWizard.App;

/// <summary>
/// The screen reader's view of a control the app draws itself (a FrameworkElement with its own OnRender). WPF gives such an element no automation peer,
/// so without this its AutomationProperties name, help text and item status never reach a screen reader or UI Automation. It shows the element under its
/// own class name, with the control type the owner chooses.
/// </summary>
internal sealed class DrawnElementPeer(FrameworkElement owner, AutomationControlType controlType) : FrameworkElementAutomationPeer(owner)
{
    protected override string GetClassNameCore() => Owner.GetType().Name;

    protected override AutomationControlType GetAutomationControlTypeCore() => controlType;
}
