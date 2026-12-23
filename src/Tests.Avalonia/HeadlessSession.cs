using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using ParentalControl.UI.Avalonia;

namespace ParentalControl.Tests.Avalonia;

// Avalonia runs on a thread of its own, as Avalonia.Headless.XUnit would do with xUnit v3: every
// test that touches a control runs there, with a new application, through RunAsync.
internal static class HeadlessSession
{
    private static readonly Lazy<HeadlessUnitTestSession> Session =
        new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessSession)));

    public static Task RunAsync(Action test)
    {
        return Session.Value.Dispatch(test, CancellationToken.None);
    }

    public static Task<T> RunAsync<T>(Func<T> test)
    {
        return Session.Value.Dispatch(test, CancellationToken.None);
    }

    // An asynchronous test keeps the dispatcher running until it ends.
    public static Task RunAsync(Func<Task> test)
    {
        return Session.Value.Dispatch(
            async () =>
            {
                await test();
                return true;
            },
            CancellationToken.None);
    }

    // The interface with Skia, as the screenshots of the documentation draw it.
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>()
            .UseSkia()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" });
    }
}
