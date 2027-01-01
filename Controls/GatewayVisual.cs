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
/// 网关中枢可视化：在线时围绕网关主机向外发射柔和的 Mesh / Zigbee / BLE 信号波环。
/// </summary>
public sealed class GatewayVisual : Control
{
    public static readonly StyledProperty<bool> IsOnlineProperty =
        AvaloniaProperty.Register<GatewayVisual, bool>(nameof(IsOnline), true);

    public bool IsOnline { get => GetValue(IsOnlineProperty); set => SetValue(IsOnlineProperty, value); }

    private double _wave;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static GatewayVisual()
    {
        AffectsRender<GatewayVisual>(IsOnlineProperty);
    }

    public GatewayVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsOnline) EnsureTimer();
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
        if (change.Property == IsOnlineProperty)
        {
            if (IsOnline && VisualRoot != null) EnsureTimer();
            else StopTimer();
            InvalidateVisual();
        }
    }

    private void EnsureTimer()
    {
        if (_timer != null) return;
        _lastTick = DateTime.UtcNow;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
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
        _wave = (_wave + dt * 0.55) % 1.0;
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
        var accent = IsOnline ? Color.Parse("#34D399") : Color.Parse("#64748B");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var cy = h * 0.5;

        if (IsOnline)
        {
            for (var i = 0; i < 3; i++)
            {
                var p = (_wave + i / 3.0) % 1.0;
                var rx = 20 + p * 66;
                var ry = 14 + p * 26;
                var alpha = (byte)((1.0 - p) * 140);
                ctx.DrawEllipse(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B)), 1.8),
                    new Point(cx, cy), rx, ry);
            }
        }

        // 网关主机盒子
        ctx.DrawRectangle(new SolidColorBrush(isLight ? Color.Parse("#FFFFFF") : Color.Parse("#232836")),
            new Pen(new SolidColorBrush(border), 1.5),
            new RoundedRect(new Rect(cx - 28, cy - 12, 56, 24), 7));
        ctx.DrawEllipse(new SolidColorBrush(accent), null, new Point(cx - 12, cy), 3.2, 3.2);
        ctx.DrawEllipse(new SolidColorBrush(accent), null, new Point(cx, cy), 3.2, 3.2);
        ctx.DrawEllipse(new SolidColorBrush(accent), null, new Point(cx + 12, cy), 3.2, 3.2);
    }
}
