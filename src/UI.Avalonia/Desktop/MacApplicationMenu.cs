using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using ParentalControl.UI.Localization;

namespace ParentalControl.UI.Avalonia.Desktop;

// macOS: the items of the application menu in the language of the interface. Avalonia writes its
// own in English, so Program leaves them out and they are made again here, with the shortcuts of
// the system. Services needs a menu of the system that Avalonia does not let an application build.
[SupportedOSPlatform("macos")]
internal sealed class MacApplicationMenu
{
    private const string ObjectiveC = "/usr/lib/libobjc.A.dylib";

    private readonly NativeMenuItem _hide = new() { Gesture = new KeyGesture(Key.H, KeyModifiers.Meta) };
    private readonly NativeMenuItem _hideOthers = new() { Gesture = new KeyGesture(Key.H, KeyModifiers.Meta | KeyModifiers.Alt) };
    private readonly NativeMenuItem _showAll = new();
    private readonly NativeMenuItem _quit = new() { Gesture = new KeyGesture(Key.Q, KeyModifiers.Meta) };

    public MacApplicationMenu(Application application)
    {
        var menu = NativeMenu.GetMenu(application) ?? new NativeMenu();
        menu.Add(_hide);
        menu.Add(_hideOthers);
        menu.Add(_showAll);
        menu.Add(new NativeMenuItemSeparator());
        menu.Add(_quit);
        NativeMenu.SetMenu(application, menu);

        _hide.Click += (_, _) => SendToApplication("hide:");
        _hideOthers.Click += (_, _) => SendToApplication("hideOtherApplications:");
        _showAll.Click += (_, _) => SendToApplication("unhideAllApplications:");
        _quit.Click += (_, _) => (application.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.TryShutdown();
        UpdateTexts();
    }

    // Called whenever the language changes.
    public void UpdateTexts()
    {
        var name = UiStrings.Get("AppTitle");
        _hide.Header = string.Format(CultureInfo.CurrentCulture, UiStrings.Get("MenuHideApp"), name);
        _hideOthers.Header = UiStrings.Get("MenuHideOthers");
        _showAll.Header = UiStrings.Get("MenuShowAll");
        _quit.Header = string.Format(CultureInfo.CurrentCulture, UiStrings.Get("MenuQuitApp"), name);
    }

    // [NSApp selector:nil], the action of the items of the system.
    private static void SendToApplication(string selector)
    {
        var application = Send(GetClass("NSApplication"), RegisterSelector("sharedApplication"));
        Send(application, RegisterSelector(selector), IntPtr.Zero);
    }

    [DllImport(ObjectiveC, EntryPoint = "objc_getClass")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern IntPtr GetClass([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjectiveC, EntryPoint = "sel_registerName")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern IntPtr RegisterSelector([MarshalAs(UnmanagedType.LPUTF8Str)] string name);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern IntPtr Send(IntPtr receiver, IntPtr selector);

    [DllImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern void Send(IntPtr receiver, IntPtr selector, IntPtr argument);
}
