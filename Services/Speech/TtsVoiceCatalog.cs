// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace MiHomeHub.Services.Speech;

public sealed record TtsVoiceOption(string Key, string Label, bool IsOnline);

/// <summary>
/// 播报音色目录：
/// - Kokoro-82M 开源可商用离线多音色（Apache-2.0，按需下载）；
/// - Edge 在线神经语音（免费非官方接口）；
/// - Windows 本机离线语音（SAPI / OneCore）。
/// </summary>
public static class TtsVoiceCatalog
{
    public const string KokoroPrefix = "kokoro:";
    public const string EdgePrefix = "edge:";
    public const string LocalPrefix = "local:";
    public const string LocalDefaultKey = "local:default";
    public const string DefaultVoiceKey = "edge:zh-CN-XiaoxiaoNeural";

    public static IReadOnlyList<TtsVoiceOption> KokoroVoices { get; } =
    [
        new("kokoro:47", "晓晓 · 自然女声（Kokoro 离线·商用）", false),
        new("kokoro:48", "晓伊 · 甜美女声（Kokoro 离线·商用）", false),
        new("kokoro:45", "晓北 · 温柔女声（Kokoro 离线·商用）", false),
        new("kokoro:46", "晓妮 · 知性女声（Kokoro 离线·商用）", false),
        new("kokoro:50", "云希 · 阳光男声（Kokoro 离线·商用）", false),
        new("kokoro:52", "云扬 · 沉稳男声（Kokoro 离线·商用）", false),
        new("kokoro:49", "云健 · 播音男声（Kokoro 离线·商用）", false),
        new("kokoro:51", "云夏 · 少年男声（Kokoro 离线·商用）", false),
        new("kokoro:3", "Heart · 英文女声（Kokoro 离线·商用）", false),
        new("kokoro:16", "Michael · 英文男声（Kokoro 离线·商用）", false),
    ];

    public static IReadOnlyList<TtsVoiceOption> EdgeVoices { get; } =
    [
        new("edge:zh-CN-XiaoxiaoNeural", "晓晓 · 自然女声（在线神经）", true),
        new("edge:zh-CN-XiaoyiNeural", "晓伊 · 甜美女声（在线神经）", true),
        new("edge:zh-CN-YunxiNeural", "云希 · 阳光男声（在线神经）", true),
        new("edge:zh-CN-YunyangNeural", "云扬 · 沉稳男声（在线神经）", true),
        new("edge:zh-CN-YunjianNeural", "云健 · 播音男声（在线神经）", true),
    ];

    public static bool IsKokoroVoice(string? key) =>
        !string.IsNullOrWhiteSpace(key) && key.StartsWith(KokoroPrefix, StringComparison.OrdinalIgnoreCase);

    public static int ExtractKokoroSpeakerId(string key) =>
        IsKokoroVoice(key) && int.TryParse(key[KokoroPrefix.Length..], out var sid) && sid >= 0 ? sid : 47;

    public static bool IsEdgeVoice(string? key) =>
        !string.IsNullOrWhiteSpace(key) && key.StartsWith(EdgePrefix, StringComparison.OrdinalIgnoreCase);

    public static string ExtractEdgeShortName(string key) =>
        key.StartsWith(EdgePrefix, StringComparison.OrdinalIgnoreCase) ? key[EdgePrefix.Length..] : key;

    public static string ExtractLocalTokenId(string key) =>
        key.StartsWith(LocalPrefix, StringComparison.OrdinalIgnoreCase) ? key[LocalPrefix.Length..] : "";

    /// <summary>
    /// 枚举全部可选音色并按「立即可用优先」合理排序：
    /// - Kokoro 已下载：Kokoro（离线可商用） → Edge（在线） → 系统离线；
    /// - Kokoro 未下载：Edge（在线） → 系统离线 → Kokoro（标注「需先下载」）。
    /// </summary>
    public static IReadOnlyList<TtsVoiceOption> GetAllVoices()
    {
        var kokoroReady = LocalTtsModelManager.IsKokoroInstalled();
        var list = new List<TtsVoiceOption>(KokoroVoices.Count + EdgeVoices.Count + 8);

        if (kokoroReady)
        {
            list.AddRange(KokoroVoices);
            list.AddRange(EdgeVoices);
            AddLocalVoices(list);
        }
        else
        {
            list.AddRange(EdgeVoices);
            AddLocalVoices(list);
            foreach (var v in KokoroVoices)
                list.Add(v with { Label = v.Label.Replace("（Kokoro 离线·商用）", "（Kokoro · 需先下载）", StringComparison.Ordinal) });
        }

        return list;
    }

    private static void AddLocalVoices(List<TtsVoiceOption> list)
    {
        list.Add(new TtsVoiceOption(LocalDefaultKey, "系统默认 · 离线语音", false));
        if (!OperatingSystem.IsWindows()) return;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        TryAddRegistryVoices(list, seen, @"SOFTWARE\Microsoft\Speech_OneCore\Voices\Tokens", "OneCore");
        TryAddRegistryVoices(list, seen, @"SOFTWARE\Microsoft\Speech\Voices\Tokens", "SAPI");
    }

    private static void TryAddRegistryVoices(
        List<TtsVoiceOption> list,
        HashSet<string> seen,
        string subKeyPath,
        string tag)
    {
        try
        {
            using var root = Registry.LocalMachine.OpenSubKey(subKeyPath);
            if (root is null) return;
            foreach (var name in root.GetSubKeyNames())
            {
                using var token = root.OpenSubKey(name);
                if (token is null) continue;
                var display = token.GetValue("") as string;
                if (string.IsNullOrWhiteSpace(display)) continue;

                var fullId = $@"HKEY_LOCAL_MACHINE\{subKeyPath}\{name}";
                if (!seen.Add(display + "|" + tag)) continue;
                var shortLabel = display
                    .Replace(" - Chinese (Simplified, PRC)", "（中文）")
                    .Replace(" - Chinese (Simplified)", "（中文）")
                    .Replace(" - English (United States)", "（英文）")
                    .Replace("Microsoft ", "")
                    .Trim();
                list.Add(new TtsVoiceOption(LocalPrefix + fullId, $"{shortLabel} · 离线", false));
            }
        }
        catch
        {
            // 注册表不可读时保留默认项
        }
    }
}
