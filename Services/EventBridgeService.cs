// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeHub.Services;

/// <summary>
/// 通用 Webhook / 事件桥接服务（P2-10，零额外依赖）。
/// 兼容 Home Assistant Webhook、Node-RED、n8n、EMQX/MQTT HTTP Bridge 等外部自动化入口。
/// </summary>
public static class EventBridgeService
{
    private static readonly HttpClient Client = new()
    {
        Timeout = TimeSpan.FromSeconds(5)
    };

    public static bool MatchesFilter(string? filter, string eventType)
    {
        var f = (filter ?? "all").Trim().ToLowerInvariant();
        if (f is "" or "all") return true;
        var ev = (eventType ?? "").Trim().ToLowerInvariant();
        return f switch
        {
            "alerts" => ev.StartsWith("alert", StringComparison.Ordinal) || ev.StartsWith("offline", StringComparison.Ordinal),
            "device" => ev.StartsWith("device", StringComparison.Ordinal),
            "scene" => ev.StartsWith("scene", StringComparison.Ordinal),
            _ => true
        };
    }

    public static string BuildPayloadJson(string eventType, string title, string message, object? data = null)
    {
        var payload = new
        {
            source = "MiHomeHub",
            @event = eventType,
            title,
            message,
            timestamp = DateTimeOffset.Now.ToString("O"),
            data
        };
        return JsonSerializer.Serialize(payload);
    }

    public static async Task<(bool Ok, string Detail)> SendAsync(
        string url,
        string? authHeader,
        string eventType,
        string title,
        string message,
        object? data = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return (false, "Webhook 地址必须是有效的 http/https URL");
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, uri);
            req.Content = new StringContent(BuildPayloadJson(eventType, title, message, data), Encoding.UTF8, "application/json");
            if (!string.IsNullOrWhiteSpace(authHeader))
            {
                var trimmed = authHeader.Trim();
                var spaceIdx = trimmed.IndexOf(' ');
                if (spaceIdx > 0)
                    req.Headers.Authorization = new AuthenticationHeaderValue(trimmed[..spaceIdx], trimmed[(spaceIdx + 1)..].Trim());
                else
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", trimmed);
            }

            using var resp = await Client.SendAsync(req, ct).ConfigureAwait(false);
            return resp.IsSuccessStatusCode
                ? (true, $"HTTP {(int)resp.StatusCode} 发送成功")
                : (false, $"HTTP {(int)resp.StatusCode} {resp.ReasonPhrase}");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    /// <summary>按当前设置异步广播事件（未启用或未匹配筛选时静默跳过）。</summary>
    public static void PublishIfEnabled(string eventType, string title, string message, object? data = null)
    {
        if (!AppSettingsStore.BridgeEnabled) return;
        if (string.IsNullOrWhiteSpace(AppSettingsStore.BridgeWebhookUrl)) return;
        if (!MatchesFilter(AppSettingsStore.BridgeEventFilter, eventType)) return;

        var url = AppSettingsStore.BridgeWebhookUrl;
        var auth = AppSettingsStore.BridgeAuthHeader;
        _ = Task.Run(() => SendAsync(url, auth, eventType, title, message, data));
    }
}
