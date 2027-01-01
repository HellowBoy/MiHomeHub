// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy (modifications)
// SPDX-License-Identifier: GPL-3.0-only

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace MiHomeHub.Controls;

/// <summary>
/// 小爱声纹条：4 根竖条默认静态排列；当 <see cref="IsActive"/> 为 true（语音监听中）时平滑律动。
/// </summary>
public class VoiceBars : UserControl
{
    /// <summary>条数：14~16px 的槽里放 5 根会被缝隙挤成一片糊块，4 根才留得住能看出来的间隙。</summary>
    private const int BarCount = 4;

    /// <summary>各条固定的纵向比例（中间略高、两侧收低），未监听时保持静态。</summary>
    private static readonly double[] StaticHeights = { 0.55, 0.8, 1.0, 0.7 };
    private static readonly double[] PhaseOffsets = { 0.0, 1.25, 2.5, 3.75 };

    private readonly ScaleTransform[] _scales = new ScaleTransform[BarCount];
    private DispatcherTimer? _animTimer;
    private double _phase;

    public static readonly StyledProperty<IBrush?> BarBrushProperty =
        AvaloniaProperty.Register<VoiceBars, IBrush?>(nameof(BarBrush));

    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<VoiceBars, bool>(nameof(IsActive));

    public IBrush? BarBrush
    {
        get => GetValue(BarBrushProperty);
        set => SetValue(BarBrushProperty, value);
    }

    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    static VoiceBars()
    {
        BarBrushProperty.Changed.AddClassHandler<VoiceBars>((x, _) => x.ApplyBrush());
        IsActiveProperty.Changed.AddClassHandler<VoiceBars>((x, _) => x.UpdateAnimationState());
    }

    public VoiceBars()
    {
        IsHitTestVisible = false;
        var columns = new ColumnDefinitions();
        for (var i = 0; i < BarCount; i++)
            columns.Add(new ColumnDefinition(1, GridUnitType.Star));
        var grid = new Grid
        {
            ColumnDefinitions = columns,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch
        };
        for (var i = 0; i < BarCount; i++)
        {
            var scale = new ScaleTransform(1, StaticHeights[i]);
            _scales[i] = scale;
            var bar = new Border
            {
                // 4 根条时槽宽 4px，左右各留 0.75 → 条宽约 2.5px、缝隙 1.5px；
                // 缝隙必须留到条宽的六成左右，否则缩到 14~16px 的图标尺寸就会糊成一整块
                Margin = new Thickness(0.75, 0),
                CornerRadius = new CornerRadius(2),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch,
                RenderTransformOrigin = new RelativePoint(0.5, 0.5, RelativeUnit.Relative),
                RenderTransform = scale
            };
            Grid.SetColumn(bar, i);
            grid.Children.Add(bar);
        }
        Content = grid;

        ApplyBrush();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StopAnimation();
        base.OnDetachedFromVisualTree(e);
    }

    private void UpdateAnimationState()
    {
        if (IsActive && IsLoaded) StartAnimation();
        else StopAnimation();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsActive) StartAnimation();
    }

    private void StartAnimation()
    {
        if (_animTimer is not null) return;
        _animTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(55) };
        _animTimer.Tick += OnAnimTick;
        _animTimer.Start();
    }

    private void StopAnimation()
    {
        if (_animTimer is not null)
        {
            _animTimer.Stop();
            _animTimer.Tick -= OnAnimTick;
            _animTimer = null;
        }
        for (var i = 0; i < BarCount; i++)
            _scales[i].ScaleY = StaticHeights[i];
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
        _phase += 0.34;
        for (var i = 0; i < BarCount; i++)
        {
            var wave = 0.5 + 0.5 * Math.Sin(_phase + PhaseOffsets[i]);
            _scales[i].ScaleY = 0.32 + wave * 0.68;
        }
    }

    private void ApplyBrush()
    {
        if (Content is not Grid grid) return;
        foreach (var child in grid.Children)
            if (child is Border bar) bar.Background = BarBrush;
    }
}
