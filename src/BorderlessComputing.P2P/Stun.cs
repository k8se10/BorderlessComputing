// Copyright (c) Borderless Computing contributors
// Licensed under the MIT license. See the LICENSE file in the project root.

using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;

namespace BorderlessComputing.P2P;

/// <summary>Minimal STUN (RFC 5389) Binding client: just enough to learn our public mapping.</summary>
internal static class Stun
{
    public const uint MagicCookie = 0x2112A442;
    private const ushort BindingRequest = 0x0001;
    private const ushort BindingSuccess = 0x0101;
    private const ushort MappedAddress = 0x0001;
    private const ushort XorMappedAddress = 0x0020;
    private const int HeaderSize = 20;

    public static byte[] BuildBindingRequest(out byte[] transactionId)
    {
        transactionId = RandomNumberGenerator.GetBytes(12);
        var message = new byte[HeaderSize];
        BinaryPrimitives.WriteUInt16BigEndian(message, BindingRequest);
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(2), 0);
        BinaryPrimitives.WriteUInt32BigEndian(message.AsSpan(4), MagicCookie);
        transactionId.CopyTo(message, 8);
        return message;
    }

    /// <summary>True if the datagram looks like STUN (first two bits zero and the magic cookie present).</summary>
    public static bool IsStun(ReadOnlySpan<byte> data) =>
        data.Length >= HeaderSize && (data[0] & 0xC0) == 0 && BinaryPrimitives.ReadUInt32BigEndian(data[4..]) == MagicCookie;

    public static bool TryGetTransactionId(ReadOnlySpan<byte> data, out ReadOnlySpan<byte> transactionId)
    {
        transactionId = IsStun(data) ? data.Slice(8, 12) : default;
        return !transactionId.IsEmpty;
    }

    public static bool TryParseBindingResponse(ReadOnlySpan<byte> data, ReadOnlySpan<byte> transactionId, out IPEndPoint? mapped)
    {
        mapped = null;
        if (!IsStun(data) || BinaryPrimitives.ReadUInt16BigEndian(data) != BindingSuccess || !data.Slice(8, 12).SequenceEqual(transactionId))
        {
            return false;
        }

        int length = BinaryPrimitives.ReadUInt16BigEndian(data[2..]);
        if (HeaderSize + length > data.Length)
        {
            return false;
        }

        IPEndPoint? plain = null;
        var attributes = data.Slice(HeaderSize, length);
        while (attributes.Length >= 4)
        {
            ushort type = BinaryPrimitives.ReadUInt16BigEndian(attributes);
            int attrLength = BinaryPrimitives.ReadUInt16BigEndian(attributes[2..]);
            if (4 + attrLength > attributes.Length)
            {
                return false;
            }

            var value = attributes.Slice(4, attrLength);
            if (type == XorMappedAddress && TryReadAddress(value, xor: true, data.Slice(4, 16), out var xored))
            {
                mapped = xored;
                return true;
            }

            if (type == MappedAddress && TryReadAddress(value, xor: false, default, out var direct))
            {
                plain = direct;
            }

            int padded = (attrLength + 3) & ~3;
            attributes = attributes[Math.Min(attributes.Length, 4 + padded)..];
        }

        mapped = plain;
        return mapped != null;
    }

    private static bool TryReadAddress(ReadOnlySpan<byte> value, bool xor, ReadOnlySpan<byte> cookieAndTransaction, out IPEndPoint? endpoint)
    {
        endpoint = null;
        if (value.Length < 8)
        {
            return false;
        }

        byte family = value[1];
        int port = BinaryPrimitives.ReadUInt16BigEndian(value[2..]);
        int addressLength = family switch { 0x01 => 4, 0x02 => 16, _ => 0 };
        if (addressLength == 0 || value.Length < 4 + addressLength)
        {
            return false;
        }

        Span<byte> address = stackalloc byte[addressLength];
        value.Slice(4, addressLength).CopyTo(address);
        if (xor)
        {
            port ^= (int)(MagicCookie >> 16);
            for (int i = 0; i < addressLength; i++)
            {
                address[i] ^= cookieAndTransaction[i];
            }
        }

        endpoint = new IPEndPoint(new IPAddress(address), port);
        return true;
    }

    /// <summary>Builds a Binding success response. Used by tests and by peers answering connectivity checks.</summary>
    internal static byte[] BuildBindingResponse(ReadOnlySpan<byte> transactionId, IPEndPoint mapped)
    {
        byte[] address = mapped.Address.GetAddressBytes();
        int valueLength = 4 + address.Length;
        var message = new byte[HeaderSize + 4 + valueLength];
        BinaryPrimitives.WriteUInt16BigEndian(message, BindingSuccess);
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(2), (ushort)(4 + valueLength));
        BinaryPrimitives.WriteUInt32BigEndian(message.AsSpan(4), MagicCookie);
        transactionId.CopyTo(message.AsSpan(8));
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(HeaderSize), XorMappedAddress);
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(HeaderSize + 2), (ushort)valueLength);
        message[HeaderSize + 5] = address.Length == 4 ? (byte)1 : (byte)2;
        BinaryPrimitives.WriteUInt16BigEndian(message.AsSpan(HeaderSize + 6), (ushort)(mapped.Port ^ (int)(MagicCookie >> 16)));
        ReadOnlySpan<byte> mask = message.AsSpan(4, 16);
        for (int i = 0; i < address.Length; i++)
        {
            message[HeaderSize + 8 + i] = (byte)(address[i] ^ mask[i]);
        }

        return message;
    }
}
