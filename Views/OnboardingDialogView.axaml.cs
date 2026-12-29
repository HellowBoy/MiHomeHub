// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.ComponentModel;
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

    public OnboardingDialogView()
    {
        InitializeComponent();
        DataContextChanged += OnBoundDataContextChanged;
        ActualThemeVariantChanged += (_, _) => ApplyStepAndPosition();
        Loaded += (_, _) =>
        {
            Focus();
            SchedulePosition();
        };
        SizeChanged += (_, _) => PositionSpotlight();
        CalloutCard.SizeChanged += (_, _) => PositionSpotlight();
        KeyDown += OnTourKeyDown;
    }

    private void OnBoundDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundVm != null) _boundVm.PropertyChanged -= OnVmPropertyChanged;
        _boundVm = DataContext as MainViewModel;
        if (_boundVm != null) _boundVm.PropertyChanged += OnVmPropertyChanged;
        SchedulePosition();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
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
        var cardH = CalloutCard.Bounds.Height > 0 ? CalloutCard.Bounds.Height : 230;

        var target = FindTargetControl(vm.CurrentOnboardingStep.TargetName);
        if (target is { IsVisible: true } && target.Bounds.Width > 0 && target.Bounds.Height > 0
            && target.TranslatePoint(new Point(0, 0), TourCanvas) is { } origin)
        {
            const double pad = 6;
            var rx = Math.Max(0, origin.X - pad);
            var ry = Math.Max(0, origin.Y - pad);
            var rw = Math.Min(w - rx, target.Bounds.Width + pad * 2);
            var rh = Math.Min(h - ry, target.Bounds.Height + pad * 2);
            var spotRect = new Rect(rx, ry, rw, rh);

            MaskPath.Data = new CombinedGeometry(
                GeometryCombineMode.Exclude,
                new RectangleGeometry(fullRect),
                new RectangleGeometry(spotRect, 12, 12));

            HighlightRing.IsVisible = true;
            HighlightRing.Width = rw;
            HighlightRing.Height = rh;
            Canvas.SetLeft(HighlightRing, rx);
            Canvas.SetTop(HighlightRing, ry);

            // 自动选择说明卡停靠方向：右侧（针对左侧栏）→ 下方 → 上方 → 居中兜底
            const double gap = 16;
            const double margin = 16;
            double cx, cy;

            var isLeftSidebar = rx < 120 && ry > 60;
            if (isLeftSidebar && rx + rw + gap + cardW + margin <= w)
            {
                cx = rx + rw + gap;
                cy = Math.Clamp(ry - 10, margin, Math.Max(margin, h - cardH - margin));
            }
            else if (ry + rh + gap + cardH + margin <= h)
            {
                cx = Math.Clamp(rx, margin, Math.Max(margin, w - cardW - margin));
                cy = ry + rh + gap;
            }
            else if (ry - gap - cardH >= margin)
            {
                cx = Math.Clamp(rx, margin, Math.Max(margin, w - cardW - margin));
                cy = ry - gap - cardH;
            }
            else
            {
                cx = Math.Max(margin, (w - cardW) / 2);
                cy = Math.Max(margin, (h - cardH) / 2);
            }

            Canvas.SetLeft(CalloutCard, cx);
            Canvas.SetTop(CalloutCard, cy);
        }
        else
        {
            // 目标不可见时平滑降级为全屏微暗 + 居中卡片
            MaskPath.Data = new RectangleGeometry(fullRect);
            HighlightRing.IsVisible = false;
            Canvas.SetLeft(CalloutCard, Math.Max(16, (w - cardW) / 2));
            Canvas.SetTop(CalloutCard, Math.Max(16, (h - cardH) / 2));
        }
    }

    private Control? FindTargetControl(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (TopLevel.GetTopLevel(this) is not Window win) return null;
        return win.FindControl<Control>(name);
    }
}
