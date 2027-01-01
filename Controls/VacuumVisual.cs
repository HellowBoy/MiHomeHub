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
/// 扫地机器人 / 洗地机可视化：圆形机身 + 激光雷达顶盖 + 工作中平滑旋转的边刷与扫描脉冲。
/// </summary>
public sealed class VacuumVisual : Control
{
    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<VacuumVisual, bool>(nameof(IsActive));

    public bool IsActive { get => GetValue(IsActiveProperty); set => SetValue(IsActiveProperty, value); }

    private double _angle;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static VacuumVisual()
    {
        AffectsRender<VacuumVisual>(IsActiveProperty);
    }

    public VacuumVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsActive) EnsureTimer();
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
        if (change.Property == IsActiveProperty)
        {
            if (IsActive && VisualRoot != null) EnsureTimer();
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
        _angle = (_angle + dt * 180.0) % 360.0;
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
        var accent = IsActive ? Color.Parse("#7C6AF6") : Color.Parse("#64748B");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var cy = h * 0.52;
        var r = Math.Min(w, h) * 0.30;

        // 工作中激光扫描波环
        if (IsActive)
        {
            var pulse = (_angle / 360.0);
            var sr = r + 6 + pulse * 18;
            var alpha = (byte)((1.0 - pulse) * 120);
            ctx.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B)), 1.5),
                new Point(cx, cy), sr, sr);
        }

        // 右下边刷旋转
        var bx = cx + r * 0.72;
        var by = cy + r * 0.52;
        var brushPen = new Pen(new SolidColorBrush(accent), 1.8, lineCap: PenLineCap.Round);
        for (var i = 0; i < 3; i++)
        {
            var rad = (_angle * 2.0 + i * 120.0) * Math.PI / 180.0;
            ctx.DrawLine(brushPen, new Point(bx, by),
                new Point(bx + Math.Cos(rad) * 11, by + Math.Sin(rad) * 11));
        }

        // 圆形主机与 LDS 激光雷达顶盖
        ctx.DrawEllipse(new SolidColorBrush(body), new Pen(new SolidColorBrush(border), 2),
            new Point(cx, cy), r, r);
        ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(200, accent.R, accent.G, accent.B)), null,
            new Point(cx, cy - r * 0.12), r * 0.32, r * 0.32);
    }
}
