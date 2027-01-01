// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using MiHomeHub.Models;

namespace MiHomeHub.Services.Mcp;

/// <summary>
/// MiHomeHub 扩展能力原生 MCP 工具集（复用现有分析服务，不重复业务逻辑）：
/// 场景健康体检、峰谷电价高耗电排行、离线诊断、常用收藏、离家检查、低电/耗材预警。
/// </summary>
public static class McpHubTools
{
    private static readonly HashSet<string> ReadOnlyNames = new(StringComparer.Ordinal)
    {
        "scene_health_check",
        "energy_tariff_ranking",
        "offline_diagnostics",
        "list_favorites",
        "away_check_status",
        "maintenance_alerts",
    };

    private static readonly HashSet<string> WriteNames = new(StringComparer.Ordinal)
    {
        "toggle_favorite_device",
        "set_offline_alert_mute",
    };

    public static bool IsHandled(string name) => ReadOnlyNames.Contains(name) || WriteNames.Contains(name);
    public static bool IsWrite(string name) => WriteNames.Contains(name);

    public static IEnumerable<JsonObject> BuildToolsJson(bool allowWrite)
    {
        yield return Tool("scene_health_check",
            "扫描当前家庭的场景与自动化，检测失效设备引用、空动作、离线引用、缺触发条件、已停用自动化和重名。",
            "{\"type\":\"object\",\"properties\":{}}");

        yield return Tool("energy_tariff_ranking",
            "按当前峰谷电价配置返回实时总功率、当前时段电价、日均电费估算以及高耗电设备排行。",
            "{\"type\":\"object\",\"properties\":{\"top\":{\"type\":\"integer\",\"description\":\"返回前 N 台高耗电设备，默认 10\"}}}");

        yield return Tool("offline_diagnostics",
            "按房间汇总当前离线设备，并标注是否已忽略启动提醒。",
            "{\"type\":\"object\",\"properties\":{}}");

        yield return Tool("list_favorites",
            "列出用户在 MiHomeHub 中收藏的常用设备及其当前在线/开关状态。",
            "{\"type\":\"object\",\"properties\":{}}");

        yield return Tool("away_check_status",
            "离家检查：列出当前仍在线开启的灯具、空调、风扇、电暖器、插座、阀门等设备。",
            "{\"type\":\"object\",\"properties\":{}}");

        yield return Tool("maintenance_alerts",
            "检查低电量或耗材即将到期的设备列表。",
            "{\"type\":\"object\",\"properties\":{}}");

        if (allowWrite)
        {
            yield return Tool("toggle_favorite_device",
                "收藏或取消收藏指定设备（切换状态）。",
                "{\"type\":\"object\",\"properties\":{\"did\":{\"type\":\"string\",\"description\":\"设备 did\"}},\"required\":[\"did\"]}");

            yield return Tool("set_offline_alert_mute",
                "设置指定设备是否忽略启动离线提醒。",
                "{\"type\":\"object\",\"properties\":{\"did\":{\"type\":\"string\",\"description\":\"设备 did\"},\"muted\":{\"type\":\"boolean\",\"description\":\"true=忽略提醒，false=恢复提醒\"}},\"required\":[\"did\",\"muted\"]}");
        }
    }

    public static JsonObject Execute(string name, JsonObject? args, AiToolContext ctx, bool allowWrite)
    {
        var devices = ctx.Snapshot.Devices;
        var scenes = ctx.Snapshot.Scenes;

        if (WriteNames.Contains(name) && !allowWrite)
            return TextError($"外部 MCP 未开启「允许控制设备与场景」，已拒绝写操作「{name}」");

        switch (name)
        {
            case "scene_health_check":
            {
                var report = SceneHealthAnalyzer.Analyze(scenes, devices);
                var payload = new
                {
                    totalScenes = report.TotalScenes,
                    totalAutomations = report.TotalAutomations,
                    healthyCount = report.HealthyCount,
                    errorCount = report.ErrorCount,
                    warningCount = report.WarningCount,
                    infoCount = report.InfoCount,
                    issues = report.Issues.Select(i => new
                    {
                        severity = i.SeverityLabel,
                        kind = i.KindLabel,
                        sceneType = i.SceneTypeLabel,
                        sceneName = i.SceneName,
                        title = i.Title,
                        detail = i.Detail,
                    }),
                };
                return TextOk(JsonSerializer.Serialize(payload));
            }

            case "energy_tariff_ranking":
            {
                var top = 10;
                if (args?["top"] is JsonValue tv && tv.TryGetValue<int>(out var parsed) && parsed > 0)
                    top = Math.Clamp(parsed, 1, 50);

                var cfg = AppSettingsStore.GetTariffConfig();
                var report = EnergyTariffAnalyzer.BuildRanking(devices, cfg, DateTime.Now.Hour);
                var payload = new
                {
                    totalWatts = report.TotalWatts,
                    currentPeriod = report.CurrentPeriodLabel,
                    currentRate = report.CurrentRate,
                    estHourlyCost = Math.Round(report.EstHourlyCostTotal, 4),
                    estDailyCost = Math.Round(report.EstDailyCostTotal, 2),
                    items = report.Items.Take(top).Select(i => new
                    {
                        rank = i.Rank,
                        did = i.Did,
                        name = i.Name,
                        room = i.RoomDisplay,
                        powerWatts = i.PowerWatts,
                        energyKwh = i.EnergyKwh,
                        sharePercent = Math.Round(i.SharePercent, 1),
                        estDailyCost = Math.Round(i.EstDailyCost, 2),
                    }),
                };
                return TextOk(JsonSerializer.Serialize(payload));
            }

            case "offline_diagnostics":
            {
                var offline = devices.Where(d => !d.IsOnline).ToList();
                var payload = new
                {
                    offlineCount = offline.Count,
                    groups = offline
                        .GroupBy(d => string.IsNullOrWhiteSpace(d.RoomName) ? "未分房" : d.RoomName)
                        .Select(g => new
                        {
                            room = g.Key,
                            count = g.Count(),
                            devices = g.Select(d => new
                            {
                                did = d.Did,
                                name = d.Name,
                                model = d.Model,
                                muted = AppSettingsStore.IsOfflineAlertMuted(d.Did),
                            }),
                        }),
                };
                return TextOk(JsonSerializer.Serialize(payload));
            }

            case "list_favorites":
            {
                var favs = devices.Where(d => AppSettingsStore.IsFavoriteDevice(d.Did)).ToList();
                return TextOk(JsonSerializer.Serialize(new
                {
                    count = favs.Count,
                    devices = favs.Select(d => new
                    {
                        did = d.Did,
                        name = d.Name,
                        room = d.RoomName,
                        isOnline = d.IsOnline,
                        isOn = d.IsOn,
                    }),
                }));
            }

            case "away_check_status":
            {
                var open = devices.Where(d =>
                    d.IsOnline && d.IsOn && (
                        d.IsLight || d.IsAc || d.IsFan || d.IsHeater
                        || d.IsSmartPlugDevice || d.IsValveDevice || d.IsDiffuserOrHumidifier))
                    .ToList();
                return TextOk(JsonSerializer.Serialize(new
                {
                    openCount = open.Count,
                    devices = open.Select(d => new
                    {
                        did = d.Did,
                        name = d.Name,
                        room = d.RoomName,
                        category = d.CategoryName,
                    }),
                }));
            }

            case "maintenance_alerts":
            {
                var alerts = devices.Where(d =>
                    !d.IsHidden && (d.HasConsumableWarning || (d.HasBattery && d.BatteryPercent is >= 0 and <= 20))).ToList();
                return TextOk(JsonSerializer.Serialize(new
                {
                    count = alerts.Count,
                    devices = alerts.Select(d => new
                    {
                        did = d.Did,
                        name = d.Name,
                        room = d.RoomName,
                        batteryPercent = d.HasBattery ? d.BatteryPercent : (int?)null,
                        hasConsumableWarning = d.HasConsumableWarning,
                    }),
                }));
            }

            case "toggle_favorite_device":
            {
                var did = args?["did"]?.GetValue<string>()?.Trim() ?? "";
                if (did.Length == 0) return TextError("缺少参数 did");
                var added = AppSettingsStore.ToggleFavoriteDevice(did);
                return TextOk(JsonSerializer.Serialize(new { did, favorited = added }));
            }

            case "set_offline_alert_mute":
            {
                var did = args?["did"]?.GetValue<string>()?.Trim() ?? "";
                if (did.Length == 0) return TextError("缺少参数 did");
                var muted = args?["muted"]?.GetValue<bool>() ?? true;
                if (muted) AppSettingsStore.MuteOfflineDids(new[] { did });
                else AppSettingsStore.UnmuteOfflineDid(did);
                return TextOk(JsonSerializer.Serialize(new { did, muted }));
            }

            default:
                return TextError($"未知工具：{name}");
        }
    }

    private static JsonObject Tool(string name, string description, string schemaJson) => new()
    {
        ["name"] = name,
        ["description"] = description,
        ["inputSchema"] = JsonNode.Parse(schemaJson)!,
    };

    private static JsonObject TextOk(string text) => new()
    {
        ["content"] = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = text } },
        ["isError"] = false,
    };

    private static JsonObject TextError(string text) => new()
    {
        ["content"] = new JsonArray { new JsonObject { ["type"] = "text", ["text"] = text } },
        ["isError"] = true,
    };
}
