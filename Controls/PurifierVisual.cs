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
/// 空气净化器可视化：圆柱塔式机身 + 空气质量状态环 + 开启时顶部持续升起的洁净气流环。
/// </summary>
public sealed class PurifierVisual : Control
{
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<PurifierVisual, bool>(nameof(IsOn));

    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }

    private double _phase;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static PurifierVisual()
    {
        AffectsRender<PurifierVisual>(IsOnProperty);
    }

    public PurifierVisual()
    {
        ClipToBounds = true;
    }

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
        _phase = (_phase + dt * 0.75) % 1.0;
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
        var accent = IsOn ? Color.Parse("#34D399") : Color.Parse("#64748B");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var towerH = Math.Min(h - 38, 56.0);
        var towerW = 38.0;
        var towerTop = h - 12 - towerH;

        // 上升洁净气流环
        if (IsOn)
        {
            for (var i = 0; i < 3; i++)
            {
                var p = (_phase + i / 3.0) % 1.0;
                var y = towerTop - 6 - p * (towerTop - 8);
                var rx = 18 + p * 26;
                var ry = 4 + p * 4;
                var alpha = (byte)((1.0 - p) * 150);
                ctx.DrawEllipse(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B)), 1.8),
                    new Point(cx, y), rx, ry);
            }
        }

        // 塔式机身与进风孔
        ctx.DrawRectangle(new SolidColorBrush(body), new Pen(new SolidColorBrush(border), 1.5),
            new RoundedRect(new Rect(cx - towerW * 0.5, towerTop, towerW, towerH), 8));
        ctx.DrawEllipse(new SolidColorBrush(bg), new Pen(new SolidColorBrush(accent), 2.5),
            new Point(cx, towerTop + 18), 7.5, 7.5);
        for (var r = 0; r < 3; r++)
        {
            var gy = towerTop + towerH - 18 + r * 5;
            ctx.DrawLine(new Pen(new SolidColorBrush(border), 1.4, lineCap: PenLineCap.Round),
                new Point(cx - 11, gy), new Point(cx + 11, gy));
        }
    }
}
