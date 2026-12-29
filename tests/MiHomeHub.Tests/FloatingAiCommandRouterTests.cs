// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Nodes;
using MiHomeHub.Services;
using Xunit;

namespace MiHomeHub.Tests;

public class FloatingAiCommandRouterTests
{
    [Theory]
    [InlineData("打开监控大屏", "app_open_panel", "camera_wall", true)]
    [InlineData("关闭监控大屏", "app_open_panel", "camera_wall", false)]
    [InlineData("打开消息中心", "app_open_panel", "alerts", true)]
    [InlineData("关闭消息中心", "app_open_panel", "alerts", false)]
    [InlineData("关闭运行日志", "app_open_panel", "log", false)]
    public void PanelCommands_RouteDirectly(string text, string expectedTool, string expectedPanel, bool expectedOpen)
    {
        var cmd = FloatingAiCommandRouter.TryMatch(text);
        Assert.NotNull(cmd);
        Assert.Equal(expectedTool, cmd!.ToolName);
        var args = JsonNode.Parse(cmd.ArgumentsJson)!.AsObject();
        Assert.Equal(expectedPanel, args["panel"]!.GetValue<string>());
        Assert.Equal(expectedOpen, args["open"]!.GetValue<bool>());
    }

    [Theory]
    [InlineData("切换深色主题", "dark")]
    [InlineData("切换到浅色主题", "light")]
    [InlineData("换成毛玻璃模式", "glass")]
    public void ThemeCommands_RouteDirectly(string text, string expectedTheme)
    {
        var cmd = FloatingAiCommandRouter.TryMatch(text);
        Assert.NotNull(cmd);
        Assert.Equal("app_switch_theme", cmd!.ToolName);
        Assert.Equal(expectedTheme, JsonNode.Parse(cmd.ArgumentsJson)!["theme"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("打开设置", "app_open_settings")]
    [InlineData("打开摄像头设置", "app_open_settings")]
    [InlineData("关闭设置", "app_open_settings")]
    [InlineData("关闭悬浮窗", "app_toggle_floating_xiaoai")]
    [InlineData("打开桌面组件", "app_toggle_desktop_widgets")]
    [InlineData("最小化主界面", "app_show_main_window")]
    [InlineData("显示主界面", "app_show_main_window")]
    [InlineData("切换到房间页面", "app_navigate_page")]
    [InlineData("刷新设备", "app_refresh_devices")]
    public void MiscAppCommands_RouteDirectly(string text, string expectedTool)
    {
        var cmd = FloatingAiCommandRouter.TryMatch(text);
        Assert.NotNull(cmd);
        Assert.Equal(expectedTool, cmd!.ToolName);
    }

    [Theory]
    [InlineData("现在哪些灯开着")]
    [InlineData("打开客厅灯")]
    [InlineData("为什么监控大屏打不开")]
    [InlineData("怎么切换深色主题？")]
    [InlineData("帮我创建一个晚安场景")]
    public void ConversationalOrDeviceCommands_FallbackToAiChat(string text)
    {
        Assert.Null(FloatingAiCommandRouter.TryMatch(text));
    }
}
