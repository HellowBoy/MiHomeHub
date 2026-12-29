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
/// 桌面「小爱同学」悬浮圆环：
/// - 长按 100ms 进入语音聆听（提前开麦避免吞首字），松开自动发送指令；
/// - 拖动阈值按 DPI 缩放（10 逻辑 dp），避免高分屏手抖误判拖动取消录音；
/// - 靠近屏幕边缘（≤ 48 逻辑 dp）自动缩小半透明停靠，悬停 / 拖动 / 聆听时恢复正常大小。
/// </summary>
public partial class XiaoAiFloatWindow : Window
{
    private const double DragThresholdDip = 8.0;
    private const double DragAfterHoldThresholdDip = 14.0;
    private const double EdgeDockThresholdDip = 48.0;
    private const int HoldDelayMs = 100;

    private DispatcherTimer? _holdTimer;
    private bool _pointerDown;
    private bool _dragging;
    private bool _holdTriggered;
    private bool _holdStartedListening;
    private bool _suppressHoverExpand;
    private PixelPoint _pressScreenPoint;
    private PixelPoint _windowStartPos;

    public XiaoAiFloatWindow()
    {
        InitializeComponent();

        AddHandler(PointerPressedEvent, OnRingPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnRingPointerMoved, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnRingPointerReleased, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerCaptureLostEvent, OnRingCaptureLost, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerEntered += (_, _) =>
        {
            if (_suppressHoverExpand || _pointerDown) return;
            RingHost.Classes.Set("docked", false);
        };
        PointerExited += (_, _) =>
        {
            _suppressHoverExpand = false;
            if (!_pointerDown && !_dragging)
                UpdateDockedState();
        };

        Opened += (_, _) =>
        {
            RestorePositionOrDefault();
            UpdateDockedState();
        };
    }

    private double CurrentScaling()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        return screen is null || screen.Scaling <= 0 ? 1.0 : screen.Scaling;
    }

    private void RestorePositionOrDefault()
    {
        var savedLeft = AppSettingsStore.FloatingXiaoAiLeft;
        var savedTop = AppSettingsStore.FloatingXiaoAiTop;
        var screen = Screens.Primary ?? Screens.All[0];
        if (screen is null) return;

        var work = screen.WorkingArea;
        var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
        var w = Math.Max(80, (int)Math.Ceiling(Width * scale));
        var h = Math.Max(80, (int)Math.Ceiling(Height * scale));

        int x, y;
        if (!double.IsNaN(savedLeft) && !double.IsNaN(savedTop)
            && IsOnAnyScreen((int)savedLeft, (int)savedTop, w, h))
        {
            x = (int)Math.Round(savedLeft);
            y = (int)Math.Round(savedTop);
        }
        else
        {
            var margin = (int)Math.Round(12 * scale);
            x = work.Right - w - margin;
            y = work.Bottom - h - margin;
        }

        Position = ClampToWorkArea(x, y, w, h);
    }

    private PixelPoint ClampToWorkArea(int x, int y, int w, int h)
    {
        var screen = Screens.ScreenFromPoint(new PixelPoint(x + w / 2, y + h / 2))
                     ?? Screens.ScreenFromWindow(this)
                     ?? Screens.Primary;
        if (screen is null) return new PixelPoint(x, y);
        var wa = screen.WorkingArea;
        var clampedX = Math.Clamp(x, wa.X, Math.Max(wa.X, wa.Right - w));
        var clampedY = Math.Clamp(y, wa.Y, Math.Max(wa.Y, wa.Bottom - h));
        return new PixelPoint(clampedX, clampedY);
    }

    private void UpdateDockedState()
    {
        if (_dragging)
        {
            RingHost.Classes.Set("docked", false);
            return;
        }

        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            RingHost.Classes.Set("docked", false);
            return;
        }

        var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
        var work = screen.WorkingArea;
        var w = (int)Math.Ceiling(Width * scale);
        var h = (int)Math.Ceiling(Height * scale);
        var threshold = (int)Math.Round(EdgeDockThresholdDip * scale);

        var distLeft = Position.X - work.X;
        var distRight = work.Right - (Position.X + w);
        var distTop = Position.Y - work.Y;
        var distBottom = work.Bottom - (Position.Y + h);

        var nearEdge = distLeft <= threshold || distRight <= threshold
                       || distTop <= threshold || distBottom <= threshold;
        RingHost.Classes.Set("docked", nearEdge);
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

    private void OnRingPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        CancelHoldTimer();
        _pointerDown = true;
        _dragging = false;
        _holdTriggered = false;
        _holdStartedListening = false;
        _pressScreenPoint = this.PointToScreen(e.GetPosition(this));
        _windowStartPos = Position;
        RingHost.Classes.Set("docked", false);
        e.Pointer.Capture(Ring);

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

    private void OnRingPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_pointerDown) return;

        var current = this.PointToScreen(e.GetPosition(this));
        var dx = current.X - _pressScreenPoint.X;
        var dy = current.Y - _pressScreenPoint.Y;
        var scale = CurrentScaling();
        var threshold = (_holdTriggered ? DragAfterHoldThresholdDip : DragThresholdDip) * scale;

        if (!_dragging)
        {
            if (Math.Abs(dx) < threshold && Math.Abs(dy) < threshold) return;
            _dragging = true;
            CancelHoldTimer();
            // 若刚刚已误触发语音监听，拖动时立即取消本次监听，避免边拖边发送
            if (_holdTriggered)
            {
                _holdTriggered = false;
                if (_holdStartedListening && DataContext is MainViewModel vm)
                    vm.CancelTitleBarVoiceHold();
                _holdStartedListening = false;
            }
        }

        var w = Math.Max(80, (int)Math.Ceiling(Width * scale));
        var h = Math.Max(80, (int)Math.Ceiling(Height * scale));
        Position = ClampToWorkArea(_windowStartPos.X + dx, _windowStartPos.Y + dy, w, h);
    }

    private void OnRingPointerReleased(object? sender, PointerReleasedEventArgs e)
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

        if (e.Pointer.Captured == Ring)
            e.Pointer.Capture(null);

        if (wasDragging)
        {
            AppSettingsStore.SetFloatingXiaoAiPosition(Position.X, Position.Y);
            // 松手瞬间指针仍在圆环内：立即按贴边状态缩小给用户确认反馈，等下次移出再移入才重新放大
            _suppressHoverExpand = true;
            UpdateDockedState();
            e.Handled = true;
            return;
        }

        UpdateDockedState();
        if (wasHold && started && DataContext is MainViewModel vm)
        {
            vm.EndTitleBarVoiceHold();
            e.Handled = true;
        }
    }

    private void OnRingCaptureLost(object? sender, PointerCaptureLostEventArgs e)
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

        UpdateDockedState();
    }

    private void CancelHoldTimer()
    {
        if (_holdTimer is null) return;
        _holdTimer.Stop();
        _holdTimer = null;
    }
}
