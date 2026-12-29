// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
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
        ActualThemeVariantChanged += (_, _) => ApplyStepVisuals();
        Loaded += (_, _) => ApplyStepVisuals();
    }

    private void OnBoundDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundVm != null) _boundVm.PropertyChanged -= OnVmPropertyChanged;
        _boundVm = DataContext as MainViewModel;
        if (_boundVm != null) _boundVm.PropertyChanged += OnVmPropertyChanged;
        ApplyStepVisuals();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.OnboardingStepIndex) or nameof(MainViewModel.IsOnboardingOpen))
            ApplyStepVisuals();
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

        // 同步底部指示圆点：当前步拉长高亮
        var activeBrush = this.TryFindResource("Accent2Brush", ActualThemeVariant, out var ab) ? ab as IBrush : null;
        var idleBrush = this.TryFindResource("Text3Brush", ActualThemeVariant, out var ib) ? ib as IBrush : null;
        var idx = 0;
        foreach (var child in StepDots.GetVisualDescendants())
        {
            if (child is not Border dot) continue;
            var isCurrent = idx == vm.OnboardingStepIndex;
            dot.Width = isCurrent ? 18 : 7;
            dot.Opacity = isCurrent ? 1.0 : 0.35;
            if (isCurrent && activeBrush != null) dot.Background = activeBrush;
            else if (!isCurrent && idleBrush != null) dot.Background = idleBrush;
            idx++;
        }
    }
}
