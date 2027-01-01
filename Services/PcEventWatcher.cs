// Copyright (C) 2026 Feiyu
// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;

namespace MiHomeHub.Services;

/// <summary>电脑状态变化事件，用于触发米家场景联动。</summary>
public enum PcEventKind
{
    Lock,
    Unlock,
    Suspend,
    Resume,
    Startup,
}

/// <summary>
/// 监听 Windows 锁屏 / 解锁 / 休眠 / 唤醒消息（零额外 NuGet 依赖，纯 OS 推送无轮询）。
/// 非 Windows 平台为空实现。
/// </summary>
public sealed class PcEventWatcher : IDisposable
{
    private readonly Action<PcEventKind> _onEvent;
    private readonly TopLevel? _owner;
    private readonly IntPtr _hwnd;
    private readonly Win32Properties.CustomWndProcHookCallback? _hook;
    private bool _wtsRegistered;
    private bool _disposed;

    private const uint WM_WTSSESSION_CHANGE = 0x02B1;
    private const uint WM_POWERBROADCAST = 0x0218;
    private const int NOTIFY_FOR_THIS_SESSION = 0;

    private const int WTS_SESSION_LOCK = 7;
    private const int WTS_SESSION_UNLOCK = 8;

    private const int PBT_APMSUSPEND = 4;
    private const int PBT_APMRESUMEAUTOMATIC = 18;

    public PcEventWatcher(TopLevel owner, Action<PcEventKind> onEvent)
    {
        _onEvent = onEvent ?? throw new ArgumentNullException(nameof(onEvent));
        if (!OperatingSystem.IsWindows()) return;

        var handle = owner.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (handle == IntPtr.Zero) return;

        _owner = owner;
        _hwnd = handle;
        _hook = OnWndProc;
        Win32Properties.AddWndProcHookCallback(owner, _hook);

        try
        {
            _wtsRegistered = WTSRegisterSessionNotification(_hwnd, NOTIFY_FOR_THIS_SESSION);
        }
        catch (Exception ex)
        {
            DesktopLog.Write($"[PcLinkage] WTSRegisterSessionNotification 失败：{ex.Message}");
        }
    }

    private IntPtr OnWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (_disposed) return IntPtr.Zero;

        PcEventKind? kind = null;
        if (msg == WM_WTSSESSION_CHANGE)
        {
            kind = wParam.ToInt32() switch
            {
                WTS_SESSION_LOCK => PcEventKind.Lock,
                WTS_SESSION_UNLOCK => PcEventKind.Unlock,
                _ => null,
            };
        }
        else if (msg == WM_POWERBROADCAST)
        {
            kind = wParam.ToInt32() switch
            {
                PBT_APMSUSPEND => PcEventKind.Suspend,
                PBT_APMRESUMEAUTOMATIC => PcEventKind.Resume,
                _ => null,
            };
        }

        if (kind is { } k)
            Dispatcher.UIThread.Post(() => { if (!_disposed) _onEvent(k); });

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (!OperatingSystem.IsWindows()) return;

        try
        {
            if (_wtsRegistered && _hwnd != IntPtr.Zero)
                WTSUnRegisterSessionNotification(_hwnd);
        }
        catch { /* 退出收尾忽略 */ }

        if (_owner is not null && _hook is not null)
        {
            try { Win32Properties.RemoveWndProcHookCallback(_owner, _hook); }
            catch { /* 退出收尾忽略 */ }
        }
    }

    [DllImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSRegisterSessionNotification(IntPtr hWnd, int dwFlags);

    [DllImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSUnRegisterSessionNotification(IntPtr hWnd);
}
