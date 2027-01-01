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
/// 净水器 / 管线机可视化：三段滤芯柱 + 制水时向下流动的洁净水滴。
/// </summary>
public sealed class PurifierWaterVisual : Control
{
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<PurifierWaterVisual, bool>(nameof(IsOn));

    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }

    private double _dropPhase;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static PurifierWaterVisual() { AffectsRender<PurifierWaterVisual>(IsOnProperty); }
    public PurifierWaterVisual() { ClipToBounds = true; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsOn) EnsureTimer();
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
        if (change.Property == IsOnProperty)
        {
            if (IsOn && VisualRoot != null) EnsureTimer();
            else StopTimer();
            InvalidateVisual();
        }
    }

    private void EnsureTimer()
    {
        if (_timer != null) return;
        _lastTick = DateTime.UtcNow;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(36) };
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
        _dropPhase = (_dropPhase + dt * 0.9) % 1.0;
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
        var body = isLight ? Color.Parse("#FFFFFF") : Color.Parse("#232836");
        var water = IsOn ? Color.Parse("#38BDF8") : Color.Parse("#64748B");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var topY = 16.0;
        var filterH = Math.Min(h - 46, 48.0);

        // 三根滤芯柱
        for (var i = -1; i <= 1; i++)
        {
            var fx = cx + i * 28.0;
            ctx.DrawRectangle(new SolidColorBrush(body), new Pen(new SolidColorBrush(border), 1.4),
                new RoundedRect(new Rect(fx - 9, topY, 18, filterH), 5));
            if (IsOn)
            {
                var p = (_dropPhase + (i + 1) * 0.3) % 1.0;
                var dy = topY + 6 + p * (filterH - 12);
                ctx.DrawEllipse(new SolidColorBrush(water), null, new Point(fx, dy), 3.2, 4.4);
            }
        }

        // 出水指示条
        ctx.DrawRectangle(new SolidColorBrush(water), null,
            new RoundedRect(new Rect(cx - 32, topY + filterH + 10, 64, 5), 2.5));
    }
}
