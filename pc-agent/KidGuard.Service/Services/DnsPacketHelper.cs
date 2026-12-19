using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace KidGuard.Service.Services;

public sealed record DnsQueryInfo(string Domain, ushort QueryType, ushort QueryClass, int QuestionEndOffset);

/// <summary>
/// Parses incoming DNS UDP queries and constructs RFC 1035 responses for blocked, SafeSearch, or failed lookups.
/// </summary>
internal static class DnsPacketHelper
{
    public const ushort TypeA = 1;
    public const ushort TypeAaaa = 28;
    public const ushort TypeAny = 255;

    public static bool TryParseQuery(ReadOnlySpan<byte> packet, out DnsQueryInfo queryInfo)
    {
        queryInfo = default!;
        if (packet.Length < 17)
        {
            return false;
        }

        // QR bit must be 0 (standard query) and QDCOUNT >= 1
        if ((packet[2] & 0x80) != 0)
        {
            return false;
        }

        ushort questionCount = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(4, 2));
        if (questionCount == 0)
        {
            return false;
        }

        int offset = 12;
        var domainBuilder = new StringBuilder(64);

        while (offset < packet.Length)
        {
            byte labelLength = packet[offset++];
            if (labelLength == 0)
            {
                break;
            }

            // Reject compression pointers or reserved label types inside initial QNAME
            if ((labelLength & 0xC0) != 0 || offset + labelLength > packet.Length)
            {
                return false;
            }

            if (domainBuilder.Length > 0)
            {
                domainBuilder.Append('.');
            }

            domainBuilder.Append(Encoding.ASCII.GetString(packet.Slice(offset, labelLength)));
            offset += labelLength;
        }

        if (offset + 4 > packet.Length || domainBuilder.Length == 0)
        {
            return false;
        }

        ushort qtype = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(offset, 2));
        ushort qclass = BinaryPrimitives.ReadUInt16BigEndian(packet.Slice(offset + 2, 2));
        offset += 4;

        queryInfo = new DnsQueryInfo(
            domainBuilder.ToString().ToLowerInvariant(),
            qtype,
            qclass,
            offset);

        return true;
    }

    /// <summary>
    /// Builds a DNS response blocking the queried domain: A=0.0.0.0 for A/ANY, AAAA=:: for AAAA, NODATA otherwise.
    /// </summary>
    public static byte[] BuildBlockedResponse(ReadOnlySpan<byte> query, DnsQueryInfo info, uint ttlSeconds = 60)
    {
        int questionLength = info.QuestionEndOffset - 12;
        bool includeA = info.QueryType is TypeA or TypeAny;
        bool includeAaaa = info.QueryType == TypeAaaa;
        int answerLength = includeA ? 16 : (includeAaaa ? 28 : 0);

        byte[] response = new byte[12 + questionLength + answerLength];

        response[0] = query[0];
        response[1] = query[1];
        response[2] = (byte)(0x80 | (query[2] & 0x01));
        response[3] = 0x80;

        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(4, 2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(6, 2), (ushort)(answerLength > 0 ? 1 : 0));
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(8, 2), 0);
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(10, 2), 0);

        query.Slice(12, questionLength).CopyTo(response.AsSpan(12));

        if (answerLength > 0)
        {
            int pos = 12 + questionLength;
            response[pos++] = 0xC0;
            response[pos++] = 0x0C;

            BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(pos, 2), includeA ? TypeA : TypeAaaa);
            pos += 2;
            BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(pos, 2), info.QueryClass);
            pos += 2;
            BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(pos, 4), ttlSeconds);
            pos += 4;

            if (includeA)
            {
                BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(pos, 2), 4);
            }
            else
            {
                BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(pos, 2), 16);
            }
        }

        return response;
    }

    /// <summary>
    /// Builds a DNS response returning the specified IPv4 address for A/ANY queries and NODATA for AAAA/other queries
    /// (used to force IPv4 SafeSearch and YouTube Restricted Mode endpoints).
    /// </summary>
    public static byte[] BuildIpv4OverrideResponse(
        ReadOnlySpan<byte> query,
        DnsQueryInfo info,
        IPAddress ipv4Address,
        uint ttlSeconds = 300)
    {
        if (ipv4Address.AddressFamily != AddressFamily.InterNetwork)
        {
            throw new ArgumentException("Expected an IPv4 address.", nameof(ipv4Address));
        }

        int questionLength = info.QuestionEndOffset - 12;
        bool includeA = info.QueryType is TypeA or TypeAny;
        int answerLength = includeA ? 16 : 0;

        byte[] response = new byte[12 + questionLength + answerLength];

        response[0] = query[0];
        response[1] = query[1];
        response[2] = (byte)(0x80 | (query[2] & 0x01));
        response[3] = 0x80;

        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(4, 2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(6, 2), (ushort)(includeA ? 1 : 0));
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(8, 2), 0);
        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(10, 2), 0);

        query.Slice(12, questionLength).CopyTo(response.AsSpan(12));

        if (includeA)
        {
            int pos = 12 + questionLength;
            response[pos++] = 0xC0;
            response[pos++] = 0x0C;
            BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(pos, 2), TypeA);
            pos += 2;
            BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(pos, 2), info.QueryClass);
            pos += 2;
            BinaryPrimitives.WriteUInt32BigEndian(response.AsSpan(pos, 4), ttlSeconds);
            pos += 4;
            BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(pos, 2), 4);
            pos += 2;
            _ = ipv4Address.TryWriteBytes(response.AsSpan(pos, 4), out _);
        }

        return response;
    }

    /// <summary>
    /// Builds a minimal SERVFAIL response when all upstream DNS servers fail.
    /// </summary>
    public static byte[] BuildServFailResponse(ReadOnlySpan<byte> query, DnsQueryInfo info)
    {
        int questionLength = info.QuestionEndOffset - 12;
        byte[] response = new byte[12 + questionLength];

        response[0] = query[0];
        response[1] = query[1];
        response[2] = (byte)(0x80 | (query[2] & 0x01));
        response[3] = 0x82; // RA=1, RCODE=2 (SERVFAIL)

        BinaryPrimitives.WriteUInt16BigEndian(response.AsSpan(4, 2), 1);
        query.Slice(12, questionLength).CopyTo(response.AsSpan(12));

        return response;
    }

    /// <summary>
    /// Builds a standard RFC 1035 A-record query packet for internal upstream resolution.
    /// </summary>
    public static byte[] BuildARecordQuery(ushort transactionId, string domain)
    {
        string[] labels = domain.Trim().TrimEnd('.').Split('.', StringSplitOptions.RemoveEmptyEntries);
        int qnameLength = labels.Sum(l => 1 + l.Length) + 1;
        byte[] packet = new byte[12 + qnameLength + 4];

        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(0, 2), transactionId);
        packet[2] = 0x01; // RD=1
        packet[3] = 0x00;
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(4, 2), 1);

        int pos = 12;
        foreach (string label in labels)
        {
            byte[] ascii = Encoding.ASCII.GetBytes(label);
            packet[pos++] = (byte)ascii.Length;
            ascii.CopyTo(packet.AsSpan(pos));
            pos += ascii.Length;
        }

        packet[pos++] = 0x00;
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(pos, 2), TypeA);
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(pos + 2, 2), 1); // IN
        return packet;
    }

    /// <summary>
    /// Extracts the first IPv4 A-record IP address from an upstream DNS response packet.
    /// </summary>
    public static bool TryExtractFirstARecord(ReadOnlySpan<byte> response, out IPAddress address)
    {
        address = IPAddress.None;
        if (response.Length < 12)
        {
            return false;
        }

        ushort qdCount = BinaryPrimitives.ReadUInt16BigEndian(response.Slice(4, 2));
        ushort anCount = BinaryPrimitives.ReadUInt16BigEndian(response.Slice(6, 2));
        if (anCount == 0)
        {
            return false;
        }

        int offset = 12;
        for (int q = 0; q < qdCount; q++)
        {
            if (!TrySkipDnsName(response, ref offset) || offset + 4 > response.Length)
            {
                return false;
            }

            offset += 4;
        }

        for (int a = 0; a < anCount; a++)
        {
            if (!TrySkipDnsName(response, ref offset) || offset + 10 > response.Length)
            {
                return false;
            }

            ushort type = BinaryPrimitives.ReadUInt16BigEndian(response.Slice(offset, 2));
            ushort cls = BinaryPrimitives.ReadUInt16BigEndian(response.Slice(offset + 2, 2));
            ushort rdLength = BinaryPrimitives.ReadUInt16BigEndian(response.Slice(offset + 8, 2));
            offset += 10;

            if (offset + rdLength > response.Length)
            {
                return false;
            }

            if (type == TypeA && cls == 1 && rdLength == 4)
            {
                address = new IPAddress(response.Slice(offset, 4));
                return true;
            }

            offset += rdLength;
        }

        return false;
    }

    private static bool TrySkipDnsName(ReadOnlySpan<byte> packet, ref int offset)
    {
        int jumps = 0;
        while (offset < packet.Length && jumps++ < 128)
        {
            byte len = packet[offset];
            if (len == 0)
            {
                offset++;
                return true;
            }

            if ((len & 0xC0) == 0xC0)
            {
                if (offset + 2 > packet.Length)
                {
                    return false;
                }

                offset += 2;
                return true;
            }

            offset += 1 + len;
        }

        return false;
    }
}
