// Copyright (C) 2026 Feiyu
// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace MiHomeHub.Services.Speech;

/// <summary>
/// Edge ReadAloud v2 Sec-MS-GEC 令牌生成（对应 edge-tts 7.3+ drm.py）：
/// 返回格式为 <c>&lt;16 hex CS64&gt;-&lt;64 hex SHA256&gt;</c>。
/// </summary>
internal static class EdgeTtsDrm
{
    public const string TrustedClientToken = "6A5AA1D4EAFF4E9FB37E23D68491D6F4";
    public const string SecMsGecVersion = "2-143.0.3650.75";
    public const string EdgeUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/143.0.0.0 Safari/537.36 Edg/143.0.0.0";

    private const long WinEpochSeconds = 11644473600L;

    private static readonly uint[] Sha256Initial =
    [
        0x6A09E667, 0xBB67AE85, 0x3C6EF372, 0xA54FF53A,
        0x510E527F, 0x9B05688C, 0x1F83D9AB, 0x5BE0CD19,
    ];

    private static readonly uint[] Sha256State =
    [
        0xFD9FBEA2, 0x91243CE7, 0xBE499094, 0xCD2E1E0A,
        0x6C006F49, 0x04BD35AB, 0xFEB0A7E4, 0x03EFFBD2,
    ];

    private static readonly uint[] Sha256Schedule =
    [
        0xEB24BF9E, 0x1558691F, 0xA0C09EE2, 0x0CFA32BA,
        0xA622EE8C, 0xD1DD9491, 0xC0DD25A0, 0xF9E70AB6,
        0xF0C31573, 0x7058CE4E, 0x7188E606, 0x00E5AB33,
        0xD258B060, 0x72766564,
    ];

    private static readonly uint[] Sha256K =
    [
        0x428A2F98, 0x71374491, 0xB5C0FBCF, 0xE9B5DBA5, 0x3956C25B, 0x59F111F1, 0x923F82A4, 0xAB1C5ED5,
        0xD807AA98, 0x12835B01, 0x243185BE, 0x550C7DC3, 0x72BE5D74, 0x80DEB1FE, 0x9BDC06A7, 0xC19BF174,
        0xE49B69C1, 0xEFBE4786, 0x0FC19DC6, 0x240CA1CC, 0x2DE92C6F, 0x4A7484AA, 0x5CB0A9DC, 0x76F988DA,
        0x983E5152, 0xA831C66D, 0xB00327C8, 0xBF597FC7, 0xC6E00BF3, 0xD5A79147, 0x06CA6351, 0x14292967,
        0x27B70A85, 0x2E1B2138, 0x4D2C6DFC, 0x53380D13, 0x650A7354, 0x766A0ABB, 0x81C2C92E, 0x92722C85,
        0xA2BFE8A1, 0xA81A664B, 0xC24B8B70, 0xC76C51A3, 0xD192E819, 0xD6990624, 0xF40E3585, 0x106AA070,
        0x19A4C116, 0x1E376C08, 0x2748774C, 0x34B0BCB5, 0x391C0CB3, 0x4ED8AA4A, 0x5B9CCA4F, 0x682E6FF3,
        0x748F82EE, 0x78A5636F, 0x84C87814, 0x8CC70208, 0x90BEFFFA, 0xA4506CEB, 0xBEF9A3F7, 0xC67178F2,
    ];

    private const uint Sha256Adjustment = 0xC9DC06A7;
    private const uint Sha256Sigma0Adjustment = 0x059C0B80;
    private const uint Sha256Sigma1Adjustment = 0x000B92C0;

    private static readonly uint[] Sha256KBlock = CreateBlockConstants();

    private static readonly (uint Coeff, uint Offset)[] Cs64Coeffs =
    [
        (0xE82E91B1, 0xB32700D0), (0x44DE24C6, 0x88DFF51D),
        (0x3BEB65BC, 0x29514038), (0xC89C5933, 0xB328CBDF),
        (0x8D1EC211, 0xD405B4D5), (0x314EF5D5, 0x26E55F3C),
        (0xE92491B1, 0x607801C6), (0xF0A5B9D5, 0x82B2C1FB),
        (0x06064CF3, 0xFA51A3DA), (0xDA79FA60, 0x207CC464),
        (0xBED20560, 0x3C3C74F3), (0x89F9C9F8, 0xD2D14B61),
        (0x35FA38C6, 0xBB04A2C1), (0xCB49E3C6, 0xC5626167),
    ];

    private const uint Cs64Factor = 0x82893933;
    private const uint Cs64Adjustment0 = 0xF2F90B1A;
    private const uint Cs64Adjustment1 = 0x0B1A0000;

    private static uint[] CreateBlockConstants()
    {
        var copy = (uint[])Sha256K.Clone();
        copy[14] = Sha256Adjustment;
        return copy;
    }

    public static string GenerateMuid() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    public static string GenerateSecMsGecV2(double? unixTimestamp = null)
    {
        var unix = unixTimestamp ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;
        var secs = unix + WinEpochSeconds;
        secs -= secs % 300.0;
        var ticks = (long)Math.Round(secs * 10_000_000.0);
        var data = Encoding.ASCII.GetBytes($"{ticks}{TrustedClientToken}");
        var digest = ComputeSha256Digest(data);
        var (lo, hi) = ComputeCs64(data, digest);
        Span<byte> csBytes = stackalloc byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(csBytes[..4], lo);
        BinaryPrimitives.WriteUInt32LittleEndian(csBytes[4..], hi);
        return $"{Convert.ToHexString(csBytes)}-{Convert.ToHexString(digest)}";
    }

    private static uint Rol16(uint v) => (v << 16) | (v >> 16);
    private static uint RotR(uint v, int n) => (v >> n) | (v << (32 - n));
    private static uint Sigma0(uint v) => RotR(v, 7) ^ RotR(v, 18) ^ (v >> 3);
    private static uint Sigma1(uint v) => RotR(v, 17) ^ RotR(v, 19) ^ (v >> 10);

    private static void ExpandSchedule(uint[] w, int firstWord = 16)
    {
        for (var i = firstWord; i < 64; i++)
            w[i] = unchecked(Sigma1(w[i - 2]) + w[i - 7] + Sigma0(w[i - 15]) + w[i - 16]);
    }

    private static uint[] RunRounds(uint[] state, uint[] w, int firstRound = 0)
    {
        uint a = state[0], b = state[1], c = state[2], d = state[3];
        uint e = state[4], f = state[5], g = state[6], h = state[7];
        var k = firstRound == 14 ? Sha256KBlock : Sha256K;

        for (var i = firstRound; i < 64; i++)
        {
            var s1 = RotR(e, 6) ^ RotR(e, 11) ^ RotR(e, 25);
            var ch = (e & f) ^ ((~e) & g);
            var t1 = unchecked(h + s1 + ch + k[i] + w[i]);
            var s0 = RotR(a, 2) ^ RotR(a, 13) ^ RotR(a, 22);
            var maj = (a & b) ^ (a & c) ^ (b & c);
            var t2 = unchecked(s0 + maj);

            h = g; g = f; f = e; e = unchecked(d + t1);
            d = c; c = b; b = a; a = unchecked(t1 + t2);
        }

        return [a, b, c, d, e, f, g, h];
    }

    private static uint[] InitSha256(ReadOnlySpan<byte> first7)
    {
        var w = new uint[64];
        w[14] = (uint)((first7[0] << 16) | (first7[1] << 8) | first7[2]);
        w[15] = BinaryPrimitives.ReadUInt32BigEndian(first7.Slice(3, 4));
        for (var i = 16; i < 30; i++)
        {
            var val = Sha256Schedule[i - 16];
            if (i - 2 >= 14)
                val = unchecked(val + (i == 16 ? (Sigma1(w[i - 2]) ^ Sha256Sigma1Adjustment) : Sigma1(w[i - 2])));
            if (i - 7 >= 14)
                val = unchecked(val + w[i - 7]);
            if (i - 15 >= 14)
                val = unchecked(val + (i == 29 ? (Sigma0(w[i - 15]) ^ Sha256Sigma0Adjustment) : Sigma0(w[i - 15])));
            w[i] = val;
        }
        w[30] = unchecked(Sigma1(w[28]) + w[23] + Sigma0(w[15]) + w[14] + Sha256Adjustment - Sha256K[14]);
        ExpandSchedule(w, 31);
        var working = RunRounds(Sha256State, w, 14);
        var result = new uint[8];
        for (var i = 0; i < 8; i++)
            result[i] = unchecked(Sha256Initial[i] + working[i]);
        return result;
    }

    private static byte[] ComputeSha256Digest(byte[] data)
    {
        var totalLen = 57 + data.Length;
        var rest = data.Length - 7;
        var zeroPadLen = (55 - totalLen) % 64;
        if (zeroPadLen < 0) zeroPadLen += 64;
        var padded = new byte[rest + 1 + zeroPadLen + 8];
        Buffer.BlockCopy(data, 7, padded, 0, rest);
        padded[rest] = 0x80;
        BinaryPrimitives.WriteUInt64BigEndian(padded.AsSpan(padded.Length - 8, 8), (ulong)totalLen * 8UL);

        var state = InitSha256(data.AsSpan(0, 7));
        var w = new uint[64];
        for (var offset = 0; offset < padded.Length; offset += 64)
        {
            for (var i = 0; i < 16; i++)
                w[i] = BinaryPrimitives.ReadUInt32BigEndian(padded.AsSpan(offset + i * 4, 4));
            ExpandSchedule(w);
            var working = RunRounds(state, w);
            for (var i = 0; i < 8; i++)
                state[i] = unchecked(state[i] + working[i]);
        }

        var output = new byte[32];
        for (var i = 0; i < 8; i++)
            BinaryPrimitives.WriteUInt32BigEndian(output.AsSpan(i * 4, 4), state[i]);
        return output;
    }

    private static (uint Lo, uint Hi) ComputeCs64(byte[] data, byte[] digest)
    {
        var keyA = BinaryPrimitives.ReadUInt32LittleEndian(digest.AsSpan(0, 4)) | 1u;
        var keyB = BinaryPrimitives.ReadUInt32LittleEndian(digest.AsSpan(4, 4)) | 1u;
        var factor0 = unchecked(keyA * Cs64Factor);
        var factor1 = unchecked(keyB * Cs64Factor);

        var rawLen = data.Length + 1;
        var padLen = (4 - (rawLen % 4)) % 4;
        var wordCount = (rawLen + padLen) / 4;
        if (wordCount % 2 != 0) wordCount++;

        var padded = new byte[wordCount * 4];
        Buffer.BlockCopy(data, 0, padded, 1, data.Length);

        var totalTerms = Cs64Coeffs.Length + wordCount;
        var terms = new uint[totalTerms];
        var offsets = new uint[totalTerms];
        for (var i = 0; i < Cs64Coeffs.Length; i++)
        {
            terms[i] = unchecked(Cs64Coeffs[i].Coeff * (i % 2 == 0 ? factor0 : factor1));
            offsets[i] = Cs64Coeffs[i].Offset;
        }

        for (var i = 0; i < wordCount; i++)
        {
            var word = BinaryPrimitives.ReadUInt32LittleEndian(padded.AsSpan(i * 4, 4));
            var term = unchecked(word * (i % 2 == 0 ? keyA : keyB));
            var off = unchecked(Rol16(word) * (i % 2 == 0 ? 0xEF0569FBu : 0xC31713DBu));
            if (i == 0)
            {
                term = unchecked(term + Cs64Adjustment0 * factor0);
                off = unchecked(off + Cs64Adjustment1);
            }
            terms[Cs64Coeffs.Length + i] = term;
            offsets[Cs64Coeffs.Length + i] = off;
        }

        uint swapAcc = 0, swapLast = 0, state = 0, acc = 0;
        for (var i = 0; i < totalTerms; i += 2)
        {
            var x = terms[i];
            var y = terms[i + 1];

            var t = Rol16(unchecked(offsets[i] + x));
            var q = unchecked(t * 0x76F50F34u);
            swapAcc = unchecked(swapAcc + Rol16(q) * 0xC3EFEA97u + q);

            t = Rol16(unchecked(offsets[i + 1] + y));
            q = unchecked(t * 0x1881CE3Cu);
            swapLast = unchecked(Rol16(q) * 0x35BD1EC9u + q);
            swapAcc = unchecked(swapAcc + swapLast);

            state = unchecked(state * keyA + x);
            state = unchecked(Rol16(state) * 0xCF98B111u);
            state = unchecked(Rol16(state) * 0x87085B9Fu);
            state = unchecked(Rol16(state) * 0x12CEB96Du);
            state = unchecked(Rol16(state) * 0x257E1D83u);
            acc = unchecked(acc + state);

            t = unchecked(state * keyB + y);
            t = unchecked(Rol16(t) * 0xA27416F5u);
            t = unchecked(Rol16(t) * 0xD38396FFu);
            state = unchecked(Rol16(unchecked(Rol16(t) * 0x7C932B89u)) * 0xBFA49F69u);
            acc = unchecked(acc + state);
        }

        return (swapLast ^ state, swapAcc ^ acc);
    }
}
