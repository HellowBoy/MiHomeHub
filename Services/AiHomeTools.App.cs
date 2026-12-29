// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Text.Json;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using MiHomeHub.Models;
using MiHomeHub.ViewModels;
using MiHomeHub.Views;

namespace MiHomeHub.Services;

public static partial class AiHomeTools
{
    /// <summary>直接操作 MiHomeHub 本软件界面的低风险工具：切主题、开设置、切页面、显隐悬浮球与桌面组件、显示/最小化主窗。</summary>
    private static readonly AiToolSpec[] AppToolSpecs =
    [
        new("app_switch_theme", "切换本软件（MiHomeHub）的界面主题：dark 深色 / light 浅色 / glass 毛玻璃。",
            """
            {"type":"object","properties":{"theme":{"type":"string","enum":["dark","light","glass"],"description":"目标主题"}},"required":["theme"]}
            """),
        new("app_open_settings", "打开本软件的设置窗口，并可选跳转到指定分栏。tab 可选：general 通用、device 设备、camera 摄像头、appearance 外观、desktop 桌面组件、ai AI 配置、about 关于。",
            """
            {"type":"object","properties":{"tab":{"type":"string","enum":["general","device","camera","appearance","desktop","ai","about"],"description":"设置分栏，默认 general"},"ai_section":{"type":"string","enum":["chat","draw","speech","cloud"],"description":"仅 tab=ai 时有效：对话模型 / 绘画模型 / 语音识别 / 云端服务"}}}
            """),
        new("app_navigate_page", "切换本软件主界面左侧导航页：home 首页、rooms 房间、scenes 智能、hotkeys 快捷键、thirdparty 第三方。同时把主窗口显示出来。",
            """
            {"type":"object","properties":{"page":{"type":"string","enum":["home","rooms","scenes","hotkeys","thirdparty"],"description":"目标页面"}},"required":["page"]}
            """),
        new("app_toggle_floating_xiaoai", "开启或关闭桌面「小爱同学」悬浮圆环按钮。",
            """
            {"type":"object","properties":{"enabled":{"type":"boolean","description":"true 开启，false 关闭"}},"required":["enabled"]}
            """),
        new("app_show_main_window", "显示/还原或最小化本软件主界面窗口。",
            """
            {"type":"object","properties":{"action":{"type":"string","enum":["show","minimize"],"description":"show 显示主界面，minimize 最小化"}},"required":["action"]}
            """),
    ];

    private static async Task<AiToolResult> ExecuteAppToolAsync(AiToolCall call)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var main = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow as MainWindow;
            if (main?.DataContext is not MainViewModel vm)
                return AiToolResult.Fail(call, "主窗口尚未就绪，暂时无法操作软件界面");

            using var doc = ParseArgs(call);
            var root = doc.RootElement;

            switch (call.Name)
            {
                case "app_switch_theme":
                {
                    var raw = root.TryGetProperty("theme", out var p) ? p.GetString()?.Trim().ToLowerInvariant() : "";
                    var mode = raw switch
                    {
                        "dark" or "深色" => ThemeMode.Dark,
                        "light" or "浅色" => ThemeMode.Light,
                        "glass" or "毛玻璃" => ThemeMode.Glass,
                        _ => (ThemeMode?)null,
                    };
                    if (mode is null) return AiToolResult.Fail(call, $"不支持的主题：{raw}");
                    vm.ThemeMode = mode.Value;
                    var label = mode.Value switch
                    {
                        ThemeMode.Dark => "深色",
                        ThemeMode.Light => "浅色",
                        _ => "毛玻璃",
                    };
                    return AiToolResult.Ok(call, JsonSerializer.Serialize(new { ok = true, message = $"已切换到{label}主题" }, Json));
                }
                case "app_open_settings":
                {
                    var tabKey = root.TryGetProperty("tab", out var tp) ? tp.GetString()?.Trim().ToLowerInvariant() : "general";
                    var tabIndex = tabKey switch
                    {
                        "device" or "设备" => 1,
                        "camera" or "摄像头" => 2,
                        "appearance" or "外观" => 3,
                        "desktop" or "桌面组件" => 4,
                        "ai" => 5,
                        "about" or "关于" => 6,
                        _ => 0,
                    };
                    ShowMain(main);
                    vm.IsSettingsOpen = true;
                    vm.SettingsTab = tabIndex;
                    if (tabIndex == 5 && root.TryGetProperty("ai_section", out var sp))
                    {
                        vm.AiSettingsSection = sp.GetString()?.Trim().ToLowerInvariant() switch
                        {
                            "draw" => 1,
                            "speech" => 2,
                            "cloud" => 3,
                            _ => 0,
                        };
                    }
                    return AiToolResult.Ok(call, JsonSerializer.Serialize(new { ok = true, message = $"已打开设置（{tabKey}）" }, Json));
                }
                case "app_navigate_page":
                {
                    var pageKey = root.TryGetProperty("page", out var pp) ? pp.GetString()?.Trim().ToLowerInvariant() : "";
                    var navIndex = pageKey switch
                    {
                        "home" or "首页" => 0,
                        "rooms" or "房间" => 1,
                        "scenes" or "智能" => 2,
                        "hotkeys" or "快捷键" => 3,
                        "thirdparty" or "第三方" => 4,
                        _ => -1,
                    };
                    if (navIndex < 0) return AiToolResult.Fail(call, $"不支持的页面：{pageKey}");
                    ShowMain(main);
                    vm.SelectedNavIndex = navIndex;
                    return AiToolResult.Ok(call, JsonSerializer.Serialize(new { ok = true, message = $"已切换到 {pageKey} 页面" }, Json));
                }
                case "app_toggle_floating_xiaoai":
                {
                    if (!root.TryGetProperty("enabled", out var ep) || (ep.ValueKind != JsonValueKind.True && ep.ValueKind != JsonValueKind.False))
                        return AiToolResult.Fail(call, "缺少 enabled 布尔参数");
                    var on = ep.GetBoolean();
                    vm.ShowFloatingXiaoAi = on;
                    return AiToolResult.Ok(call, JsonSerializer.Serialize(new { ok = true, message = on ? "已开启小爱悬浮按钮" : "已关闭小爱悬浮按钮" }, Json));
                }
                case "app_show_main_window":
                {
                    var action = root.TryGetProperty("action", out var ap) ? ap.GetString()?.Trim().ToLowerInvariant() : "show";
                    if (action == "minimize")
                    {
                        main.WindowState = WindowState.Minimized;
                        return AiToolResult.Ok(call, JsonSerializer.Serialize(new { ok = true, message = "已最小化主界面" }, Json));
                    }
                    ShowMain(main);
                    return AiToolResult.Ok(call, JsonSerializer.Serialize(new { ok = true, message = "已显示主界面" }, Json));
                }
                default:
                    return AiToolResult.Fail(call, $"未知的软件操作工具：{call.Name}");
            }
        });
    }

    private static void ShowMain(MainWindow main)
    {
        if (!main.IsVisible) main.Show();
        if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
        try { main.Activate(); } catch { }
    }
}
