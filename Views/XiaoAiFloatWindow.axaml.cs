// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using MiHomeHub.Services;
using MiHomeHub.ViewModels;

namespace MiHomeHub.Views;

/// <summary>
/// 桌面「小爱同学」悬浮胶囊：长按 160ms 进入语音聆听，松开自动发送指令；
/// 拖动超过 6px 时移动位置并持久化到 app.json。样式与主界面标题栏小爱胶囊一致。
/// </summary>
public partial class XiaoAiFloatWindow : Window
{
    private const double DragThresholdPx = 6.0;
    private const int HoldDelayMs = 160;

    private DispatcherTimer? _holdTimer;
    private bool _pointerDown;
    private bool _dragging;
    private bool _holdTriggered;
    private bool _holdStartedListening;
    private PixelPoint _pressScreenPoint;
    private PixelPoint _windowStartPos;

    public XiaoAiFloatWindow()
    {
        InitializeComponent();

        AddHandler(PointerPressedEvent, OnPillPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnPillPointerMoved, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnPillPointerReleased, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerCaptureLostEvent, OnPillCaptureLost, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        Opened += (_, _) => RestorePositionOrDefault();
    }

    private void RestorePositionOrDefault()
    {
        var savedLeft = AppSettingsStore.FloatingXiaoAiLeft;
        var savedTop = AppSettingsStore.FloatingXiaoAiTop;
        var screen = Screens.Primary ?? Screens.All[0];
        if (screen is null) return;

        var work = screen.WorkingArea;
        var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
        var w = Math.Max(120, (int)Math.Ceiling(Bounds.Width * scale));
        var h = Math.Max(66, (int)Math.Ceiling(Bounds.Height * scale));

        int x, y;
        if (!double.IsNaN(savedLeft) && !double.IsNaN(savedTop)
            && IsOnAnyScreen((int)savedLeft, (int)savedTop, w, h))
        {
            x = (int)Math.Round(savedLeft);
            y = (int)Math.Round(savedTop);
        }
        else
        {
            var margin = (int)Math.Round(24 * scale);
            x = work.Right - w - margin;
            y = work.Bottom - h - margin;
        }

        Position = new PixelPoint(x, y);
    }

    private bool IsOnAnyScreen(int x, int y, int w, int h)
    {
        var rect = new PixelRect(x, y, w, h);
        foreach (var s in Screens.All)
        {
            if (s.WorkingArea.Intersects(rect))
                return true;
        }
        return false;
    }

    private void OnPillPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        CancelHoldTimer();
        _pointerDown = true;
        _dragging = false;
        _holdTriggered = false;
        _holdStartedListening = false;
        _pressScreenPoint = this.PointToScreen(e.GetPosition(this));
        _windowStartPos = Position;
        e.Pointer.Capture(Pill);

        _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(HoldDelayMs) };
        _holdTimer.Tick += (_, _) =>
        {
            CancelHoldTimer();
            if (!_pointerDown || _dragging) return;
            _holdTriggered = true;
            if (DataContext is MainViewModel vm)
                _holdStartedListening = vm.BeginTitleBarVoiceHold();
        };
        _holdTimer.Start();
    }

    private void OnPillPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_pointerDown || _holdTriggered) return;

        var current = this.PointToScreen(e.GetPosition(this));
        var dx = current.X - _pressScreenPoint.X;
        var dy = current.Y - _pressScreenPoint.Y;

        if (!_dragging)
        {
            if (Math.Abs(dx) < DragThresholdPx && Math.Abs(dy) < DragThresholdPx) return;
            _dragging = true;
            CancelHoldTimer();
        }

        Position = new PixelPoint(_windowStartPos.X + dx, _windowStartPos.Y + dy);
    }

    private void OnPillPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_pointerDown) return;

        CancelHoldTimer();
        var wasDragging = _dragging;
        var wasHold = _holdTriggered;
        var started = _holdStartedListening;

        _pointerDown = false;
        _dragging = false;
        _holdTriggered = false;
        _holdStartedListening = false;

        if (e.Pointer.Captured == Pill)
            e.Pointer.Capture(null);

        if (wasDragging)
        {
            AppSettingsStore.SetFloatingXiaoAiPosition(Position.X, Position.Y);
            e.Handled = true;
            return;
        }

        if (wasHold && started && DataContext is MainViewModel vm)
        {
            vm.EndTitleBarVoiceHold();
            e.Handled = true;
        }
    }

    private void OnPillCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (!_pointerDown) return;

        CancelHoldTimer();
        var wasDragging = _dragging;
        var started = _holdStartedListening;

        _pointerDown = false;
        _dragging = false;
        _holdTriggered = false;
        _holdStartedListening = false;

        if (wasDragging)
            AppSettingsStore.SetFloatingXiaoAiPosition(Position.X, Position.Y);
        else if (started && DataContext is MainViewModel vm)
            vm.EndTitleBarVoiceHold();
    }

    private void CancelHoldTimer()
    {
        if (_holdTimer is null) return;
        _holdTimer.Stop();
        _holdTimer = null;
    }
}
