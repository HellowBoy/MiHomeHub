// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace MiHomeHub.Services;

public sealed record DirectAppCommand(string ToolName, string ArgumentsJson);

/// <summary>
/// 悬浮窗上滑指令的本地快速分流器：
/// 对明确、无歧义的本软件界面/MCP 控制指令（如开关监控大屏、切主题、开/关设置、切页面、刷新、最小化），
/// 直接映射到对应 <c>app_*</c> 工具静默执行，不再无谓弹出 AI 小爱管家窗口；
/// 涉及问答、设备查询、复杂控制或多步场景的指令返回 null，交给 AI 小爱管家处理。
/// </summary>
public static partial class FloatingAiCommandRouter
{
    public static DirectAppCommand? TryMatch(string? rawText)
    {
        var text = (rawText ?? "").Trim().Trim('。', '！', '，', '、', '.', '!', ',', ' ');
        if (text.Length == 0 || text.Length > 24) return null;

        // 带疑问语义的句子一律交给 AI 管家回答，不按直连命令拦截
        if (QuestionHintRegex().IsMatch(text)) return null;

        // 1. 监控大屏 / 常用面板
        if (OpenPrefixRegex().IsMatch(text))
        {
            if (text.Contains("监控大屏", StringComparison.Ordinal) || text.Contains("监控墙", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "camera_wall", ["open"] = true });
            if (text.Contains("灯光清单", StringComparison.Ordinal) || text.Contains("全屋灯光", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "lights", ["open"] = true });
            if (text.Contains("窗帘清单", StringComparison.Ordinal) || text.Contains("全屋窗帘", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "curtains", ["open"] = true });
            if (text.Contains("空调清单", StringComparison.Ordinal) || text.Contains("全屋空调", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "ac", ["open"] = true });
            if (text.Contains("离线设备", StringComparison.Ordinal) || text.Contains("离线清单", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "offline", ["open"] = true });
            if (text.Contains("环境详情", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "env_detail", ["open"] = true });
            if (text.Contains("消息中心", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "alerts", ["open"] = true });
            if (text.Contains("音乐面板", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "music", ["open"] = true });
            if (text.Contains("运行日志", StringComparison.Ordinal) || text.EndsWith("日志", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "log", ["open"] = true });
        }

        if (ClosePrefixRegex().IsMatch(text))
        {
            if (text.Contains("所有弹层", StringComparison.Ordinal) || text.Contains("所有弹窗", StringComparison.Ordinal)
                || text.Contains("全部弹层", StringComparison.Ordinal) || text.Contains("全部弹窗", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "close_all" });
            if (text.Contains("监控大屏", StringComparison.Ordinal) || text.Contains("监控墙", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "camera_wall", ["open"] = false });
            if (text.Contains("环境详情", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "env_detail", ["open"] = false });
            if (text.Contains("消息中心", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "alerts", ["open"] = false });
            if (text.Contains("音乐面板", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "music", ["open"] = false });
            if (text.Contains("运行日志", StringComparison.Ordinal) || text.EndsWith("日志", StringComparison.Ordinal))
                return Make("app_open_panel", new JsonObject { ["panel"] = "log", ["open"] = false });
            if (text.Contains("设置", StringComparison.Ordinal))
                return Make("app_open_settings", new JsonObject { ["open"] = false });
            if (text.Contains("悬浮", StringComparison.Ordinal))
                return Make("app_toggle_floating_xiaoai", new JsonObject { ["enabled"] = false });
            if (text.Contains("桌面组件", StringComparison.Ordinal) || text.Contains("桌面卡片", StringComparison.Ordinal))
                return Make("app_toggle_desktop_widgets", new JsonObject { ["enabled"] = false });
        }

        // 2. 开关设置与悬浮窗/桌面组件
        if (OpenPrefixRegex().IsMatch(text))
        {
            if (text.Contains("悬浮", StringComparison.Ordinal))
                return Make("app_toggle_floating_xiaoai", new JsonObject { ["enabled"] = true });
            if (text.Contains("桌面组件", StringComparison.Ordinal) || text.Contains("桌面卡片", StringComparison.Ordinal))
                return Make("app_toggle_desktop_widgets", new JsonObject { ["enabled"] = true });

            if (text.Contains("设置", StringComparison.Ordinal))
            {
                var tab = text switch
                {
                    var s when s.Contains("设备", StringComparison.Ordinal) => "device",
                    var s when s.Contains("摄像头", StringComparison.Ordinal) => "camera",
                    var s when s.Contains("外观", StringComparison.Ordinal) => "appearance",
                    var s when s.Contains("桌面", StringComparison.Ordinal) => "desktop",
                    var s when s.Contains("AI", StringComparison.OrdinalIgnoreCase) => "ai",
                    var s when s.Contains("关于", StringComparison.Ordinal) => "about",
                    _ => "general",
                };
                return Make("app_open_settings", new JsonObject { ["open"] = true, ["tab"] = tab });
            }
        }

        // 3. 主题切换
        if (ThemeSwitchRegex().IsMatch(text))
        {
            if (text.Contains("深色", StringComparison.Ordinal))
                return Make("app_switch_theme", new JsonObject { ["theme"] = "dark" });
            if (text.Contains("浅色", StringComparison.Ordinal))
                return Make("app_switch_theme", new JsonObject { ["theme"] = "light" });
            if (text.Contains("毛玻璃", StringComparison.Ordinal) || text.Contains("透明", StringComparison.Ordinal))
                return Make("app_switch_theme", new JsonObject { ["theme"] = "glass" });
        }

        // 4. 主窗口显示/最小化
        if (MinimizeMainRegex().IsMatch(text))
            return Make("app_show_main_window", new JsonObject { ["action"] = "minimize" });
        if (ShowMainRegex().IsMatch(text))
            return Make("app_show_main_window", new JsonObject { ["action"] = "show" });

        // 5. 左侧导航页
        var navMatch = NavigatePageRegex().Match(text);
        if (navMatch.Success)
        {
            var page = navMatch.Groups[1].Value switch
            {
                "首页" => "home",
                "房间" => "rooms",
                "智能" or "场景" => "scenes",
                "快捷键" => "hotkeys",
                "第三方" => "thirdparty",
                _ => "",
            };
            if (page.Length > 0)
                return Make("app_navigate_page", new JsonObject { ["page"] = page });
        }

        // 6. 刷新设备
        if (RefreshRegex().IsMatch(text))
            return Make("app_refresh_devices", new JsonObject());

        return null;
    }

    private static DirectAppCommand Make(string toolName, JsonObject args) =>
        new(toolName, args.ToJsonString());

    [GeneratedRegex(@"[?？]|什么|怎么|为什么|哪些|哪台|哪个|几台|多少|吗$|呢$|是不是|有没有|能否|可以吗")]
    private static partial Regex QuestionHintRegex();

    [GeneratedRegex(@"^(打开|开启|显示|进入|看|看看|调出)")]
    private static partial Regex OpenPrefixRegex();

    [GeneratedRegex(@"^(关闭|关掉|收起|隐藏|退出)")]
    private static partial Regex ClosePrefixRegex();

    [GeneratedRegex(@"(切换|换成|换为|改为|改成|打开|开启).*(深色|浅色|毛玻璃|透明)(主题|模式)?$")]
    private static partial Regex ThemeSwitchRegex();

    [GeneratedRegex(@"^(最小化|隐藏)(主界面|主窗口|窗口|软件)?$")]
    private static partial Regex MinimizeMainRegex();

    [GeneratedRegex(@"^(显示|还原|打开|唤起)(主界面|主窗口|软件)$")]
    private static partial Regex ShowMainRegex();

    [GeneratedRegex(@"^(?:切换|切到|切换到|跳转到|进入|打开)(首页|房间|智能|场景|快捷键|第三方)(?:页|页面)?$")]
    private static partial Regex NavigatePageRegex();

    [GeneratedRegex(@"^(刷新|重新拉取|同步)(一下)?(设备|状态|列表)?$")]
    private static partial Regex RefreshRegex();
}
