using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace GuitarProWizard.App;

/// <summary>
/// An icon: one glyph of the icon font. It is drawn like a TextBlock, but it is left out of the screen reader's list, because the
/// glyph is a private-use character with no spoken form; the control that holds it has its own name (AutomationProperties.Name).
/// </summary>
public sealed class IconText : TextBlock
{
    protected override AutomationPeer OnCreateAutomationPeer() => new IconTextPeer(this);

    private sealed class IconTextPeer(IconText owner) : TextBlockAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;
    }
}
