using ParentalControl.Management;

namespace ParentalControl.Platform;

public static class DnsCacheFlushers
{
    public static IDnsCacheFlusher ForCurrentOS()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsDnsCacheFlusher(SystemCommandRunner.Instance);
        }
        if (OperatingSystem.IsLinux())
        {
            return new LinuxDnsCacheFlusher(SystemCommandRunner.Instance, File.Exists);
        }
        if (OperatingSystem.IsMacOS())
        {
            return new MacDnsCacheFlusher(SystemCommandRunner.Instance);
        }
        throw new PlatformNotSupportedException("ParentalControl runs on Windows, Linux and macOS.");
    }
}

// Windows keeps the answers it received in the cache of its DNS client.
public sealed class WindowsDnsCacheFlusher(ICommandRunner commands) : IDnsCacheFlusher
{
    public async Task FlushAsync()
    {
        var result = await commands.RunAsync("ipconfig.exe", ["/flushdns"]);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"ipconfig.exe exited with code {result.ExitCode}: {result.StandardError.Trim()}");
        }
    }
}

// systemd-resolved and nscd keep the answers of the filter. A resolver that is not installed is
// skipped, and one that is not running only makes its command fail.
public sealed class LinuxDnsCacheFlusher(ICommandRunner commands, Func<string, bool> fileExists) : IDnsCacheFlusher
{
    public const string Resolvectl = "/usr/bin/resolvectl";
    public const string Nscd = "/usr/sbin/nscd";

    public async Task FlushAsync()
    {
        if (fileExists(Resolvectl))
        {
            await commands.RunAsync(Resolvectl, ["flush-caches"]);
        }
        if (fileExists(Nscd))
        {
            await commands.RunAsync(Nscd, ["--invalidate=hosts"]);
        }
    }
}

// mDNSResponder answers every program of macOS and keeps the answers of the filter.
public sealed class MacDnsCacheFlusher(ICommandRunner commands) : IDnsCacheFlusher
{
    public async Task FlushAsync()
    {
        await commands.RunAsync("/usr/bin/dscacheutil", ["-flushcache"]);
        await commands.RunAsync("/usr/bin/killall", ["-HUP", "mDNSResponder"]);
    }
}