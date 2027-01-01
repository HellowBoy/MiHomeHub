// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;

namespace MiHomeHub.Services;

/// <summary>主题与首页数据看板的一键预设。</summary>
public sealed class UiPreset
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required ThemeMode Theme { get; init; }
    public required string AccentHex { get; init; }
    public required IReadOnlyList<string> VisibleTrendKeys { get; init; }
}

/// <summary>内置主题与仪表盘预设目录（P2-9）。</summary>
public static class UiPresetCatalog
{
    public static readonly string[] AllTrendKeys =
    [
        "weather", "temp", "hum", "power", "water", "gas", "tds", "weight",
        "pm25", "pm10", "co2", "hcho", "tvoc"
    ];

    public static readonly IReadOnlyList<UiPreset> All = new[]
    {
        new UiPreset
        {
            Id = "minimal",
            Title = "极简办公",
            Description = "深色紫 · 温湿度 + 用电",
            Theme = ThemeMode.Dark,
            AccentHex = "#7C6AF6",
            VisibleTrendKeys = ["temp", "hum", "power"]
        },
        new UiPreset
        {
            Id = "monitor",
            Title = "全屋监控",
            Description = "深色蓝 · 天气、能耗与空气全开",
            Theme = ThemeMode.Dark,
            AccentHex = "#3B82F6",
            VisibleTrendKeys = ["weather", "temp", "hum", "power", "water", "gas", "pm25", "pm10", "co2", "hcho", "tvoc"]
        },
        new UiPreset
        {
            Id = "daylight",
            Title = "清爽日间",
            Description = "浅色天蓝 · 天气、温湿度与用电",
            Theme = ThemeMode.Light,
            AccentHex = "#0EA5E9",
            VisibleTrendKeys = ["weather", "temp", "hum", "power"]
        },
        new UiPreset
        {
            Id = "night",
            Title = "夜间护眼",
            Description = "深色翠绿 · 仅保留温湿度",
            Theme = ThemeMode.Dark,
            AccentHex = "#10B981",
            VisibleTrendKeys = ["temp", "hum"]
        }
    };

    public static UiPreset? Find(string? id) =>
        string.IsNullOrWhiteSpace(id)
            ? null
            : All.FirstOrDefault(p => string.Equals(p.Id, id.Trim(), StringComparison.OrdinalIgnoreCase));
}
