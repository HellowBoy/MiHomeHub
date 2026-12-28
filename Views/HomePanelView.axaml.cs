// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MiHomeHub.Models;
using MiHomeHub.ViewModels;

namespace MiHomeHub.Views;

/// <summary>
/// 我的家庭浮层：由标题栏家庭胶囊唤出，与小爱 / 音乐浮层共用同一套开合动画与位置。
/// 账号与客户分组支持「长按左键 → 头像抖动 → 拖动切换分组」。
/// </summary>
public partial class HomePanelView : UserControl
{
    private const int LongPressMs = 360;
    private const double CancelBeforePressThreshold = 8d;

    private MainViewModel? Vm => DataContext as MainViewModel;

    private AccountOption? _pressAccount;
    private Button? _pressButton;
    private Point _pressStart;
    private bool _isDraggingAccount;

    private readonly DispatcherTimer _longPressTimer;
    private readonly DispatcherTimer _jiggleTimer;
    private double _jiggleAngle = 5.5;
    private TranslateTransform? _dragTranslate;
    private RotateTransform? _dragRotate;
    private ScaleTransform? _dragScale;
    private ITransform? _originalTransform;
    private double _originalOpacity = 1.0;

    public HomePanelView()
    {
        InitializeComponent();

        _longPressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(LongPressMs) };
        _longPressTimer.Tick += OnLongPressTick;

        _jiggleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        _jiggleTimer.Tick += OnJiggleTick;

        // 用 Tunnel + handledEventsToo：Button 内部会标记 PointerPressed/Released 为已处理，
        // 不走隧道的话普通事件处理器根本收不到。
        HomePanel.AddHandler(PointerPressedEvent, OnPanelPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
        HomePanel.AddHandler(PointerMovedEvent, OnPanelPointerMoved, RoutingStrategies.Tunnel, handledEventsToo: true);
        HomePanel.AddHandler(PointerReleasedEvent, OnPanelPointerReleased, RoutingStrategies.Tunnel, handledEventsToo: true);
        HomePanel.AddHandler(PointerCaptureLostEvent, OnPanelPointerCaptureLost, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        // 若初始就是打开状态则直接落位（无动画）
        if (Vm is { IsHomeOpen: true })
        {
            HomePanel.IsVisible = true;
            HomePanel.Opacity = 1;
        }
    }

    /// <summary>
    /// 左沿对齐唤出按钮：由 MainWindow 传入按钮左沿在浮层坐标系中的位置（已夹在窗口内）。
    /// </summary>
    public void AlignToButton(double left)
    {
        HomePanel.Margin = new Thickness(left, 2, 0, 0);
    }

    /// <summary>卡片本体宽度（宿主 UserControl 是整窗宽，夹取必须用卡片宽）。</summary>
    public double CardWidth => HomePanel.Bounds.Width > 0 ? HomePanel.Bounds.Width : 260;

    public void Animate(bool open)
    {
        if (!open) CancelAccountDrag();
        OverlayReveal.Run(HomePanel, open, () => Vm?.IsHomeOpen == true);
    }

    private void OnPanelPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(HomePanel).Properties.IsLeftButtonPressed) return;
        if (e.Source is not Visual visual) return;

        var button = visual.FindAncestorOfType<Button>(includeSelf: true);
        if (button is null || !button.Classes.Contains("AccountDot")) return;
        if (button.DataContext is not AccountOption option || option.IsAdd) return;

        CancelAccountDrag();
        _pressAccount = option;
        _pressButton = button;
        _pressStart = e.GetPosition(HomePanel);
        _longPressTimer.Start();
    }

    private void OnLongPressTick(object? sender, EventArgs e)
    {
        _longPressTimer.Stop();
        if (_pressButton == null || _pressAccount == null) return;

        _isDraggingAccount = true;
        _originalTransform = _pressButton.RenderTransform;
        _originalOpacity = _pressButton.Opacity;

        _dragTranslate = new TranslateTransform(0, 0);
        _dragRotate = new RotateTransform(_jiggleAngle);
        _dragScale = new ScaleTransform(1.06, 1.06);
        _pressButton.RenderTransformOrigin = RelativePoint.Center;
        _pressButton.RenderTransform = new TransformGroup
        {
            Children = { _dragScale, _dragRotate, _dragTranslate }
        };
        _pressButton.Opacity = 0.88;
        _pressButton.ZIndex = 99;
        _jiggleTimer.Start();
    }

    private void OnJiggleTick(object? sender, EventArgs e)
    {
        if (_dragRotate == null) return;
        _jiggleAngle = -_jiggleAngle;
        _dragRotate.Angle = _jiggleAngle;
    }

    private void OnPanelPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_pressAccount == null || _pressButton == null) return;

        var pos = e.GetPosition(HomePanel);
        var dx = pos.X - _pressStart.X;
        var dy = pos.Y - _pressStart.Y;

        if (!_isDraggingAccount)
        {
            // 长按还没触发前明显滑动（例如滚动 ScrollViewer），取消长按定时器
            if (dx * dx + dy * dy > CancelBeforePressThreshold * CancelBeforePressThreshold)
                _longPressTimer.Stop();
            return;
        }

        if (_dragTranslate != null)
        {
            _dragTranslate.X = dx;
            _dragTranslate.Y = dy;
        }
        UpdateDropHighlight(e);
    }

    private void OnPanelPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressAccount == null) return;

        var account = _pressAccount;
        var wasDragging = _isDraggingAccount;
        var targetIsCustomer = wasDragging ? HitTestTargetGroup(e) : null;

        CancelAccountDrag();

        if (!wasDragging) return;

        // 拦截 Button 的 Click，避免拖完顺带切换账号
        e.Handled = true;
        if (targetIsCustomer is { } toCustomer && toCustomer != account.IsCustomer)
            Vm?.MoveAccountToGroup(account.Uid, toCustomer);
    }

    private void OnPanelPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_isDraggingAccount) CancelAccountDrag();
    }

    private void CancelAccountDrag()
    {
        _longPressTimer.Stop();
        _jiggleTimer.Stop();
        ClearDropHighlight();

        if (_pressButton != null)
        {
            _pressButton.RenderTransform = _originalTransform;
            _pressButton.Opacity = _originalOpacity;
            _pressButton.ZIndex = 0;
        }

        _dragTranslate = null;
        _dragRotate = null;
        _dragScale = null;
        _originalTransform = null;
        _pressAccount = null;
        _pressButton = null;
        _isDraggingAccount = false;
    }

    private bool? HitTestTargetGroup(PointerEventArgs e)
    {
        if (IsInside(AccountsGroupBorder, e)) return false;
        if (IsInside(CustomersGroupBorder, e)) return true;
        return null;
    }

    private static bool IsInside(Control target, PointerEventArgs e)
    {
        var p = e.GetPosition(target);
        return p.X >= 0 && p.Y >= 0 && p.X <= target.Bounds.Width && p.Y <= target.Bounds.Height;
    }

    private void UpdateDropHighlight(PointerEventArgs e)
    {
        ClearDropHighlight();
        if (_pressAccount == null) return;

        var targetIsCustomer = HitTestTargetGroup(e);
        if (targetIsCustomer is not { } toCustomer || toCustomer == _pressAccount.IsCustomer) return;

        var border = toCustomer ? CustomersGroupBorder : AccountsGroupBorder;
        if (this.TryFindResource("Accent2Brush", out var brushObj) && brushObj is IBrush borderBrush)
            border.BorderBrush = borderBrush;
        if (this.TryFindResource("AccentSoftBrush", out var bgObj) && bgObj is IBrush bgBrush)
            border.Background = bgBrush;
    }

    private void ClearDropHighlight()
    {
        AccountsGroupBorder.BorderBrush = Brushes.Transparent;
        AccountsGroupBorder.Background = Brushes.Transparent;
        CustomersGroupBorder.BorderBrush = Brushes.Transparent;
        CustomersGroupBorder.Background = Brushes.Transparent;
    }
}
