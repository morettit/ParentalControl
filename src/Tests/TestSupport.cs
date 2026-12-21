using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ParentalControl.Platform;

namespace ParentalControl.Tests;

internal static class TestDns
{
    public const ushort TypeA = 1;
    public const ushort TypeAaaa = 28;
    public const ushort TypeHttps = 65;

    public static byte[] BuildQuery(
        ushort transactionId,
        string domain,
        ushort type = TypeA,
        bool withEdns = false)
    {
        var packet = new List<byte>
        {
            (byte)(transactionId >> 8),
            (byte)transactionId,
            0x01,
            0x00,
            0x00,
            0x01,
            0x00,
            0x00,
            0x00,
            0x00,
            0x00,
            withEdns ? (byte)1 : (byte)0
        };
        foreach (var label in domain.Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            packet.Add((byte)label.Length);
            packet.AddRange(Encoding.ASCII.GetBytes(label));
        }
        packet.Add(0);
        packet.AddRange([(byte)(type >> 8), (byte)type, 0x00, 0x01]);

        if (withEdns)
        {
            // OPT pseudo-record: root owner, TYPE 41, 1232-byte UDP payload, no options.
            packet.AddRange([0x00, 0x00, 0x29, 0x04, 0xd0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]);
        }
        return packet.ToArray();
    }

    // Builds the kind of answer a real resolver returns: the query with QR/RA set and one
    // A record pointing to a documentation address (192.0.2.1).
    public static byte[] BuildUpstreamAnswer(ReadOnlySpan<byte> query)
    {
        var questionEnd = QuestionEnd(query);
        var answer = new byte[questionEnd + 16];
        query[..questionEnd].CopyTo(answer);
        answer[2] = (byte)(0x80 | query[2]);
        answer[3] = 0x80;
        BinaryPrimitives.WriteUInt16BigEndian(answer.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt16BigEndian(answer.AsSpan(10), 0);
        var record = answer.AsSpan(questionEnd);
        record[0] = 0xc0;
        record[1] = 0x0c;
        BinaryPrimitives.WriteUInt16BigEndian(record[2..], TypeA);
        BinaryPrimitives.WriteUInt16BigEndian(record[4..], 1);
        BinaryPrimitives.WriteUInt32BigEndian(record[6..], 300);
        BinaryPrimitives.WriteUInt16BigEndian(record[10..], 4);
        record[12] = 192;
        record[13] = 0;
        record[14] = 2;
        record[15] = 1;
        return answer;
    }

    public static ushort ReadUInt16(byte[] packet, int offset)
    {
        return BinaryPrimitives.ReadUInt16BigEndian(packet.AsSpan(offset));
    }

    public static int ResponseCode(byte[] packet)
    {
        return packet[3] & 0x0f;
    }

    public static int QuestionEnd(ReadOnlySpan<byte> packet)
    {
        var offset = 12;
        while (packet[offset] != 0)
        {
            offset += packet[offset] + 1;
        }
        return offset + 5;
    }

    public static async Task<byte[]> QueryUdpAsync(
        IPEndPoint server,
        byte[] query,
        TimeSpan timeout)
    {
        using var client = new UdpClient(server.AddressFamily);
        await client.SendAsync(query, server);
        return await ReceiveUdpAsync(client, timeout);
    }

    public static async Task<byte[]> ReceiveUdpAsync(UdpClient client, TimeSpan timeout)
    {
        using var cancellation = new CancellationTokenSource(timeout);
        var result = await client.ReceiveAsync(cancellation.Token);
        return result.Buffer;
    }

    public static async Task<byte[]> QueryTcpAsync(
        IPEndPoint server,
        byte[] query,
        TimeSpan timeout)
    {
        using var cancellation = new CancellationTokenSource(timeout);
        using var client = new TcpClient(server.AddressFamily);
        await client.ConnectAsync(server, cancellation.Token);
        await using var stream = client.GetStream();
        var framed = new byte[query.Length + 2];
        BinaryPrimitives.WriteUInt16BigEndian(framed, (ushort)query.Length);
        query.CopyTo(framed, 2);
        await stream.WriteAsync(framed, cancellation.Token);

        var length = new byte[2];
        await stream.ReadExactlyAsync(length, cancellation.Token);
        var response = new byte[BinaryPrimitives.ReadUInt16BigEndian(length)];
        await stream.ReadExactlyAsync(response, cancellation.Token);
        return response;
    }
}

internal static class TestNetwork
{
    public static int FindClosedTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public static int FindClosedUdpPort()
    {
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.LocalEndPoint!).Port;
    }

    // A UDP socket and a listening TCP socket on one loopback port chosen by the system. TCP takes
    // the number given to UDP, which another program may already hold for TCP, so a few numbers
    // are tried.
    public static (Socket Udp, Socket Tcp) BindUdpAndTcp()
    {
        SocketException? lastError = null;
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var udp = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            var tcp = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                udp.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                tcp.Bind(new IPEndPoint(IPAddress.Loopback, ((IPEndPoint)udp.LocalEndPoint!).Port));
                tcp.Listen(8);
                return (udp, tcp);
            }
            catch (SocketException exception)
            {
                udp.Dispose();
                tcp.Dispose();
                lastError = exception;
            }
        }
        throw new InvalidOperationException("No loopback port was free for both UDP and TCP.", lastError);
    }

    // Answers exactly one HTTP request with a 200 response and the given body, once release (if
    // any) has completed, and returns the request.
    public static Task<string> ServeHttpOnceAsync(TcpListener listener, string content, Task? release = null)
    {
        return ServeHttpOnceAsync(listener, Encoding.UTF8.GetBytes(content), "", release);
    }

    // extraHeaders are complete header lines, each ending with \r\n.
    public static async Task<string> ServeHttpOnceAsync(
        TcpListener listener,
        byte[] body,
        string extraHeaders,
        Task? release = null)
    {
        using var client = await listener.AcceptTcpClientAsync();
        await using var stream = client.GetStream();
        var buffer = new byte[4096];
        var requestLength = 0;
        while (requestLength < buffer.Length)
        {
            var read = await stream.ReadAsync(
                buffer.AsMemory(requestLength, buffer.Length - requestLength));
            if (read == 0)
            {
                break;
            }
            requestLength += read;
            if (Encoding.ASCII.GetString(buffer, 0, requestLength)
                .Contains("\r\n\r\n", StringComparison.Ordinal))
            {
                break;
            }
        }

        if (release is not null)
        {
            await release;
        }
        var headers = Encoding.ASCII.GetBytes(
            "HTTP/1.1 200 OK\r\n" +
            "Content-Type: text/plain\r\n" +
            extraHeaders +
            $"Content-Length: {body.Length}\r\n" +
            "Connection: close\r\n\r\n");
        await stream.WriteAsync(headers);
        await stream.WriteAsync(body);
        return Encoding.ASCII.GetString(buffer, 0, requestLength);
    }
}

internal sealed class TemporaryDirectory : IDisposable
{
    public TemporaryDirectory()
    {
        Path = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "ParentalControl.Tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public string Combine(string relativePath)
    {
        return System.IO.Path.Combine(Path, relativePath);
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // SQLite may release its file handles shortly after disposal.
        }
        catch (UnauthorizedAccessException)
        {
            // Same as above for read-only WAL side files.
        }
    }
}

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ConsoleCollection
{
    // Tests that redirect the process-wide Console run alone to avoid interleaved output.
    public const string Name = "Console";
}

// What CLI commands print, for the tests of ConsoleCollection.
internal static class TestConsole
{
    public static async Task<(int[] ExitCodes, string Output, string Error)> CaptureAsync(
        Func<Task<int[]>> action)
    {
        var originalOutput = Console.Out;
        var originalError = Console.Error;
        await using var output = new StringWriter();
        await using var error = new StringWriter();
        Console.SetOut(output);
        Console.SetError(error);
        try
        {
            var exitCodes = await action();
            return (exitCodes, output.ToString(), error.ToString());
        }
        finally
        {
            Console.SetOut(originalOutput);
            Console.SetError(originalError);
        }
    }
}

internal static class TestHosts
{
    // A hosts blocker that never touches the hosts file or the DNS cache of the computer: the
    // file is a temporary one that does not exist, and clearing the cache does nothing.
    public static HostsBlocker CreateBlocker()
    {
        return new HostsBlocker(NullLogger<HostsBlocker>.Instance)
        {
            HostsPath = Path.Combine(Path.GetTempPath(), "ParentalControl.Tests", Guid.NewGuid().ToString("N"), "hosts"),
            FlushDnsCache = () => Task.CompletedTask
        };
    }
}

// Runs only on the given operating systems; elsewhere the test is reported as skipped.
public sealed class OSFactAttribute : FactAttribute
{
    public OSFactAttribute(params string[] platforms)
    {
        if (!platforms.Any(OperatingSystem.IsOSPlatform))
        {
            Skip = $"Runs only on {string.Join(" and ", platforms)}.";
        }
    }
}

// Skipped when the test runs as root on Linux or macOS: root ignores the permissions that the test
// takes away.
public sealed class UnprivilegedFactAttribute : FactAttribute
{
    public UnprivilegedFactAttribute()
    {
        if (!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess)
        {
            Skip = "Root ignores file permissions.";
        }
    }
}

// A file this user cannot replace until disposed. Windows protects the file itself; on Linux and
// macOS replacing a file depends on the rights on its folder, as for /etc/parentalcontrol.
internal sealed class ReadOnlyFile : IDisposable
{
    private readonly string _path;
    private readonly UnixFileMode _folderMode;

    public ReadOnlyFile(string path)
    {
        _path = path;
        File.SetAttributes(path, FileAttributes.ReadOnly);
        if (!OperatingSystem.IsWindows())
        {
            var folder = Path.GetDirectoryName(path)!;
            _folderMode = File.GetUnixFileMode(folder);
            File.SetUnixFileMode(
                folder,
                _folderMode & ~(UnixFileMode.UserWrite | UnixFileMode.GroupWrite | UnixFileMode.OtherWrite));
        }
    }

    public void Dispose()
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path.GetDirectoryName(_path)!, _folderMode);
        }
        File.SetAttributes(_path, FileAttributes.Normal);
    }
}

// Clearing the DNS cache as the test decides, never the cache of the computer.
internal sealed class TestDnsCache(Func<Task> flush) : IDnsCacheFlusher
{
    public Task FlushAsync()
    {
        return flush();
    }
}

// The signed-in users, as the system would list them; a failure makes the list unreadable.
internal sealed class FakeSessions(params UserSession[] signedIn) : IUserSessionSource
{
    private volatile UserSession[] _sessions = signedIn;

    public Exception? Failure { get; set; }

    public void Set(params UserSession[] sessions)
    {
        _sessions = sessions;
    }

    public IReadOnlyList<UserSession> GetSessions()
    {
        return Failure is { } failure ? throw failure : _sessions;
    }
}

internal static class TestOptionsMonitor
{
    public static TestOptionsMonitor<T> Create<T>(T value)
    {
        return new TestOptionsMonitor<T>(value);
    }
}

// Lets a test publish new settings exactly like a saved appsettings.json would.
internal sealed class TestOptionsMonitor<T>(T value) : IOptionsMonitor<T>
{
    private readonly List<Action<T, string?>> _listeners = [];

    public T CurrentValue { get; private set; } = value;

    public T Value => CurrentValue;

    public T Get(string? name)
    {
        return CurrentValue;
    }

    public IDisposable OnChange(Action<T, string?> listener)
    {
        lock (_listeners)
        {
            _listeners.Add(listener);
        }
        return new Subscription(() =>
        {
            lock (_listeners)
            {
                _listeners.Remove(listener);
            }
        });
    }

    public void Set(T value)
    {
        CurrentValue = value;
        Action<T, string?>[] listeners;
        lock (_listeners)
        {
            listeners = _listeners.ToArray();
        }
        foreach (var listener in listeners)
        {
            listener(value, Options.DefaultName);
        }
    }

    private sealed class Subscription(Action dispose) : IDisposable
    {
        public void Dispose()
        {
            dispose();
        }
    }
}
