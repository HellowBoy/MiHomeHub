// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MiHomeHub.ViewModels;

namespace MiHomeHub.Views;

public partial class OnboardingDialogView : UserControl
{
    private MainViewModel? _boundVm;
    private DispatcherTimer? _pulseTimer;
    private double _pulsePhase;
    private double _fingerBaseLeft;
    private double _fingerBaseTop;
    private bool _fingerHorizontal;
    private double _spotX, _spotY, _spotW, _spotH;
    private bool _hasSpot;

    public OnboardingDialogView()
    {
        InitializeComponent();
        DataContextChanged += OnBoundDataContextChanged;
        ActualThemeVariantChanged += (_, _) => ApplyStepAndPosition();
        Loaded += (_, _) =>
        {
            if (_boundVm is { IsOnboardingOpen: true })
            {
                Focus();
                StartPulse();
                SchedulePosition();
            }
        };
        Unloaded += (_, _) => StopPulse();
        SizeChanged += (_, _) => PositionSpotlight();
        CalloutCard.SizeChanged += (_, _) => PositionSpotlight();
        KeyDown += OnTourKeyDown;
    }

    private void OnBoundDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundVm != null) _boundVm.PropertyChanged -= OnVmPropertyChanged;
        _boundVm = DataContext as MainViewModel;
        if (_boundVm != null) _boundVm.PropertyChanged += OnVmPropertyChanged;
        SyncPulseState();
        SchedulePosition();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsOnboardingOpen))
            SyncPulseState();

        if (e.PropertyName is nameof(MainViewModel.OnboardingStepIndex)
            or nameof(MainViewModel.IsOnboardingOpen)
            or nameof(MainViewModel.SelectedNavIndex))
        {
            if (_boundVm is { IsOnboardingOpen: true })
            {
                SchedulePosition();
                Dispatcher.UIThread.Post(() => Focus(), DispatcherPriority.Input);
            }
        }
    }

    private void SyncPulseState()
    {
        if (_boundVm is { IsOnboardingOpen: true }) StartPulse();
        else StopPulse();
    }

    private void StartPulse()
    {
        if (_pulseTimer != null) return;
        _pulseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _pulseTimer.Tick += OnPulseTick;
        _pulseTimer.Start();
    }

    private void StopPulse()
    {
        if (_pulseTimer == null) return;
        _pulseTimer.Stop();
        _pulseTimer.Tick -= OnPulseTick;
        _pulseTimer = null;
    }

    private void OnPulseTick(object? sender, EventArgs e)
    {
        if (!_hasSpot || _boundVm is not { IsOnboardingOpen: true }) return;
        _pulsePhase += 0.14;
        var wave = (Math.Sin(_pulsePhase) + 1.0) * 0.5; // 0..1

        // 外环柔和呼吸扩散
        var expand = 3.0 + wave * 6.0;
        OuterPulseRing.Width = _spotW + expand * 2;
        OuterPulseRing.Height = _spotH + expand * 2;
        OuterPulseRing.Opacity = 0.55 - wave * 0.42;
        Canvas.SetLeft(OuterPulseRing, _spotX - expand);
        Canvas.SetTop(OuterPulseRing, _spotY - expand);

        // 手指图标柔和浮动指向高亮按钮
        var bob = wave * 7.0;
        if (_fingerHorizontal)
        {
            Canvas.SetLeft(FingerPointer, _fingerBaseLeft + bob);
            Canvas.SetTop(FingerPointer, _fingerBaseTop);
        }
        else
        {
            Canvas.SetLeft(FingerPointer, _fingerBaseLeft);
            Canvas.SetTop(FingerPointer, _fingerBaseTop + bob);
        }
    }

    private void OnTourKeyDown(object? sender, KeyEventArgs e)
    {
        if (_boundVm is not { IsOnboardingOpen: true } vm) return;
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            vm.SkipOnboardingCommand.Execute(null);
        }
        else if (e.Key is Key.Right or Key.Enter)
        {
            e.Handled = true;
            vm.NextOnboardingStepCommand.Execute(null);
        }
        else if (e.Key == Key.Left && vm.CanOnboardingPrev)
        {
            e.Handled = true;
            vm.PrevOnboardingStepCommand.Execute(null);
        }
    }

    private void SchedulePosition()
    {
        ApplyStepVisuals();
        Dispatcher.UIThread.Post(PositionSpotlight, DispatcherPriority.Loaded);
    }

    private void ApplyStepAndPosition()
    {
        ApplyStepVisuals();
        PositionSpotlight();
    }

    private void ApplyStepVisuals()
    {
        if (_boundVm is not { } vm) return;
        var step = vm.CurrentOnboardingStep;

        if (this.TryFindResource(step.IconKey, ActualThemeVariant, out var geoObj) && geoObj is Geometry geo)
            StepIcon.Data = geo;

        if (this.TryFindResource(step.BadgeBrushKey, ActualThemeVariant, out var bgObj) && bgObj is IBrush bg)
            StepBadge.Background = bg;

        if (this.TryFindResource(step.AccentBrushKey, ActualThemeVariant, out var fgObj) && fgObj is IBrush fg)
            StepIcon.Stroke = fg;

        var activeBrush = this.TryFindResource("Accent2Brush", ActualThemeVariant, out var ab) ? ab as IBrush : null;
        var idleBrush = this.TryFindResource("Text3Brush", ActualThemeVariant, out var ib) ? ib as IBrush : null;
        var idx = 0;
        foreach (var child in StepDots.GetVisualDescendants())
        {
            if (child is not Border dot) continue;
            var isCurrent = idx == vm.OnboardingStepIndex;
            dot.Width = isCurrent ? 16 : 6;
            dot.Opacity = isCurrent ? 1.0 : 0.35;
            if (isCurrent && activeBrush != null) dot.Background = activeBrush;
            else if (!isCurrent && idleBrush != null) dot.Background = idleBrush;
            idx++;
        }
    }

    private void PositionSpotlight()
    {
        if (_boundVm is not { } vm) return;
        var w = TourCanvas.Bounds.Width;
        var h = TourCanvas.Bounds.Height;
        if (w <= 0 || h <= 0) return;

        var fullRect = new Rect(0, 0, w, h);
        var cardW = CalloutCard.Bounds.Width > 0 ? CalloutCard.Bounds.Width : CalloutCard.Width;
        var cardH = CalloutCard.Bounds.Height > 0 ? CalloutCard.Bounds.Height : 250;

        var target = FindTargetControl(vm.CurrentOnboardingStep.TargetName);
        if (target is { IsVisible: true } && target.Bounds.Width > 0 && target.Bounds.Height > 0
            && target.TranslatePoint(new Point(0, 0), TourCanvas) is { } origin)
        {
            const double pad = 7;
            var rx = Math.Max(0, origin.X - pad);
            var ry = Math.Max(0, origin.Y - pad);
            var rw = Math.Min(w - rx, target.Bounds.Width + pad * 2);
            var rh = Math.Min(h - ry, target.Bounds.Height + pad * 2);
            var spotRect = new Rect(rx, ry, rw, rh);

            _hasSpot = true;
            _spotX = rx; _spotY = ry; _spotW = rw; _spotH = rh;

            MaskPath.Data = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new RectangleGeometry(fullRect),
                new RectangleGeometry(spotRect, 12, 12));

            HighlightRing.IsVisible = true;
            HighlightRing.Width = rw;
            HighlightRing.Height = rh;
            Canvas.SetLeft(HighlightRing, rx);
            Canvas.SetTop(HighlightRing, ry);

            OuterPulseRing.IsVisible = true;
            OuterPulseRing.Width = rw + 8;
            OuterPulseRing.Height = rh + 8;
            Canvas.SetLeft(OuterPulseRing, rx - 4);
            Canvas.SetTop(OuterPulseRing, ry - 4);

            // 自动选择说明卡与手指指针方向
            const double fingerW = 44;
            const double fingerH = 48;
            const double fingerGap = 8;
            const double cardGap = 64;
            const double margin = 16;
            double cx, cy;

            var isLeftSidebar = rx < 120 && ry > 60;
            if (isLeftSidebar && rx + rw + cardGap + cardW + margin <= w)
            {
                // 手指放在按钮右侧，朝左指（旋转 -90°）
                _fingerHorizontal = true;
                _fingerBaseLeft = rx + rw + fingerGap;
                _fingerBaseTop = ry + (rh - fingerH) / 2;
                FingerPointer.RenderTransform = new RotateTransform(-90);
                FingerPointer.IsVisible = true;

                cx = rx + rw + cardGap;
                cy = Math.Clamp(ry - 16, margin, Math.Max(margin, h - cardH - margin));
            }
            else if (ry + rh + cardGap + cardH + margin <= h)
            {
                // 手指放在按钮正下方，朝上指（0°）
                _fingerHorizontal = false;
                _fingerBaseLeft = Math.Clamp(rx + (rw - fingerW) / 2, margin, Math.Max(margin, w - fingerW - margin));
                _fingerBaseTop = ry + rh + fingerGap;
                FingerPointer.RenderTransform = null;
                FingerPointer.IsVisible = true;

                cx = Math.Clamp(rx, margin, Math.Max(margin, w - cardW - margin));
                cy = ry + rh + cardGap;
            }
            else if (ry - cardGap - cardH >= margin)
            {
                // 手指放在按钮正上方，朝下指（180°）
                _fingerHorizontal = false;
                _fingerBaseLeft = Math.Clamp(rx + (rw - fingerW) / 2, margin, Math.Max(margin, w - fingerW - margin));
                _fingerBaseTop = ry - fingerH - fingerGap;
                FingerPointer.RenderTransform = new RotateTransform(180);
                FingerPointer.IsVisible = true;

                cx = Math.Clamp(rx, margin, Math.Max(margin, w - cardW - margin));
                cy = ry - cardGap - cardH;
            }
            else
            {
                FingerPointer.IsVisible = false;
                cx = Math.Max(margin, (w - cardW) / 2);
                cy = Math.Max(margin, (h - cardH) / 2);
            }

            if (FingerPointer.IsVisible)
            {
                Canvas.SetLeft(FingerPointer, _fingerBaseLeft);
                Canvas.SetTop(FingerPointer, _fingerBaseTop);
            }

            Canvas.SetLeft(CalloutCard, cx);
            Canvas.SetTop(CalloutCard, cy);
        }
        else
        {
            _hasSpot = false;
            MaskPath.Data = new RectangleGeometry(fullRect);
            HighlightRing.IsVisible = false;
            OuterPulseRing.IsVisible = false;
            FingerPointer.IsVisible = false;
            Canvas.SetLeft(CalloutCard, Math.Max(16, (w - cardW) / 2));
            Canvas.SetTop(CalloutCard, Math.Max(16, (h - cardH) / 2));
        }
    }

    private Control? FindTargetControl(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (TopLevel.GetTopLevel(this) is not Window win) return null;
        // 主界面内容包在 MainWindowUiTemplate（DataTemplate）里，不在 Window 的根 NameScope，
        // 所以必须退回视觉树按 Name 查找才能真正定位到 HomeChipBtn / XiaoAiBtn 等控件！
        return win.FindControl<Control>(name)
            ?? win.GetVisualDescendants().OfType<Control>()
                .FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.Ordinal));
    }
}
