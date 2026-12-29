// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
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
    /// <summary>直接操作 MiHomeHub 本软件界面的低风险工具集：状态查询、切主题、开设置、切页面/房间、开关悬浮球与桌面组件、面板/设备详情、刷新、通知时长。</summary>
    private static readonly AiToolSpec[] AppToolSpecs =
    [
        new("app_get_ui_state", "读取 MiHomeHub 本软件当前的界面状态：主题、当前页面、搜索词、主窗口显示/最小化、设置窗与分栏、悬浮球开关、桌面组件开关、小爱通知显示时长、已打开的面板和设备详情。",
            """
            {"type":"object","properties":{}}
            """),
        new("app_switch_theme", "切换本软件（MiHomeHub）的界面主题：dark 深色 / light 浅色 / glass 毛玻璃。",
            """
            {"type":"object","properties":{"theme":{"type":"string","enum":["dark","light","glass"],"description":"目标主题"}},"required":["theme"]}
            """),
        new("app_open_settings", "打开或关闭本软件的设置窗口，打开时可选跳转到指定分栏。tab 可选：general 通用、device 设备、camera 摄像头、appearance 外观、desktop 桌面组件、ai AI 配置、about 关于。",
            """
            {"type":"object","properties":{"open":{"type":"boolean","description":"true 打开（默认），false 关闭"},"tab":{"type":"string","enum":["general","device","camera","appearance","desktop","ai","about"],"description":"设置分栏，默认 general"},"ai_section":{"type":"string","enum":["chat","draw","speech","cloud"],"description":"仅 tab=ai 时有效：对话模型 / 绘画模型 / 语音识别 / 云端服务"}}}
            """),
        new("app_navigate_page", "切换本软件主界面左侧导航页：home 首页、rooms 房间、scenes 智能、hotkeys 快捷键、thirdparty 第三方。切到 rooms 时可传 room（如 全部、客厅）；也可选传 search 设置搜索过滤词。同时把主窗口显示出来。",
            """
            {"type":"object","properties":{"page":{"type":"string","enum":["home","rooms","scenes","hotkeys","thirdparty"],"description":"目标页面"},"room":{"type":"string","description":"仅 page=rooms 时可选：房间名，如 全部、客厅、卧室"},"search":{"type":"string","description":"可选：填入当前页面的搜索框过滤（传空字符串可清空）"}},"required":["page"]}
            """),
        new("app_toggle_floating_xiaoai", "开启或关闭桌面「小爱同学」悬浮圆环按钮。",
            """
            {"type":"object","properties":{"enabled":{"type":"boolean","description":"true 开启，false 关闭"}},"required":["enabled"]}
            """),
        new("app_toggle_desktop_widgets", "开启或关闭桌面组件（桌面上的设备小卡片）。",
            """
            {"type":"object","properties":{"enabled":{"type":"boolean","description":"true 开启，false 关闭"}},"required":["enabled"]}
            """),
        new("app_show_main_window", "显示/还原或最小化本软件主界面窗口。",
            """
            {"type":"object","properties":{"action":{"type":"string","enum":["show","minimize"],"description":"show 显示主界面，minimize 最小化"}},"required":["action"]}
            """),
        new("app_open_panel", "打开或关闭本软件常用面板/弹层：camera_wall 监控大屏、lights 全屋灯光清单、curtains 全屋窗帘清单、ac 全屋空调清单、offline 离线设备清单、env_detail 环境详情、alerts 消息中心、music 音乐面板、log 运行日志、support 赞赏支持、close_all 关闭所有弹层。",
            """
            {"type":"object","properties":{"panel":{"type":"string","enum":["camera_wall","lights","curtains","ac","offline","env_detail","alerts","music","log","support","close_all"],"description":"目标面板"},"open":{"type":"boolean","description":"true 打开（默认），false 关闭；close_all 固定为关闭全部"}},"required":["panel"]}
            """),
        new("app_open_device", "在本软件里打开指定设备的详情抽屉（如查看摄像头画面、调节灯/空调参数）。name 用设备名或「房间+设备名」。",
            """
            {"type":"object","properties":{"name":{"type":"string","description":"设备名"}},"required":["name"]}
            """),
        new("app_refresh_devices", "立即在本软件中刷新设备列表与最新状态（相当于点主界面右上角刷新按钮）。",
            """
            {"type":"object","properties":{}}
            """),
        new("app_set_voice_toast_duration", "设置「小爱同学」语音控制消息通知的显示时间：mode 为 follow（跟随通用设置）/ manual（手动关闭不自动消失）/ custom（自定义秒数，需传 seconds）。",
            """
            {"type":"object","properties":{"mode":{"type":"string","enum":["follow","manual","custom"],"description":"follow 跟随通用 / manual 常驻手动关闭 / custom 自定义秒数"},"seconds":{"type":"integer","minimum":1,"maximum":3600,"description":"仅 mode=custom 时有效：自动消失秒数（1~3600）"}},"required":["mode"]}
            """),
    ];

    // 单一事实源：工具名集合直接从 AppToolSpecs 派生，避免新增工具时多处漏改
    private static readonly HashSet<string> AppToolNames =
        AppToolSpecs.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);

    internal static bool IsAppTool(string name) => AppToolNames.Contains(name);

    private static async Task<AiToolResult> ExecuteAppToolAsync(AiToolCall call, AiToolContext ctx)
    {
        return await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var main = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow as MainWindow;
            if (main?.DataContext is not MainViewModel vm)
                return AiToolResult.Fail(call, "主窗口尚未就绪，暂时无法操作软件界面");

            var args = ParseArgs(call.ArgumentsJson);

            switch (call.Name)
            {
                case "app_get_ui_state":
                    return OkApp(call, new JsonObject
                    {
                        ["ok"] = true,
                        ["theme"] = vm.ThemeMode switch
                        {
                            ThemeMode.Dark => "dark",
                            ThemeMode.Light => "light",
                            _ => "glass",
                        },
                        ["glassSupported"] = GlassBrushScope.IsSupported,
                        ["page"] = vm.SelectedNavIndex switch
                        {
                            0 => "home",
                            1 => "rooms",
                            2 => "scenes",
                            3 => "hotkeys",
                            4 => "thirdparty",
                            _ => vm.SelectedNavIndex.ToString(),
                        },
                        ["searchText"] = vm.SearchText ?? "",
                        ["mainWindowVisible"] = main.IsVisible,
                        ["mainWindowState"] = main.WindowState.ToString(),
                        ["settingsOpen"] = vm.IsSettingsOpen,
                        ["settingsTab"] = vm.SettingsTab switch
                        {
                            1 => "device",
                            2 => "camera",
                            3 => "appearance",
                            4 => "desktop",
                            5 => "ai",
                            6 => "about",
                            _ => "general",
                        },
                        ["floatingXiaoAi"] = vm.ShowFloatingXiaoAi,
                        ["desktopWidgets"] = vm.DesktopWidgetsEnabled,
                        ["drawerOpen"] = vm.IsDrawerOpen,
                        ["drawerDevice"] = vm.DrawerDevice?.Name ?? "",
                        ["currentHome"] = vm.SelectedHome?.Name ?? "",
                        ["voiceSpeaker"] = vm.VoiceSpeakerOptions.FirstOrDefault(o => Equals(o.Value, vm.SelectedVoiceSpeakerValue))?.Label ?? "",
                        ["hasVoiceSpeaker"] = vm.HasVoiceSpeaker,
                        ["cameraWallOpen"] = CameraWallHost.IsOpen,
                        ["statListOpen"] = vm.IsStatListOpen,
                        ["alertCenterOpen"] = vm.IsAlertCenterOpen,
                        ["musicOpen"] = vm.IsMusicOpen,
                        ["logOpen"] = vm.IsLogOpen,
                        ["envDetailOpen"] = vm.IsEnvDetailOpen,
                        ["voiceToastMode"] = AppSettingsStore.VoiceToastDismissSeconds switch
                        {
                            AppSettingsStore.VoiceToastDismissFollow => "follow",
                            0 => "manual",
                            _ => "custom",
                        },
                        ["voiceToastEffectiveSeconds"] = AppSettingsStore.EffectiveVoiceToastDismissSeconds,
                    });

                case "app_switch_theme":
                {
                    var raw = ReadString(args, "theme").ToLowerInvariant();
                    var mode = raw switch
                    {
                        "dark" or "深色" => ThemeMode.Dark,
                        "light" or "浅色" => ThemeMode.Light,
                        "glass" or "毛玻璃" => ThemeMode.Glass,
                        _ => (ThemeMode?)null,
                    };
                    if (mode is null) return AiToolResult.Fail(call, $"不支持的主题：{raw}");
                    if (mode == ThemeMode.Glass && !GlassBrushScope.IsSupported)
                        return AiToolResult.Fail(call, "当前系统不支持毛玻璃主题，只能切换深色或浅色");
                    vm.ThemeMode = mode.Value;
                    var label = mode.Value switch
                    {
                        ThemeMode.Dark => "深色",
                        ThemeMode.Light => "浅色",
                        _ => "毛玻璃",
                    };
                    return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = $"已切换到{label}主题" });
                }

                case "app_open_settings":
                {
                    var open = !TryReadBool(args, "open", out var explicitOpen) || explicitOpen;
                    if (!open)
                    {
                        vm.IsSettingsOpen = false;
                        return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = "已关闭设置" });
                    }
                    var tabKey = ReadString(args, "tab").ToLowerInvariant();
                    if (tabKey.Length == 0) tabKey = "general";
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
                    if (tabIndex == 5 && !vm.DeveloperEntriesVisible)
                        return AiToolResult.Fail(call, "当前未开启开发者模式，无法打开 AI 设置分栏");
                    ShowMain(main);
                    vm.IsSettingsOpen = true;
                    vm.SettingsTab = tabIndex;
                    if (tabIndex == 5)
                    {
                        var sec = ReadString(args, "ai_section").ToLowerInvariant();
                        if (sec.Length > 0)
                        {
                            vm.AiSettingsSection = sec switch
                            {
                                "draw" => 1,
                                "speech" => 2,
                                "cloud" => 3,
                                _ => 0,
                            };
                        }
                    }
                    return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = $"已打开设置（{tabKey}）" });
                }

                case "app_navigate_page":
                {
                    var pageKey = ReadString(args, "page").ToLowerInvariant();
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
                    if (navIndex == 4 && !vm.DeveloperEntriesVisible)
                        return AiToolResult.Fail(call, "当前未开启开发者模式，无法打开第三方页面");

                    ShowMain(main);
                    var roomName = ReadString(args, "room");
                    if (navIndex == 1 && roomName.Length > 0)
                    {
                        if (roomName is "全部" or "all" or "All")
                        {
                            vm.ShowAllDevices();
                        }
                        else
                        {
                            var chip = vm.Rooms.FirstOrDefault(r => string.Equals(r.Name, roomName, StringComparison.OrdinalIgnoreCase))
                                ?? vm.Rooms.FirstOrDefault(r => r.Name.Contains(roomName, StringComparison.OrdinalIgnoreCase));
                            if (chip is null)
                            {
                                var avail = string.Join("、", vm.Rooms.Select(r => r.Name).Take(20));
                                return AiToolResult.Fail(call, $"没找到房间「{roomName}」。可选：{avail}");
                            }
                            vm.PickRoomCommand.Execute(chip);
                        }
                    }
                    else
                    {
                        vm.SelectedNavIndex = navIndex;
                    }

                    if (args.ContainsKey("search"))
                    {
                        vm.SearchText = ReadString(args, "search");
                    }

                    var msg = navIndex == 1 && roomName.Length > 0
                        ? $"已切换到房间「{roomName}」"
                        : $"已切换到 {pageKey} 页面";
                    return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = msg });
                }

                case "app_toggle_floating_xiaoai":
                {
                    if (!TryReadBool(args, "enabled", out var on))
                        return AiToolResult.Fail(call, "缺少 enabled 布尔参数");
                    vm.ShowFloatingXiaoAi = on;
                    return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = on ? "已开启小爱悬浮按钮" : "已关闭小爱悬浮按钮" });
                }

                case "app_toggle_desktop_widgets":
                {
                    if (!TryReadBool(args, "enabled", out var on))
                        return AiToolResult.Fail(call, "缺少 enabled 布尔参数");
                    vm.DesktopWidgetsEnabled = on;
                    return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = on ? "已开启桌面组件" : "已关闭桌面组件" });
                }

                case "app_show_main_window":
                {
                    var action = ReadString(args, "action").ToLowerInvariant();
                    if (action == "minimize")
                    {
                        main.WindowState = WindowState.Minimized;
                        return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = "已最小化主界面" });
                    }
                    ShowMain(main);
                    return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = "已显示主界面" });
                }

                case "app_open_panel":
                {
                    var panel = ReadString(args, "panel").ToLowerInvariant();
                    var open = !TryReadBool(args, "open", out var explicitOpen) || explicitOpen;
                    if (panel == "close_all")
                    {
                        vm.CloseOverlaysCommand.Execute(null);
                        CameraWallHost.Close();
                        return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = "已收起所有弹层与监控大屏" });
                    }

                    // 监控大屏是独立窗口：打开时不主动拉起主窗口，避免遮挡桌面；关闭时直接关大屏窗口
                    if (panel == "camera_wall")
                    {
                        if (!open)
                        {
                            var closed = CameraWallHost.Close();
                            vm.CloseStatListCommand.Execute(null);
                            return OkApp(call, new JsonObject
                            {
                                ["ok"] = true,
                                ["message"] = closed ? "已关闭监控大屏" : "监控大屏当前未打开",
                            });
                        }
                        if (vm.CamerasForWall.Count == 0)
                            ShowMain(main);
                        vm.OpenCameraListCommand.Execute(null);
                        return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = "已打开监控大屏" });
                    }

                    if (open) ShowMain(main);
                    switch (panel)
                    {
                        case "lights":
                            if (open) vm.OpenLightListCommand.Execute(null); else vm.CloseStatListCommand.Execute(null);
                            return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = open ? "已打开全屋灯光清单" : "已关闭统计清单" });
                        case "curtains":
                            if (open) vm.OpenCurtainListCommand.Execute(null); else vm.CloseStatListCommand.Execute(null);
                            return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = open ? "已打开全屋窗帘清单" : "已关闭统计清单" });
                        case "ac":
                            if (open) vm.OpenAcListCommand.Execute(null); else vm.CloseStatListCommand.Execute(null);
                            return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = open ? "已打开全屋空调清单" : "已关闭统计清单" });
                        case "offline":
                            if (open) vm.OpenOfflineListCommand.Execute(null); else vm.CloseStatListCommand.Execute(null);
                            return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = open ? "已打开离线设备清单" : "已关闭统计清单" });
                        case "env_detail":
                            vm.IsEnvDetailOpen = open;
                            return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = open ? "已打开环境详情" : "已关闭环境详情" });
                        case "alerts":
                            vm.IsAlertCenterOpen = open;
                            return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = open ? "已打开消息中心" : "已关闭消息中心" });
                        case "music":
                            vm.IsMusicOpen = open;
                            return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = open ? "已打开音乐面板" : "已关闭音乐面板" });
                        case "log":
                            vm.IsLogOpen = open;
                            return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = open ? "已打开运行日志" : "已关闭运行日志" });
                        case "support":
                            vm.IsSupportOpen = open;
                            return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = open ? "已打开赞赏支持" : "已关闭赞赏支持" });
                        default:
                            return AiToolResult.Fail(call, $"不支持的面板：{panel}");
                    }
                }

                case "app_open_device":
                {
                    var name = ReadString(args, "name");
                    if (name.Length == 0) return AiToolResult.Fail(call, "缺少 name 参数");
                    var matches = MatchByName(ctx.Snapshot.Devices, name);
                    if (matches.Count == 0)
                        return AiToolResult.Fail(call, $"没找到设备「{name}」，先用 list_devices 查看设备名");
                    if (matches.Count > 1)
                    {
                        var candidates = string.Join("、", matches.Take(8).Select(d =>
                            string.IsNullOrWhiteSpace(d.RoomName) ? d.Name : $"{d.RoomName}{d.Name}"));
                        return AiToolResult.Fail(call, $"「{name}」匹配到多台设备：{candidates}，请确认要打开哪一台");
                    }
                    ShowMain(main);
                    vm.OpenDrawerCommand.Execute(matches[0]);
                    return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = $"已打开「{matches[0].Name}」详情" });
                }

                case "app_refresh_devices":
                {
                    if (!vm.LoadDevicesCommand.CanExecute(null))
                        return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = "当前正在刷新设备，请稍候" });
                    vm.LoadDevicesCommand.Execute(null);
                    return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = "已开始刷新设备与状态" });
                }

                case "app_set_voice_toast_duration":
                {
                    var mode = ReadString(args, "mode").ToLowerInvariant();
                    switch (mode)
                    {
                        case "follow":
                            vm.VoiceToastDismissSeconds = AppSettingsStore.VoiceToastDismissFollow;
                            return OkApp(call, new JsonObject
                            {
                                ["ok"] = true,
                                ["message"] = $"已将小爱通知时长设为跟随通用设置（当前生效 {AppSettingsStore.EffectiveVoiceToastDismissSeconds} 秒）",
                            });
                        case "manual":
                            vm.VoiceToastDismissSeconds = 0;
                            return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = "已将小爱通知设为手动关闭（不自动消失）" });
                        case "custom":
                            if (!TryReadInt(args, "seconds", out var seconds))
                                return AiToolResult.Fail(call, "mode=custom 时需要提供 seconds 整数参数（1~3600）");
                            seconds = Math.Clamp(seconds, 1, 3600);
                            vm.VoiceToastDismissCustomSeconds = seconds;
                            vm.VoiceToastDismissSeconds = AppSettingsStore.DismissCustom;
                            return OkApp(call, new JsonObject { ["ok"] = true, ["message"] = $"已将小爱通知显示时间设为 {seconds} 秒" });
                        default:
                            return AiToolResult.Fail(call, $"不支持的 mode：{mode}，请使用 follow / manual / custom");
                    }
                }

                default:
                    return AiToolResult.Fail(call, $"未知的软件操作工具：{call.Name}");
            }
        });
    }

    private static AiToolResult OkApp(AiToolCall call, JsonObject payload)
        => new(call.Id, call.Name, true, payload.ToJsonString(Json));

    private static bool TryReadBool(JsonObject args, string name, out bool value)
    {
        value = false;
        if (!args.TryGetPropertyValue(name, out var node) || node is not JsonValue jsonVal)
            return false;
        return jsonVal.TryGetValue(out value);
    }

    private static bool TryReadInt(JsonObject args, string name, out int value)
    {
        value = 0;
        if (!args.TryGetPropertyValue(name, out var node) || node is not JsonValue jsonVal)
            return false;
        if (jsonVal.TryGetValue(out value)) return true;
        if (jsonVal.TryGetValue<double>(out var d) && double.IsFinite(d))
        {
            value = (int)Math.Round(d);
            return true;
        }
        return false;
    }

    private static void ShowMain(MainWindow main)
    {
        if (!main.IsVisible) main.Show();
        if (main.WindowState == WindowState.Minimized) main.WindowState = WindowState.Normal;
        try { main.Activate(); } catch { }
    }
}
