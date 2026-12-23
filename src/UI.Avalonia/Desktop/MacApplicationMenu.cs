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
internal sealed partial class MacApplicationMenu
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
        var application = Send(WithName("NSApplication", GetClass), WithName("sharedApplication", RegisterSelector));
        Send(application, WithName(selector, RegisterSelector), IntPtr.Zero);
    }

    // The runtime of Objective-C reads names as UTF-8 strings, alive only for the call.
    private static IntPtr WithName(string name, Func<IntPtr, IntPtr> call)
    {
        var text = Marshal.StringToCoTaskMemUTF8(name);
        try
        {
            return call(text);
        }
        finally
        {
            Marshal.FreeCoTaskMem(text);
        }
    }

    [LibraryImport(ObjectiveC, EntryPoint = "objc_getClass")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial IntPtr GetClass(IntPtr name);

    [LibraryImport(ObjectiveC, EntryPoint = "sel_registerName")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial IntPtr RegisterSelector(IntPtr name);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial IntPtr Send(IntPtr receiver, IntPtr selector);

    [LibraryImport(ObjectiveC, EntryPoint = "objc_msgSend")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial void Send(IntPtr receiver, IntPtr selector, IntPtr argument);
}
