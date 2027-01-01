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
/// 智能插座 / 排插可视化：通电时指示灯亮起并呈现流动电流脉冲（幅度随实时功率缩放）。
/// </summary>
public sealed class PlugVisual : Control
{
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<PlugVisual, bool>(nameof(IsOn));

    public static readonly StyledProperty<double> WattsProperty =
        AvaloniaProperty.Register<PlugVisual, double>(nameof(Watts), 0.0);

    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }
    public double Watts { get => GetValue(WattsProperty); set => SetValue(WattsProperty, value); }

    private double _pulse;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static PlugVisual() { AffectsRender<PlugVisual>(IsOnProperty, WattsProperty); }
    public PlugVisual() { ClipToBounds = true; }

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
        if (change.Property == IsOnProperty || change.Property == WattsProperty)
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
        var speed = 0.6 + Math.Clamp(Watts / 1500.0, 0.0, 1.4);
        _pulse = (_pulse + dt * speed) % 1.0;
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
        var cy = h * 0.5;

        // 通电扩散光环
        if (IsOn)
        {
            var r = 24 + _pulse * 26;
            var alpha = (byte)((1.0 - _pulse) * 120);
            ctx.DrawEllipse(null,
                new Pen(new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B)), 2),
                new Point(cx, cy), r, r);
        }

        // 插座面板
        ctx.DrawRectangle(new SolidColorBrush(body), new Pen(new SolidColorBrush(border), 1.6),
            new RoundedRect(new Rect(cx - 28, cy - 24, 56, 48), 10));

        // 国标插孔
        var slotBrush = new SolidColorBrush(IsOn ? accent : border);
        ctx.DrawRectangle(slotBrush, null, new RoundedRect(new Rect(cx - 12, cy - 10, 4, 12), 1.5));
        ctx.DrawRectangle(slotBrush, null, new RoundedRect(new Rect(cx + 8, cy - 10, 4, 12), 1.5));
        ctx.DrawEllipse(slotBrush, null, new Point(cx, cy + 10), 4, 4);
    }
}
