// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy (modifications)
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
    private const double DragGhostSize = 34d;

    private MainViewModel? Vm => DataContext as MainViewModel;

    private AccountOption? _pressAccount;
    private Button? _pressButton;
    private Point _pressStart;
    private Point _lastPointerPos;
    private bool _isDraggingAccount;

    private readonly DispatcherTimer _longPressTimer;
    private readonly DispatcherTimer _jiggleTimer;
    private double _jiggleAngle = 5.5;
    private Control? _dragGhost;
    private RotateTransform? _dragRotate;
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
        _pressStart = e.GetPosition(AccountDragLayer);
        _lastPointerPos = _pressStart;
        _longPressTimer.Start();
    }

    private void OnLongPressTick(object? sender, EventArgs e)
    {
        _longPressTimer.Stop();
        if (_pressButton == null || _pressAccount == null) return;

        _isDraggingAccount = true;
        _originalOpacity = _pressButton.Opacity;
        _pressButton.Opacity = 0.3;

        _dragRotate = new RotateTransform(_jiggleAngle);
        _dragGhost = CreateDragGhost(_pressAccount, _dragRotate);
        AccountDragLayer.Children.Clear();
        AccountDragLayer.Children.Add(_dragGhost);
        PositionDragGhost(_lastPointerPos);

        _jiggleTimer.Start();
    }

    private Control CreateDragGhost(AccountOption account, RotateTransform rotate)
    {
        var avatarInner = new Panel();
        if (account.HasAvatar && account.Avatar is not null)
        {
            avatarInner.Children.Add(new Image
            {
                Source = account.Avatar,
                Stretch = Stretch.UniformToFill
            });
        }
        else
        {
            var stroke = this.TryFindResource("Text3Brush", out var sObj) && sObj is IBrush sb ? sb : Brushes.Gray;
            avatarInner.Children.Add(new Avalonia.Controls.Shapes.Path
            {
                Width = 12,
                Height = 12,
                Stretch = Stretch.Uniform,
                Stroke = stroke,
                StrokeThickness = 1.6,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Data = Geometry.Parse("M12 11.6 A3.4 3.4 0 1 0 12 4.8 A3.4 3.4 0 1 0 12 11.6 Z M5.5 20.5 C5.5 17 8.2 15.2 12 15.2 C15.8 15.2 18.5 17 18.5 20.5")
            });
        }

        var bg = this.TryFindResource("AccentSoftBrush", out var bgObj) && bgObj is IBrush bgBrush ? bgBrush : Brushes.Transparent;
        var avatarBorder = new Border
        {
            Width = 27,
            Height = 27,
            CornerRadius = new CornerRadius(13.5),
            ClipToBounds = true,
            Background = bg,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Child = avatarInner
        };

        var root = new Panel
        {
            Width = DragGhostSize,
            Height = DragGhostSize,
            IsHitTestVisible = false,
            RenderTransformOrigin = RelativePoint.Center,
            RenderTransform = new TransformGroup
            {
                Children = { new ScaleTransform(1.1, 1.1), rotate }
            }
        };

        // 独立阴影圈（avatarBorder 开了 ClipToBounds，阴影放在外层不裁剪）
        var shadowCircle = new Border
        {
            Width = 27,
            Height = 27,
            CornerRadius = new CornerRadius(13.5),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            BoxShadow = BoxShadows.Parse("0 6 14 0 #38000000")
        };
        root.Children.Add(shadowCircle);
        root.Children.Add(avatarBorder);

        if (account.IsCurrent)
        {
            var accent = this.TryFindResource("Accent2Brush", out var aObj) && aObj is IBrush ab ? ab : Brushes.DodgerBlue;
            root.Children.Add(new Border
            {
                Width = DragGhostSize,
                Height = DragGhostSize,
                CornerRadius = new CornerRadius(DragGhostSize / 2),
                BorderThickness = new Thickness(1.5),
                BorderBrush = accent
            });

            var green = this.TryFindResource("GreenBrush", out var gObj) && gObj is IBrush gb ? gb : Brushes.LimeGreen;
            var cardBg = this.TryFindResource("CardSolidBrush", out var cObj) && cObj is IBrush cb ? cb : Brushes.White;
            root.Children.Add(new Border
            {
                Width = 9,
                Height = 9,
                CornerRadius = new CornerRadius(4.5),
                Background = green,
                BorderBrush = cardBg,
                BorderThickness = new Thickness(1.5),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, -1, -1)
            });
        }

        return root;
    }

    private void PositionDragGhost(Point pos)
    {
        if (_dragGhost == null) return;
        Canvas.SetLeft(_dragGhost, pos.X - DragGhostSize / 2);
        Canvas.SetTop(_dragGhost, pos.Y - DragGhostSize / 2);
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

        var pos = e.GetPosition(AccountDragLayer);
        _lastPointerPos = pos;
        var dx = pos.X - _pressStart.X;
        var dy = pos.Y - _pressStart.Y;

        if (!_isDraggingAccount)
        {
            // 长按还没触发前明显滑动（例如滚动 ScrollViewer），取消长按定时器
            if (dx * dx + dy * dy > CancelBeforePressThreshold * CancelBeforePressThreshold)
                _longPressTimer.Stop();
            return;
        }

        PositionDragGhost(pos);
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

        AccountDragLayer.Children.Clear();

        if (_pressButton != null)
        {
            _pressButton.Opacity = _originalOpacity;
        }

        _dragGhost = null;
        _dragRotate = null;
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
