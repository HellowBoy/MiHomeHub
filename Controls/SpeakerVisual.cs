// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace MiHomeHub.Controls;

/// <summary>
/// 智能音箱声波与律动条可视化：在线时展示平滑声波圆环和动态均衡条，幅度随音量变化。
/// </summary>
public sealed class SpeakerVisual : Control
{
    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<SpeakerVisual, bool>(nameof(IsActive), true);

    public static readonly StyledProperty<double> VolumeProperty =
        AvaloniaProperty.Register<SpeakerVisual, double>(nameof(Volume), 50.0);

    public bool IsActive { get => GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }
    public double Volume { get => GetValue(VolumeProperty); set => SetValue(VolumeProperty, value); }

    private double _phase;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static SpeakerVisual()
    {
        AffectsRender<SpeakerVisual>(IsActiveProperty, VolumeProperty);
    }

    public SpeakerVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsActive && Volume > 0) EnsureTimer();
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StopTimer();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsActiveProperty || change.Property == VolumeProperty)
        {
            if (IsActive && Volume > 0 && VisualRoot != null) EnsureTimer();
            else StopTimer();
            InvalidateVisual();
        }
    }

    /// <summary>计算第 index 根均衡条的归一化高度（0.15–1.0）。</summary>
    public static double BarLevel(int index, double phase, double volume)
    {
        var volFactor = Math.Clamp(volume, 0.0, 100.0) / 100.0;
        var wave = 0.5 + 0.5 * Math.Sin(phase * 2.2 + index * 0.85);
        return Math.Clamp(0.15 + wave * volFactor * 0.85, 0.15, 1.0);
    }

    private void EnsureTimer()
    {
        if (_timer != null) return;
        _lastTick = DateTime.UtcNow;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
        _timer.Tick += OnTick;
        _timer.Start();
    }

    private void StopTimer()
    {
        if (_timer == null) return;
        _timer.Stop();
        _timer.Tick -= OnTick;
        _timer = null;
    }

    private void OnTick(object? sender, EventArgs e)
    {
        var now = DateTime.UtcNow;
        var dt = Math.Min(0.1, (now - _lastTick).TotalSeconds);
        _lastTick = now;
        _phase = (_phase + dt * 2.8) % (Math.PI * 20);
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        base.Render(ctx);
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 20 || h < 20) return;

        var isLight = ActualThemeVariant == ThemeVariant.Light;
        var bg = isLight ? Color.Parse("#F1F4F9") : Color.Parse("#141720");
        var border = isLight ? Color.Parse("#CBD5E1") : Color.Parse("#2B3142");
        var body = isLight ? Color.Parse("#FFFFFF") : Color.Parse("#252A38");
        var accent = Color.Parse("#7C6AF6");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var cy = h * 0.5;

        // 两侧对称动态声波柱
        const int bars = 5;
        var maxBarH = Math.Min(h - 24, 42.0);
        var barBrush = new SolidColorBrush(IsActive && Volume > 0
            ? Color.FromArgb(190, accent.R, accent.G, accent.B)
            : Color.FromArgb(70, 148, 163, 184));

        for (var i = 0; i < bars; i++)
        {
            var lvl = IsActive && Volume > 0 ? BarLevel(i, _phase, Volume) : 0.18;
            var bh = maxBarH * lvl;
            var dx = 34 + i * 11;
            ctx.DrawRectangle(barBrush, null, new RoundedRect(new Rect(cx - dx - 3, cy - bh * 0.5, 6, bh), 3));
            ctx.DrawRectangle(barBrush, null, new RoundedRect(new Rect(cx + dx - 3, cy - bh * 0.5, 6, bh), 3));
        }

        // 中央音箱机身
        ctx.DrawRectangle(new SolidColorBrush(body), new Pen(new SolidColorBrush(border), 1.5),
            new RoundedRect(new Rect(cx - 18, cy - 26, 36, 52), 10));
        ctx.DrawEllipse(new SolidColorBrush(IsActive ? accent : border), null, new Point(cx, cy - 16), 9, 2.5);
        ctx.DrawEllipse(new SolidColorBrush(border), null, new Point(cx, cy + 6), 8, 8);
    }
}
