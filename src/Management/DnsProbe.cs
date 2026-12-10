using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using ParentalControl.Tracking;

namespace ParentalControl.Management;

public interface IDnsProbe
{
    Task<bool> IsRespondingAsync(
        IPEndPoint endpoint,
        CancellationToken cancellationToken = default);
}

// Checks that the local DNS filter answers. The probe asks for a name under the reserved
// .invalid domain, which never exists, so it reveals nothing about the user's browsing.
public sealed class DnsProbe(TimeSpan? timeout = null) : IDnsProbe
{
    public const string ProbeName = "probe.parentalcontrol.invalid";

    // Longer than the proxy's upstream timeout: even with an unreachable upstream the proxy
    // still answers (with SERVFAIL), which proves that it is running.
    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(6);

    public async Task<bool> IsRespondingAsync(
        IPEndPoint endpoint,
        CancellationToken cancellationToken = default)
    {
        var query = BuildQuery((ushort)RandomNumberGenerator.GetInt32(1, ushort.MaxValue + 1));
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(_timeout);
        using var client = new UdpClient(endpoint.AddressFamily);
        try
        {
            client.Connect(endpoint);
            await client.SendAsync(query, timeoutSource.Token);
            while (true)
            {
                var answer = await client.ReceiveAsync(timeoutSource.Token);
                if (DnsMessage.IsValidDnsResponse(query, answer.Buffer))
                {
                    return true;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false;
        }
        catch (SocketException)
        {
            // Nothing listens on the port: Windows reports the ICMP "port unreachable".
            return false;
        }
    }

    public static byte[] BuildQuery(ushort transactionId)
    {
        var query = new List<byte>
        {
            (byte)(transactionId >> 8),
            (byte)transactionId,
            0x01, // Recursion desired.
            0x00,
            0x00, 0x01, // One question.
            0x00, 0x00,
            0x00, 0x00,
            0x00, 0x00
        };
        foreach (var label in ProbeName.Split('.'))
        {
            query.Add((byte)label.Length);
            query.AddRange(Encoding.ASCII.GetBytes(label));
        }
        query.Add(0);

        var typeAndClass = new byte[4];
        BinaryPrimitives.WriteUInt16BigEndian(typeAndClass, DnsMessage.TypeA);
        BinaryPrimitives.WriteUInt16BigEndian(typeAndClass.AsSpan(2), 1);
        query.AddRange(typeAndClass);
        return query.ToArray();
    }
}
