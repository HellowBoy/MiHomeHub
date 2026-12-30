// Copyright (C) 2026 Feiyu
// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace MiHomeHub.Services.Speech;

public sealed record TtsVoiceOption(string Key, string Label, bool IsOnline);

/// <summary>
/// 播报音色目录：同时保留「Edge 在线神经语音」与「Windows 本机离线语音（SAPI / OneCore）」。
/// </summary>
public static class TtsVoiceCatalog
{
    public const string EdgePrefix = "edge:";
    public const string LocalPrefix = "local:";
    public const string LocalDefaultKey = "local:default";
    public const string DefaultVoiceKey = "edge:zh-CN-XiaoxiaoNeural";

    public static IReadOnlyList<TtsVoiceOption> EdgeVoices { get; } =
    [
        new("edge:zh-CN-XiaoxiaoNeural", "晓晓 · 自然女声（在线神经）", true),
        new("edge:zh-CN-XiaoyiNeural", "晓伊 · 甜美女声（在线神经）", true),
        new("edge:zh-CN-YunxiNeural", "云希 · 阳光男声（在线神经）", true),
        new("edge:zh-CN-YunyangNeural", "云扬 · 沉稳男声（在线神经）", true),
        new("edge:zh-CN-YunjianNeural", "云健 · 播音男声（在线神经）", true),
    ];

    public static bool IsEdgeVoice(string? key) =>
        !string.IsNullOrWhiteSpace(key) && key.StartsWith(EdgePrefix, StringComparison.OrdinalIgnoreCase);

    public static string ExtractEdgeShortName(string key) =>
        key.StartsWith(EdgePrefix, StringComparison.OrdinalIgnoreCase) ? key[EdgePrefix.Length..] : key;

    public static string ExtractLocalTokenId(string key) =>
        key.StartsWith(LocalPrefix, StringComparison.OrdinalIgnoreCase) ? key[LocalPrefix.Length..] : "";

    /// <summary>枚举全部可选音色（在线神经语音 + 本机 OneCore/SAPI 离线语音）。</summary>
    public static IReadOnlyList<TtsVoiceOption> GetAllVoices()
    {
        var list = new List<TtsVoiceOption>(EdgeVoices.Count + 8);
        list.AddRange(EdgeVoices);
        list.Add(new TtsVoiceOption(LocalDefaultKey, "系统默认 · 离线语音", false));

        if (!OperatingSystem.IsWindows()) return list;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        TryAddRegistryVoices(list, seen, @"SOFTWARE\Microsoft\Speech_OneCore\Voices\Tokens", "OneCore");
        TryAddRegistryVoices(list, seen, @"SOFTWARE\Microsoft\Speech\Voices\Tokens", "SAPI");
        return list;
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

                // 仅优先展示中文 / 常见英文语音，避免列表过长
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
