// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace MiHomeHub.Services.Mcp;

/// <summary>
/// MCP Resources 与 Prompts 标准原语定义（配合 McpServer 的 tools 原语，完整覆盖 MCP 三大能力）。
/// </summary>
public static class McpResourcesAndPrompts
{
    public const string HomeSummaryUri = "mihomehub://home/summary";
    public const string DevicesListUri = "mihomehub://devices/list";
    public const string ScenesListUri = "mihomehub://scenes/list";

    public static JsonArray BuildResourcesList() => new()
    {
        new JsonObject
        {
            ["uri"] = HomeSummaryUri,
            ["name"] = "家庭概览",
            ["description"] = "当前家庭设备总数、在线/离线统计、常用收藏与场景数量快照。",
            ["mimeType"] = "application/json",
        },
        new JsonObject
        {
            ["uri"] = DevicesListUri,
            ["name"] = "设备清单",
            ["description"] = "当前家庭全部可见设备的结构化 JSON（did、名称、房间、分类、在线、开关、功率）。",
            ["mimeType"] = "application/json",
        },
        new JsonObject
        {
            ["uri"] = ScenesListUri,
            ["name"] = "场景与自动化清单",
            ["description"] = "当前家庭全部手动场景与自动化的结构化 JSON（id、名称、类型、启用状态）。",
            ["mimeType"] = "application/json",
        },
    };

    public static async Task<(bool Found, JsonObject Result)> ReadResourceAsync(
        string uri,
        Func<Task<AiToolContext>> contextFactory)
    {
        var normalized = (uri ?? "").Trim();
        if (normalized is not (HomeSummaryUri or DevicesListUri or ScenesListUri))
            return (false, new JsonObject());

        var ctx = await contextFactory().ConfigureAwait(false);
        var devices = ctx.Snapshot.Devices;
        var scenes = ctx.Snapshot.Scenes;

        string json = normalized switch
        {
            HomeSummaryUri => JsonSerializer.Serialize(new
            {
                homeName = ctx.Snapshot.HomeName,
                totalDevices = devices.Count,
                onlineDevices = devices.Count(d => d.IsOnline),
                offlineDevices = devices.Count(d => !d.IsOnline),
                onDevices = devices.Count(d => d.IsOnline && d.IsOn),
                totalScenes = scenes.Count(s => !s.IsAutomation),
                totalAutomations = scenes.Count(s => s.IsAutomation),
                favoriteCount = devices.Count(d => AppSettingsStore.IsFavoriteDevice(d.Did)),
            }),
            DevicesListUri => JsonSerializer.Serialize(devices.Select(d => new
            {
                did = d.Did,
                name = d.Name,
                room = d.RoomName,
                category = d.CategoryName,
                model = d.Model,
                isOnline = d.IsOnline,
                isOn = d.IsOn,
                powerWatts = d.PowerWatts,
            })),
            ScenesListUri => JsonSerializer.Serialize(scenes.Select(s => new
            {
                sceneId = s.SceneId,
                name = s.Name,
                isAutomation = s.IsAutomation,
                enable = s.Enable,
                roomId = s.RoomId,
            })),
            _ => "{}",
        };

        return (true, new JsonObject
        {
            ["contents"] = new JsonArray
            {
                new JsonObject
                {
                    ["uri"] = normalized,
                    ["mimeType"] = "application/json",
                    ["text"] = json,
                },
            },
        });
    }

    public static JsonArray BuildPromptsList() => new()
    {
        new JsonObject
        {
            ["name"] = "home_health_check",
            ["description"] = "全面排查当前家庭的离线设备、低电量/耗材预警以及场景健康问题。",
        },
        new JsonObject
        {
            ["name"] = "energy_audit",
            ["description"] = "分析当前家庭高功率耗电设备，结合峰谷时段给出节能建议。",
        },
        new JsonObject
        {
            ["name"] = "away_check",
            ["description"] = "离家前核查所有仍在线开启的灯具、空调、插座及门锁状态。",
        },
    };

    public static (bool Found, JsonObject Result) GetPrompt(string name)
    {
        var key = (name ?? "").Trim().ToLowerInvariant();
        var (description, text) = key switch
        {
            "home_health_check" => (
                "家庭健康体检提示词",
                "请读取 `mihomehub://home/summary`、`mihomehub://devices/list` 和 `mihomehub://scenes/list`，按优先级汇总：1) 离线设备及可能原因；2) 需关注的低电/异常设备；3) 停用或疑似失效的场景与自动化；并给出可执行的排查建议。"
            ),
            "energy_audit" => (
                "家庭能耗审计提示词",
                "请读取 `mihomehub://devices/list`，找出所有上报实时功率（powerWatts > 0）的设备，按功率降序排列并估算高负载来源，给出峰谷电价错峰或待机优化建议。"
            ),
            "away_check" => (
                "离家检查提示词",
                "请读取 `mihomehub://devices/list`，列出所有当前仍在线且处于开启状态的灯光、空调、风扇、电暖器、插座与阀门，同时提醒门锁状态；若发现风险设备请简洁汇总。"
            ),
            _ => ("", ""),
        };

        if (text.Length == 0) return (false, new JsonObject());

        return (true, new JsonObject
        {
            ["description"] = description,
            ["messages"] = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = new JsonObject
                    {
                        ["type"] = "text",
                        ["text"] = text,
                    },
                },
            },
        });
    }
}
