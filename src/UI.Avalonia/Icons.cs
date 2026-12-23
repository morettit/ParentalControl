using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Data.Converters;
using Avalonia.Media;

namespace ParentalControl.UI.Avalonia;

// An icon drawn as lines on a grid of 24 by 24, scaled to its size, in the colour of the text around
// it. The glyphs of Segoe MDL2 Assets that the WPF interface uses exist only on Windows. Like
// IconText of WPF, the icon is hidden from assistive technologies: the text next to it carries the
// meaning.
public sealed class LineIcon : Control
{
    public static readonly StyledProperty<Geometry?> DataProperty =
        AvaloniaProperty.Register<LineIcon, Geometry?>(nameof(Data));

    public static readonly StyledProperty<IBrush?> ForegroundProperty =
        TextElement.ForegroundProperty.AddOwner<LineIcon>();

    static LineIcon()
    {
        AffectsRender<LineIcon>(DataProperty, ForegroundProperty);
    }

    public Geometry? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    public IBrush? Foreground
    {
        get => GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Data is null || Foreground is null)
        {
            return;
        }
        var scale = Math.Min(Bounds.Width, Bounds.Height) / 24;
        var pen = new Pen(Foreground, 1.8, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
        {
            context.DrawGeometry(null, pen, Data);
        }
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new HiddenPeer(this);

    private sealed class HiddenPeer(Control owner) : ControlAutomationPeer(owner)
    {
        protected override bool IsControlElementCore() => false;

        protected override bool IsContentElementCore() => false;
    }
}

// The shapes of the icons, one for each Segoe glyph of the WPF interface.
public static class Icons
{
    public static Geometry Overview { get; } = Parse("M3,10.5 L12,3 L21,10.5 V20 A1,1 0 0 1 20,21 H15 V15 H9 V21 H4 A1,1 0 0 1 3,20 Z");

    public static Geometry Shield { get; } = Parse("M12,3 L5,6 V11 C5,15.5 8,19.3 12,21 C16,19.3 19,15.5 19,11 V6 Z");

    // Two people, one in front of the other.
    public static Geometry Users { get; } = Parse(
        "M12.5,8 A3.5,3.5 0 1 1 5.5,8 A3.5,3.5 0 1 1 12.5,8 Z M3,20 V19 A5,5 0 0 1 8,14 H10 A5,5 0 0 1 15,19 V20 " +
        "M15.5,5.1 A3,3 0 0 1 15.5,10.9 M17,14 A5,5 0 0 1 21,19 V20");

    public static Geometry History { get; } = Parse("M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 Z M12,7 V12 L15,15");

    public static Geometry Settings { get; } = Parse(
        "M10.16,4.63 L10.52,2.11 L13.48,2.11 L13.84,4.63 L15.91,5.49 L17.95,3.96 L20.04,6.05 L18.51,8.09 " +
        "L19.37,10.16 L21.89,10.52 L21.89,13.48 L19.37,13.84 L18.51,15.91 L20.04,17.95 L17.95,20.04 " +
        "L15.91,18.51 L13.84,19.37 L13.48,21.89 L10.52,21.89 L10.16,19.37 L8.09,18.51 L6.05,20.04 " +
        "L3.96,17.95 L5.49,15.91 L4.63,13.84 L2.11,13.48 L2.11,10.52 L4.63,10.16 L5.49,8.09 L3.96,6.05 " +
        "L6.05,3.96 L8.09,5.49 Z M15,12 A3,3 0 1 1 9,12 A3,3 0 1 1 15,12 Z");

    public static Geometry Info { get; } = Parse("M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 Z M12,11 V16.5 M12,7.6 V7.7");

    public static Geometry Check { get; } = Parse("M4.5,12.5 L9.5,17.5 L19.5,7");

    public static Geometry Warning { get; } = Parse("M12,3 L2,20.5 H22 Z M12,9.5 V14 M12,17.2 V17.3");

    public static Geometry Error { get; } = Parse("M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 Z M9,9 L15,15 M15,9 L9,15");

    public static Geometry Sync { get; } = Parse(
        "M19.5,12 A7.5,7.5 0 0 1 6.2,16.8 M4.5,12 A7.5,7.5 0 0 1 17.8,7.2 M18,3.5 V7.5 H14 M6,20.5 V16.5 H10");

    public static Geometry Close { get; } = Parse("M6.5,6.5 L17.5,17.5 M17.5,6.5 L6.5,17.5");

    public static Geometry ChevronDown { get; } = Parse("M6,9 L12,15 L18,9");

    public static Geometry ChevronUp { get; } = Parse("M6,15 L12,9 L18,15");

    public static Geometry Lock { get; } = Parse("M6,11 H18 V21 H6 Z M8.5,11 V8 A3.5,3.5 0 0 1 15.5,8 V11");

    public static Geometry Edit { get; } = Parse("M4,20 H8 L19,9 L15,5 L4,16 Z M13.5,6.5 L17.5,10.5");

    public static Geometry Globe { get; } = Parse(
        "M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 Z M3,12 H21 " +
        "M12,3 C14.5,5.5 15.8,8.5 15.8,12 C15.8,15.5 14.5,18.5 12,21 C9.5,18.5 8.2,15.5 8.2,12 C8.2,8.5 9.5,5.5 12,3 Z");

    // The glyph that the view model chooses for the state of the protection.
    public static Geometry ForGlyph(string? glyph)
    {
        return glyph switch
        {
            "\uEA18" => Shield,
            "\uE7BA" => Warning,
            "\uE946" => Info,
            "\uE73E" => Check,
            "\uEA39" => Error,
            _ => Sync
        };
    }

    // The message bar shows a different icon for each kind of message, not only a colour.
    public static Geometry ForStatus(StatusKind kind)
    {
        return kind switch
        {
            StatusKind.Success => Check,
            StatusKind.Warning => Warning,
            StatusKind.Error => Error,
            _ => Info
        };
    }

    private static StreamGeometry Parse(string data) => StreamGeometry.Parse(data);
}

public static class IconConverters
{
    public static IValueConverter FromGlyph { get; } =
        new FuncValueConverter<string?, Geometry>(Icons.ForGlyph);

    public static IValueConverter FromStatus { get; } =
        new FuncValueConverter<StatusKind, Geometry>(Icons.ForStatus);

    // Applied or still waiting for the accounts to sign in: a different icon, not only a colour.
    public static IValueConverter FromBrowserLock { get; } =
        new FuncValueConverter<bool, Geometry>(applied => applied ? Icons.Check : Icons.Info);
}

// The kind of a state or message as a class of the element that shows it, as the DataTriggers of
// WPF did.
public static class StatusKinds
{
    public static IValueConverter IsSuccess { get; } = Is(StatusKind.Success);

    public static IValueConverter IsWarning { get; } = Is(StatusKind.Warning);

    public static IValueConverter IsError { get; } = Is(StatusKind.Error);

    private static FuncValueConverter<StatusKind, bool> Is(StatusKind kind) => new(value => value == kind);
}

// Shows the page whose index is the parameter: each page of the window is present, only one visible.
public static class Pages
{
    public static IValueConverter Is { get; } = new FuncValueConverter<int, string?, bool>(
        (selected, page) => int.TryParse(page, System.Globalization.NumberStyles.Integer,
            System.Globalization.CultureInfo.InvariantCulture, out var index) && index == selected);
}
