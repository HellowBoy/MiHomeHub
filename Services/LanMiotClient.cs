// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeHub.Services;

/// <summary>
/// 局域网 MIoT / miIO 直连控制客户端（UDP 54321）。
/// 复用标准 miIO AES-128-CBC 握手协议，失败/超时返回 null 或 false，便于无感回退云端控制。
/// </summary>
public static class LanMiotClient
{
    private const int Port = 54321;
    private const int HeaderLength = 16;
    private const int ChecksumLength = 16;
    private const int PacketHeaderLength = HeaderLength + ChecksumLength;

    /// <summary>探测局域网设备是否可达，返回往返耗时（毫秒）；不可达返回 null。</summary>
    public static async Task<int?> ProbeAsync(string ip, string tokenHex, TimeSpan timeout,
        CancellationToken ct = default)
    {
        if (!TryValidate(ip, tokenHex, out var address, out _)) return null;

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            var sw = Stopwatch.StartNew();
            using var udp = new UdpClient(address.AddressFamily);
            udp.Connect(new IPEndPoint(address, Port));
            await udp.SendAsync(BuildHelloPacket(), cts.Token).ConfigureAwait(false);
            var reply = await udp.ReceiveAsync(cts.Token).ConfigureAwait(false);
            sw.Stop();
            if (!TryReadHeader(reply.Buffer, out _, out _)) return null;
            return (int)Math.Max(1, sw.ElapsedMilliseconds);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>通过局域网下发 miIO set_properties 指令；成功返回 true。</summary>
    public static async Task<bool> SetPropertyAsync(
        string ip,
        string tokenHex,
        string did,
        int siid,
        int piid,
        object value,
        TimeSpan timeout,
        CancellationToken ct = default)
    {
        if (!TryValidate(ip, tokenHex, out var address, out var token)) return false;

        var payload = new
        {
            id = 1,
            method = "set_properties",
            @params = new[]
            {
                new { did, siid, piid, value }
            }
        };

        var json = await SendRpcAsync(address, token, payload, timeout, ct).ConfigureAwait(false);
        if (string.IsNullOrEmpty(json)) return false;

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("result", out var res) || res.ValueKind != JsonValueKind.Array)
                return false;
            foreach (var item in res.EnumerateArray())
            {
                if (item.TryGetProperty("code", out var codeEl) && codeEl.TryGetInt32(out var code))
                    return code == 0;
            }
            return false;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<string?> SendRpcAsync(
        IPAddress address,
        byte[] token,
        object payload,
        TimeSpan timeout,
        CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeout);
        try
        {
            using var udp = new UdpClient(address.AddressFamily);
            udp.Connect(new IPEndPoint(address, Port));

            await udp.SendAsync(BuildHelloPacket(), cts.Token).ConfigureAwait(false);
            var hello = await udp.ReceiveAsync(cts.Token).ConfigureAwait(false);
            if (!TryReadHeader(hello.Buffer, out var deviceId, out var deviceTs)) return null;

            var jsonBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
            var packet = BuildEncryptedPacket(token, deviceId, deviceTs, jsonBytes);
            await udp.SendAsync(packet, cts.Token).ConfigureAwait(false);

            var reply = await udp.ReceiveAsync(cts.Token).ConfigureAwait(false);
            return DecryptPacketPayload(reply.Buffer, token);
        }
        catch
        {
            return null;
        }
    }

    internal static bool TryValidate(string? ip, string? tokenHex, out IPAddress address, out byte[] token)
    {
        address = IPAddress.None;
        token = Array.Empty<byte>();
        if (string.IsNullOrWhiteSpace(ip) || !IPAddress.TryParse(ip.Trim(), out var parsed)
            || parsed.AddressFamily != AddressFamily.InterNetwork)
            return false;
        if (!LegacyMiioPower.IsUsableToken(tokenHex))
            return false;

        try
        {
            token = Convert.FromHexString(tokenHex!);
            if (token.Length != 16) return false;
            address = parsed;
            return true;
        }
        catch
        {
            return false;
        }
    }

    internal static byte[] BuildHelloPacket()
    {
        var pkt = new byte[PacketHeaderLength];
        Array.Fill(pkt, (byte)0xFF);
        pkt[0] = 0x21;
        pkt[1] = 0x31;
        pkt[2] = 0x00;
        pkt[3] = 0x20;
        return pkt;
    }

    internal static bool TryReadHeader(byte[] packet, out uint deviceId, out uint deviceTs)
    {
        deviceId = 0;
        deviceTs = 0;
        if (packet.Length < PacketHeaderLength) return false;
        if (packet[0] != 0x21 || packet[1] != 0x31) return false;
        deviceId = BinaryPrimitives.ReadUInt32BigEndian(packet.AsSpan(8, 4));
        deviceTs = BinaryPrimitives.ReadUInt32BigEndian(packet.AsSpan(12, 4));
        return true;
    }

    internal static byte[] BuildEncryptedPacket(byte[] token, uint deviceId, uint deviceTs, byte[] plainUtf8)
    {
        var (key, iv) = DeriveKeyIv(token);
        using var aes = Aes.Create();
        aes.Key = key;
        aes.IV = iv;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;

        using var enc = aes.CreateEncryptor();
        var cipher = enc.TransformFinalBlock(plainUtf8, 0, plainUtf8.Length);

        var totalLen = PacketHeaderLength + cipher.Length;
        var packet = new byte[totalLen];
        packet[0] = 0x21;
        packet[1] = 0x31;
        BinaryPrimitives.WriteUInt16BigEndian(packet.AsSpan(2, 2), (ushort)totalLen);
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(8, 4), deviceId);
        BinaryPrimitives.WriteUInt32BigEndian(packet.AsSpan(12, 4), deviceTs);
        Buffer.BlockCopy(cipher, 0, packet, PacketHeaderLength, cipher.Length);

        var md5Input = new byte[HeaderLength + token.Length + cipher.Length];
        Buffer.BlockCopy(packet, 0, md5Input, 0, HeaderLength);
        Buffer.BlockCopy(token, 0, md5Input, HeaderLength, token.Length);
        Buffer.BlockCopy(cipher, 0, md5Input, HeaderLength + token.Length, cipher.Length);
        var checksum = MD5.HashData(md5Input);
        Buffer.BlockCopy(checksum, 0, packet, HeaderLength, ChecksumLength);
        return packet;
    }

    internal static string? DecryptPacketPayload(byte[] packet, byte[] token)
    {
        if (packet.Length <= PacketHeaderLength) return null;
        if (packet[0] != 0x21 || packet[1] != 0x31) return null;

        var cipherLen = packet.Length - PacketHeaderLength;
        var (key, iv) = DeriveKeyIv(token);
        try
        {
            using var aes = Aes.Create();
            aes.Key = key;
            aes.IV = iv;
            aes.Mode = CipherMode.CBC;
            aes.Padding = PaddingMode.PKCS7;

            using var dec = aes.CreateDecryptor();
            var plain = dec.TransformFinalBlock(packet, PacketHeaderLength, cipherLen);
            return Encoding.UTF8.GetString(plain).TrimEnd('\0');
        }
        catch
        {
            return null;
        }
    }

    private static (byte[] Key, byte[] Iv) DeriveKeyIv(byte[] token)
    {
        var key = MD5.HashData(token);
        var combined = new byte[key.Length + token.Length];
        Buffer.BlockCopy(key, 0, combined, 0, key.Length);
        Buffer.BlockCopy(token, 0, combined, key.Length, token.Length);
        var iv = MD5.HashData(combined);
        return (key, iv);
    }
}
