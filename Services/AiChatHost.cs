// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy (modifications)
// SPDX-License-Identifier: GPL-3.0-only

using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using MiHomeHub.ViewModels;
using MiHomeHub.Views;

namespace MiHomeHub.Services;

/// <summary>
/// AI 面板的宿主：全局只留一个窗口，关闭时隐藏复用以消除重复构建 3,300+ 行 XAML 与材质挂载卡顿；
/// 仅在退出应用或关闭开发模式时真正销毁窗口。
/// 窗口是独立的顶层窗（不挂 Owner），在任务栏有自己的一格。
/// </summary>
public static class AiChatHost
{
    private static AiChatWindow? _window;

    public static bool IsOpen => _window is { IsVisible: true };

    public static void Open(AiChatVm vm)
    {
        if (_window == null)
        {
            _window = new AiChatWindow(vm);
            _window.Closed += (_, _) => _window = null;
        }

        _window.ShowPanel();
    }

    /// <summary>彻底关闭并释放 AI 面板（关闭开发模式或退出应用时调用）。</summary>
    public static void Close()
    {
        var w = _window;
        _window = null;
        w?.ForceClose();
    }
}
