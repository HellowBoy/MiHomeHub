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
/// 洗衣机 / 干衣机可视化：滚筒视窗内水流波纹与泡沫在运行中持续旋转。
/// </summary>
public sealed class WasherVisual : Control
{
    public static readonly StyledProperty<bool> IsRunningProperty =
        AvaloniaProperty.Register<WasherVisual, bool>(nameof(IsRunning));

    public bool IsRunning { get => GetValue(IsRunningProperty); set => SetValue(IsRunningProperty, value); }

    private double _angle;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static WasherVisual() { AffectsRender<WasherVisual>(IsRunningProperty); }
    public WasherVisual() { ClipToBounds = true; }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsRunning) EnsureTimer();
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
        if (change.Property == IsRunningProperty)
        {
            if (IsRunning && VisualRoot != null) EnsureTimer();
            else StopTimer();
            InvalidateVisual();
        }
    }

    private void EnsureTimer()
    {
        if (_timer != null) return;
        _lastTick = DateTime.UtcNow;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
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
        _angle = (_angle + dt * 200.0) % 360.0;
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
        var accent = IsRunning ? Color.Parse("#38BDF8") : Color.Parse("#64748B");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var cy = h * 0.52;
        var box = Math.Min(w - 40, h - 20);
        ctx.DrawRectangle(new SolidColorBrush(body), new Pen(new SolidColorBrush(border), 1.5),
            new RoundedRect(new Rect(cx - box * 0.45, cy - box * 0.46, box * 0.9, box * 0.92), 10));

        var drumR = box * 0.31;
        ctx.DrawEllipse(new SolidColorBrush(isLight ? Color.Parse("#E2E8F0") : Color.Parse("#151924")),
            new Pen(new SolidColorBrush(accent), 2.2), new Point(cx, cy + 3), drumR, drumR);

        // 滚筒旋转叶片/水沫
        for (var i = 0; i < 3; i++)
        {
            var rad = (_angle + i * 120.0) * Math.PI / 180.0;
            var px = cx + Math.Cos(rad) * drumR * 0.55;
            var py = cy + 3 + Math.Sin(rad) * drumR * 0.55;
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(IsRunning ? (byte)200 : (byte)80, accent.R, accent.G, accent.B)),
                null, new Point(px, py), IsRunning ? 4.5 : 3.2, IsRunning ? 4.5 : 3.2);
        }
    }
}
