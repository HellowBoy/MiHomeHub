// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;

namespace MiHomeHub.Services;

/// <summary>
/// 「现代蓝」主题配色覆写（整体风格与配色参考 1Panel 控制台）：
/// 浅灰蓝画布（#F4F6F9）+ 纯白卡片（#FFFFFF）+ 1Panel 标志性电光蓝主色（#005EEB）。
/// 开启时在 Application.Resources 层覆盖画刷，切回其他主题时按原值无损恢复。
/// </summary>
public static class ModernBlueBrushScope
{
    private static readonly Dictionary<string, object?> Saved = new();
    private static bool _applied;

    private static readonly (string Key, string Hex)[] BrushOverrides =
    [
        // 页面与卡片层次
        ("PanelBrush", "#F4F6F9"),
        ("CardBrush", "#FFFFFF"),
        ("CardSolidBrush", "#FFFFFF"),
        ("Card2Brush", "#EDF2F7"),
        ("CardSoftBrush", "#F8FAFC"),
        ("SubCardBrush", "#F1F5F9"),
        ("TrayPanelBrush", "#EFF3F8"),
        ("TrayTileBrush", "#FFFFFF"),
        ("FpCanvasBgBrush", "#EEF2F7"),
        ("FpTitleBarBgBrush", "#F4F6F9"),
        ("FpPanelBgBrush", "#FFFFFF"),
        ("FpFieldBgBrush", "#F1F5F9"),
        ("FpFieldHoverBrush", "#E2E8F0"),

        // 1Panel 现代蓝主色系
        ("AccentBrush", "#005EEB"),
        ("Accent2Brush", "#0052CC"),
        ("AccentSoftBrush", "#1A005EEB"),
        ("NavActiveTextBrush", "#005EEB"),
        ("FieldLineFocusBrush", "#005EEB"),
        ("SelTextBrush", "#FFFFFF"),

        // 按钮与交互悬停（淡蓝冷调）
        ("GhostBtnBrush", "#FFFFFF"),
        ("GhostBtnHoverBrush", "#EBF3FF"),
        ("RaisedBtnBrush", "#FFFFFF"),
        ("RaisedBtnHoverBrush", "#EBF3FF"),
        ("RaisedBtnPressBrush", "#DBEAFE"),
        ("RaisedBtnLineBrush", "#140F172A"),
        ("RaisedBtnHoverLineBrush", "#29005EEB"),
        ("PickFillBrush", "#FFFFFF"),
        ("PickHoverBrush", "#EBF3FF"),
        ("PickLineBrush", "#140F172A"),
        ("HoverBrush", "#EBF3FF"),
        ("PlayHoverFromBrush", "#00EBF3FF"),
        ("CapsuleBgBrush", "#FFFFFF"),
        ("CapsuleHoverBgBrush", "#EBF3FF"),

        // 边框与分割线
        ("LineBrush", "#181E293B"),
        ("LineStrongBrush", "#2B1E293B"),
        ("WindowLineBrush", "#261E293B"),
        ("ZoneLineBrush", "#1F1E293B"),
        ("FieldLineBrush", "#1F1E293B"),
        ("TabBarLineBrush", "#181E293B"),

        // 文字与图标（深石板蓝灰，高对比度且柔和）
        ("TextBrush", "#1E293B"),
        ("Text2Brush", "#475569"),
        ("Text3Brush", "#64748B"),
        ("TitleIconBrush", "#1E293B"),
        ("PlayerIcFgBrush", "#334155"),
        ("EnvValBrush", "#334155"),
        ("TrayItemInkBrush", "#1E293B"),
        ("TrayItemIconBrush", "#334155"),
        ("TrayHintBrush", "#64748B"),
        ("WatermarkBrush", "#94A3B8"),

        // 滚动条
        ("ScrollBarThumbFill", "#CBD5E1"),
        ("ScrollBarThumbFillPointerOver", "#94A3B8"),
        ("ScrollBarThumbFillPressed", "#64748B"),
    ];

    private static readonly (string Key, string Hex)[] ColorOverrides =
    [
        ("PanelTopFadeColor", "#FFF4F6F9"),
        ("PanelTopFadeClearColor", "#00F4F6F9"),
        ("Accent2Color", "#0052CC"),
    ];

    public static void Apply(bool enabled)
    {
        var app = Application.Current;
        if (app is null) return;
        var res = app.Resources;

        if (enabled)
        {
            if (!_applied)
            {
                Saved.Clear();
                foreach (var (key, _) in BrushOverrides)
                    Saved[key] = res.TryGetValue(key, out var existing) ? existing : null;
                foreach (var (key, _) in ColorOverrides)
                    Saved[key] = res.TryGetValue(key, out var existing) ? existing : null;
                _applied = true;
            }

            foreach (var (key, hex) in BrushOverrides)
                res[key] = new SolidColorBrush(Color.Parse(hex));
            foreach (var (key, hex) in ColorOverrides)
                res[key] = Color.Parse(hex);
            return;
        }

        if (!_applied) return;
        foreach (var (key, value) in Saved)
        {
            if (value is null) res.Remove(key);
            else res[key] = value;
        }
        Saved.Clear();
        _applied = false;
    }
}
