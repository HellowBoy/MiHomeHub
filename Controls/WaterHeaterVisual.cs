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
/// 热水器 / 饮水机可视化：水箱内动态波浪，开启加热时呈暖橙热浪，待机呈柔和蓝。
/// </summary>
public sealed class WaterHeaterVisual : Control
{
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<WaterHeaterVisual, bool>(nameof(IsOn));

    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }

    private double _phase;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static WaterHeaterVisual() { AffectsRender<WaterHeaterVisual>(IsOnProperty); }
    public WaterHeaterVisual() { ClipToBounds = true; }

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
        _phase = (_phase + dt * 2.4) % (Math.PI * 2);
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
        var accent = IsOn ? Color.Parse("#FB923C") : Color.Parse("#38BDF8");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var tankW = Math.Min(w - 56, 120.0);
        var tankH = Math.Min(h - 28, 62.0);
        var tankX = cx - tankW * 0.5;
        var tankY = (h - tankH) * 0.5;

        ctx.DrawRectangle(new SolidColorBrush(isLight ? Color.Parse("#FFFFFF") : Color.Parse("#1C212E")),
            new Pen(new SolidColorBrush(border), 1.6),
            new RoundedRect(new Rect(tankX, tankY, tankW, tankH), 14));

        // 内部动态波浪线
        var midY = tankY + tankH * 0.58;
        var wavePen = new Pen(new SolidColorBrush(Color.FromArgb(190, accent.R, accent.G, accent.B)),
            2.4, lineCap: PenLineCap.Round);
        var geo = new StreamGeometry();
        using (var sg = geo.Open())
        {
            var startX = tankX + 10;
            var endX = tankX + tankW - 10;
            sg.BeginFigure(new Point(startX, midY + Math.Sin(_phase) * 4), false);
            for (var x = startX + 8; x <= endX; x += 8)
            {
                var t = (x - startX) / 24.0;
                sg.LineTo(new Point(x, midY + Math.Sin(_phase + t) * (IsOn ? 5.0 : 2.0)));
            }
        }
        ctx.DrawGeometry(null, wavePen, geo);
        ctx.DrawEllipse(new SolidColorBrush(accent), null, new Point(cx, tankY + 14), 4, 4);
    }
}
