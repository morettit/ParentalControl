using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace ParentalControl.UI.WPF;

// An icon drawn with the Segoe MDL2 Assets font. The glyph is a private-use character with
// no meaning when read aloud, so it is hidden from assistive technologies: the text next to
// it carries the meaning.
public sealed class IconText : TextBlock
{
    protected override AutomationPeer OnCreateAutomationPeer()
    {
        return new IconTextAutomationPeer(this);
    }

    private sealed class IconTextAutomationPeer(IconText owner) : TextBlockAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;
    }
}
