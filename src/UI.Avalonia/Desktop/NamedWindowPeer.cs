using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace ParentalControl.UI.Avalonia.Desktop;

// Avalonia names every window after its title. A dialog whose title bar names the application is
// announced by its own name instead, the question it asks, as in WPF.
internal sealed class NamedWindowPeer(Window owner) : WindowAutomationPeer(owner)
{
    protected override string? GetNameCore()
    {
        return AutomationProperties.GetName(Owner) is { Length: > 0 } name ? name : base.GetNameCore();
    }
}
