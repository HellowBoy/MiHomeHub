// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;

namespace MiHomeHub.Services;

/// <summary>
/// 「现代蓝」主题配色覆写（整体风格与配色参考 1Panel 控制台）：
/// 浅灰蓝画布（#EDF2F9）+ 纯白卡片（#FFFFFF）+ 1Panel 标志性电光蓝主色（#005EEB）。
/// 直接改写 ThemeDictionaries[Light] 里的画刷（与 AccentStore 相同机制），
/// 才能让全界面 {DynamicResource} 即时生效；切回其他主题时按快照无损还原。
/// </summary>
public static class ModernBlueBrushScope
{
    private static readonly Dictionary<string, object?> Saved = new();
    private static ResourceDictionary? _lightDict;
    private static bool _applied;

    private static readonly (string Key, string Hex)[] BrushOverrides =
    [
        // 页面与卡片层次（比普通浅色更明显的 1Panel 冷蓝灰控制台层次）
        ("PanelBrush", "#EDF2F9"),
        ("CardBrush", "#FFFFFF"),
        ("CardSolidBrush", "#FFFFFF"),
        ("Card2Brush", "#E3EBF6"),
        ("CardSoftBrush", "#F5F8FD"),
        ("SubCardBrush", "#EDF2F9"),
        ("TrayPanelBrush", "#E8EFF8"),
        ("TrayTileBrush", "#FFFFFF"),
        ("FpCanvasBgBrush", "#E8EFF8"),
        ("FpTitleBarBgBrush", "#EDF2F9"),
        ("FpPanelBgBrush", "#FFFFFF"),
        ("FpFieldBgBrush", "#EDF2F9"),
        ("FpFieldHoverBrush", "#DCE6F5"),

        // 1Panel 现代蓝主色系
        ("AccentBrush", "#005EEB"),
        ("Accent2Brush", "#0052CC"),
        ("AccentSoftBrush", "#1F005EEB"),
        ("NavActiveTextBrush", "#005EEB"),
        ("FieldLineFocusBrush", "#005EEB"),
        ("SelTextBrush", "#FFFFFF"),

        // 按钮与交互悬停（清爽淡蓝调）
        ("GhostBtnBrush", "#FFFFFF"),
        ("GhostBtnHoverBrush", "#E2EEFF"),
        ("RaisedBtnBrush", "#FFFFFF"),
        ("RaisedBtnHoverBrush", "#E2EEFF"),
        ("RaisedBtnPressBrush", "#CCE0FF"),
        ("RaisedBtnLineBrush", "#1C005EEB"),
        ("RaisedBtnHoverLineBrush", "#3D005EEB"),
        ("PickFillBrush", "#FFFFFF"),
        ("PickHoverBrush", "#E2EEFF"),
        ("PickLineBrush", "#1A1E293B"),
        ("HoverBrush", "#E2EEFF"),
        ("PlayHoverFromBrush", "#00E2EEFF"),
        ("CapsuleBgBrush", "#FFFFFF"),
        ("CapsuleHoverBgBrush", "#E2EEFF"),

        // 边框与分割线
        ("LineBrush", "#1A1E293B"),
        ("LineStrongBrush", "#2E1E293B"),
        ("WindowLineBrush", "#2B005EEB"),
        ("ZoneLineBrush", "#1F005EEB"),
        ("FieldLineBrush", "#221E293B"),
        ("TabBarLineBrush", "#1A1E293B"),

        // 文字与图标（深海军石板色）
        ("TextBrush", "#16213E"),
        ("Text2Brush", "#475569"),
        ("Text3Brush", "#64748B"),
        ("TitleIconBrush", "#16213E"),
        ("PlayerIcFgBrush", "#334155"),
        ("EnvValBrush", "#334155"),
        ("TrayItemInkBrush", "#16213E"),
        ("TrayItemIconBrush", "#334155"),
        ("TrayHintBrush", "#64748B"),
        ("WatermarkBrush", "#94A3B8"),

        // 滚动条
        ("ScrollBarThumbFill", "#C2D0E4"),
        ("ScrollBarThumbFillPointerOver", "#8FAAD1"),
        ("ScrollBarThumbFillPressed", "#5B7FB5"),
    ];

    private static readonly (string Key, string Hex)[] ColorOverrides =
    [
        ("PanelTopFadeColor", "#FFEDF2F9"),
        ("PanelTopFadeClearColor", "#00EDF2F9"),
        ("Accent2Color", "#0052CC"),
    ];

    public static void Apply(bool enabled)
    {
        var dict = FindLightDictionary();
        if (dict is null) return;

        if (enabled)
        {
            if (!_applied || !ReferenceEquals(_lightDict, dict))
            {
                Saved.Clear();
                _lightDict = dict;
                foreach (var (key, _) in BrushOverrides)
                    Saved[key] = dict.TryGetValue(key, out var existing) ? existing : null;
                foreach (var (key, _) in ColorOverrides)
                    Saved[key] = dict.TryGetValue(key, out var existing) ? existing : null;
                _applied = true;
            }

            foreach (var (key, hex) in BrushOverrides)
                dict[key] = new SolidColorBrush(Color.Parse(hex));
            foreach (var (key, hex) in ColorOverrides)
                dict[key] = Color.Parse(hex);
            return;
        }

        if (!_applied || _lightDict is null) return;
        foreach (var (key, value) in Saved)
        {
            if (value is null) _lightDict.Remove(key);
            else _lightDict[key] = value;
        }
        Saved.Clear();
        _lightDict = null;
        _applied = false;
    }

    private static ResourceDictionary? FindLightDictionary()
    {
        if (Application.Current is not { } app) return null;
        // 先触发懒加载 ResourceInclude（Brushes.axaml）
        app.TryGetResource("PanelBrush", ThemeVariant.Light, out _);

        var host = FindThemeHost(app.Resources);
        if (host is null) return null;
        return host.ThemeDictionaries.TryGetValue(ThemeVariant.Light, out var provider)
               && provider is ResourceDictionary lightDict
            ? lightDict
            : null;
    }

    private static ResourceDictionary? FindThemeHost(IResourceDictionary root)
    {
        if (root is ResourceDictionary self && self.ThemeDictionaries.Count > 0) return self;

        foreach (var merged in root.MergedDictionaries)
        {
            var dictionary = merged switch
            {
                IResourceDictionary direct => direct,
                ResourceInclude include => include.Loaded,
                _ => null,
            };
            if (dictionary is null) continue;
            if (FindThemeHost(dictionary) is { } nested) return nested;
        }
        return null;
    }
}
