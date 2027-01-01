// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy (modifications)
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;

namespace MiHomeHub.Services;

/// <summary>
/// 米家预设场景图标（icon_url 指向 scenetemplate/user_scene/*.png）。
/// 文件很小、地址固定，按 URL 在内存里做有上限的 LRU 缓存；取不到返回 null，卡片退回本程序的线性默认图标。
/// </summary>
public static class ScenePresetIconCache
{
    private const int MaxEntries = 64;

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private static readonly object Gate = new();
    private static readonly Dictionary<string, LinkedListNode<(string Url, Task<Bitmap?> Task)>> Cache =
        new(StringComparer.OrdinalIgnoreCase);
    private static readonly LinkedList<(string Url, Task<Bitmap?> Task)> Lru = new();

    static ScenePresetIconCache() =>
        Http.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent",
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/120.0 Safari/537.36");

    public static Task<Bitmap?> LoadAsync(string? url)
    {
        var target = (url ?? "").Trim();
        if (target.Length == 0 || !Uri.TryCreate(target, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return Task.FromResult<Bitmap?>(null);

        lock (Gate)
        {
            if (Cache.TryGetValue(target, out var existing))
            {
                Lru.Remove(existing);
                Lru.AddLast(existing);
                return existing.Value.Task;
            }

            var task = FetchAsync(target);
            var node = Lru.AddLast((target, task));
            Cache[target] = node;
            while (Cache.Count > MaxEntries && Lru.First is { } oldest)
            {
                Lru.RemoveFirst();
                Cache.Remove(oldest.Value.Url);
            }
            return task;
        }
    }

    private static async Task<Bitmap?> FetchAsync(string url)
    {
        try
        {
            using var response = await Http.GetAsync(url).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;
            var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            if (bytes.Length == 0 || bytes.Length > 512 * 1024) return null;
            using var stream = new MemoryStream(bytes);
            return new Bitmap(stream);
        }
        catch
        {
            // 失败不留在缓存里，下次还可以重试
            lock (Gate)
            {
                if (Cache.Remove(url, out var node))
                    Lru.Remove(node);
            }
            return null;
        }
    }
}