using System.Buffers.Binary;
using System.Text;

namespace ParentalControl.Tracking;

public readonly record struct DnsQuestion(string Name, ushort Type, int EndOffset);

public static class DnsMessage
{
    public const int HeaderLength = 12;
    public const ushort TypeA = 1;
    public const ushort TypeAaaa = 28;
    private const uint BlockedAnswerTtlSeconds = 60;
    private const byte ResponseFlag = 0x80;
    private const byte OpcodeAndRecursionDesiredMask = 0x79;
    private const byte RecursionAvailableFlag = 0x80;
    private const byte NoError = 0x00;
    private const byte ServerFailure = 0x02;
    private const byte NameError = 0x03;

    public static bool IsQuery(ReadOnlySpan<byte> packet)
    {
        return packet.Length >= HeaderLength && (packet[2] & ResponseFlag) == 0;
    }

    public static bool TryReadQuestion(ReadOnlySpan<byte> packet, out DnsQuestion question)
    {
        question = default;
        if (!IsQuery(packet) || BinaryPrimitives.ReadUInt16BigEndian(packet[4..]) != 1)
        {
            return false;
        }

        var name = new StringBuilder();
        var offset = HeaderLength;
        while (true)
        {
            if (offset >= packet.Length)
            {
                return false;
            }

            var length = packet[offset++];
            if (length == 0)
            {
                break;
            }
            if ((length & 0xc0) != 0 || offset + length > packet.Length)
            {
                return false;
            }

            if (name.Length > 0)
            {
                name.Append('.');
            }
            foreach (var value in packet.Slice(offset, length))
            {
                // Labels are raw bytes: keep printable ASCII only so that the recorded name
                // cannot carry control characters or fake label separators.
                name.Append(value is >= 0x21 and <= 0x7e and not 0x2e
                    ? char.ToLowerInvariant((char)value)
                    : '?');
            }
            offset += length;
        }

        if (offset + 4 > packet.Length)
        {
            return false;
        }

        question = new DnsQuestion(
            name.ToString(),
            BinaryPrimitives.ReadUInt16BigEndian(packet[offset..]),
            offset + 4);
        return true;
    }

    public static string? TryReadDnsName(ReadOnlySpan<byte> packet)
    {
        return TryReadQuestion(packet, out var question) && question.Name.Length > 0
            ? question.Name
            : null;
    }

    public static bool IsValidDnsResponse(
        ReadOnlySpan<byte> request,
        ReadOnlySpan<byte> response)
    {
        if (request.Length < HeaderLength || response.Length < HeaderLength)
        {
            return false;
        }

        if (request[0] != response[0] ||
            request[1] != response[1] ||
            (response[2] & ResponseFlag) == 0)
        {
            return false;
        }

        var requestQuestionEnd = GetQuestionEnd(request);
        var responseQuestionEnd = GetQuestionEnd(response);
        if (requestQuestionEnd is null ||
            responseQuestionEnd is null ||
            requestQuestionEnd.Value != responseQuestionEnd.Value)
        {
            return false;
        }

        return request[HeaderLength..requestQuestionEnd.Value]
            .SequenceEqual(response[HeaderLength..responseQuestionEnd.Value]);
    }

    public static byte[] BuildFailureDnsResponse(ReadOnlySpan<byte> request)
    {
        return BuildErrorResponse(request, ServerFailure);
    }

    // Answers that the name does not exist (NXDOMAIN).
    public static byte[] BuildNameErrorDnsResponse(ReadOnlySpan<byte> request)
    {
        return BuildErrorResponse(request, NameError);
    }

    private static byte[] BuildErrorResponse(ReadOnlySpan<byte> request, byte responseCode)
    {
        if (request.Length < HeaderLength)
        {
            return [];
        }

        var questionEnd = GetQuestionEnd(request);
        var length = questionEnd ?? HeaderLength;
        var response = new byte[length];
        request[..length].CopyTo(response);
        WriteResponseHeader(
            response,
            request,
            responseCode,
            questionCount: questionEnd is null ? (ushort)0 : (ushort)1,
            answerCount: 0);
        return response;
    }

    // Answers A queries with 0.0.0.0, AAAA queries with :: and any other type with an empty
    // NOERROR answer. Additional records of the query (for example the EDNS OPT record) are
    // not echoed back, so the answer always follows the question section.
    public static byte[] BuildBlockedDnsResponse(ReadOnlySpan<byte> request)
    {
        var questionEnd = GetQuestionEnd(request);
        if (questionEnd is null)
        {
            return BuildFailureDnsResponse(request);
        }

        var end = questionEnd.Value;
        var type = BinaryPrimitives.ReadUInt16BigEndian(request[(end - 4)..]);
        var addressLength = type switch
        {
            TypeA => 4,
            TypeAaaa => 16,
            _ => 0
        };
        var answerLength = addressLength == 0 ? 0 : 12 + addressLength;

        var response = new byte[end + answerLength];
        request[..end].CopyTo(response);
        WriteResponseHeader(
            response,
            request,
            NoError,
            questionCount: 1,
            answerCount: addressLength == 0 ? (ushort)0 : (ushort)1);

        if (addressLength > 0)
        {
            var answer = response.AsSpan(end);
            answer[0] = 0xc0;
            answer[1] = HeaderLength;
            BinaryPrimitives.WriteUInt16BigEndian(answer[2..], type);
            BinaryPrimitives.WriteUInt16BigEndian(answer[4..], 1);
            BinaryPrimitives.WriteUInt32BigEndian(answer[6..], BlockedAnswerTtlSeconds);
            BinaryPrimitives.WriteUInt16BigEndian(answer[10..], (ushort)addressLength);
        }
        return response;
    }

    private static void WriteResponseHeader(
        Span<byte> response,
        ReadOnlySpan<byte> request,
        byte responseCode,
        ushort questionCount,
        ushort answerCount)
    {
        response[2] = (byte)(ResponseFlag | (request[2] & OpcodeAndRecursionDesiredMask));
        response[3] = (byte)(RecursionAvailableFlag | responseCode);
        BinaryPrimitives.WriteUInt16BigEndian(response[4..], questionCount);
        BinaryPrimitives.WriteUInt16BigEndian(response[6..], answerCount);
        BinaryPrimitives.WriteUInt16BigEndian(response[8..], 0);
        BinaryPrimitives.WriteUInt16BigEndian(response[10..], 0);
    }

    private static int? GetQuestionEnd(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < HeaderLength)
        {
            return null;
        }

        var offset = HeaderLength;
        while (offset < packet.Length)
        {
            var length = packet[offset++];
            if (length == 0)
            {
                return offset + 4 <= packet.Length ? offset + 4 : null;
            }
            if ((length & 0xc0) != 0 || offset + length > packet.Length)
            {
                return null;
            }
            offset += length;
        }
        return null;
    }
}
