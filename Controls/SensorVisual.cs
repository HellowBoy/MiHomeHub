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
/// 全品类传感器可视化：按 <see cref="KindText"/> 渲染专属图形与动态反馈：
/// - 门窗/门磁：双磁块分离/闭合
/// - 人体/人在：雷达扇区扫描 + 目标光点
/// - 温湿度：温度计液柱 + 水滴呼吸
/// - 光照：太阳光芒脉冲
/// - 水浸：水滴 + 扩散涟漪
/// - 烟感/燃气：警示圆顶 + 红色脉冲环
/// </summary>
public sealed class SensorVisual : Control
{
    public static readonly StyledProperty<bool> IsTriggeredProperty =
        AvaloniaProperty.Register<SensorVisual, bool>(nameof(IsTriggered));

    public static readonly StyledProperty<string?> KindTextProperty =
        AvaloniaProperty.Register<SensorVisual, string?>(nameof(KindText));

    public bool IsTriggered { get => GetValue(IsTriggeredProperty); set => SetValue(IsTriggeredProperty, value); }
    public string? KindText { get => GetValue(KindTextProperty); set => SetValue(KindTextProperty, value); }

    private double _pulse;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static SensorVisual()
    {
        AffectsRender<SensorVisual>(IsTriggeredProperty, KindTextProperty);
    }

    public SensorVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (ShouldAnimate()) EnsureTimer();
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
        if (change.Property == IsTriggeredProperty || change.Property == KindTextProperty)
        {
            if (ShouldAnimate() && VisualRoot != null) EnsureTimer();
            else StopTimer();
            InvalidateVisual();
        }
    }

    private bool ShouldAnimate()
    {
        if (IsTriggered) return true;
        var k = (KindText ?? "").Trim();
        return k.Contains("温", StringComparison.Ordinal)
               || k.Contains("湿", StringComparison.Ordinal)
               || k.Contains("光", StringComparison.Ordinal);
    }

    /// <summary>按传感器类别匹配强调色。</summary>
    public static Color AccentForKind(string? kindText, bool triggered)
    {
        var k = (kindText ?? "").Trim();
        if (k.Contains("温", StringComparison.Ordinal) || k.Contains("湿", StringComparison.Ordinal))
            return Color.Parse("#38BDF8");
        if (k.Contains("光", StringComparison.Ordinal))
            return Color.Parse("#F5B841");
        if (!triggered) return Color.Parse("#64748B");
        if (k.Contains("水", StringComparison.Ordinal)) return Color.Parse("#38BDF8");
        if (k.Contains("烟", StringComparison.Ordinal) || k.Contains("气", StringComparison.Ordinal)) return Color.Parse("#F87171");
        if (k.Contains("门", StringComparison.Ordinal) || k.Contains("窗", StringComparison.Ordinal)) return Color.Parse("#F59E0B");
        return Color.Parse("#34D399");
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
        _pulse = (_pulse + dt * 0.75) % 1.0;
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
        var k = (KindText ?? "").Trim();
        var accent = AccentForKind(k, IsTriggered);

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var cy = h * 0.5;

        if (k.Contains("门", StringComparison.Ordinal) || k.Contains("窗", StringComparison.Ordinal))
        {
            var gap = IsTriggered ? 18.0 + Math.Sin(_pulse * Math.PI * 2) * 3.0 : 3.0;
            ctx.DrawRectangle(new SolidColorBrush(accent), null,
                new RoundedRect(new Rect(cx - gap - 18, cy - 18, 18, 36), 5));
            ctx.DrawRectangle(new SolidColorBrush(isLight ? Color.Parse("#CBD5E1") : Color.Parse("#334155")), null,
                new RoundedRect(new Rect(cx + gap, cy - 18, 10, 36), 4));
            return;
        }

        if (k.Contains("温", StringComparison.Ordinal) || k.Contains("湿", StringComparison.Ordinal))
        {
            var level = 0.58 + 0.14 * Math.Sin(_pulse * Math.PI * 2);
            // 左侧温度计液柱
            var tx = cx - 20;
            ctx.DrawRectangle(new SolidColorBrush(border), null, new RoundedRect(new Rect(tx - 4, cy - 22, 8, 34), 4));
            var fh = 28 * level;
            ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#FB923C")), null,
                new RoundedRect(new Rect(tx - 2.5, cy + 10 - fh, 5, fh), 2.5));
            ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#FB923C")), null, new Point(tx, cy + 13), 7, 7);
            // 右侧水滴
            var wx = cx + 20;
            var dropGeo = new StreamGeometry();
            using (var sg = dropGeo.Open())
            {
                sg.BeginFigure(new Point(wx, cy - 16), true);
                sg.QuadraticBezierTo(new Point(wx + 14, cy + 2), new Point(wx, cy + 16));
                sg.QuadraticBezierTo(new Point(wx - 14, cy + 2), new Point(wx, cy - 16));
            }
            ctx.DrawGeometry(new SolidColorBrush(Color.FromArgb(190, 56, 189, 248)), null, dropGeo);
            return;
        }

        if (k.Contains("光", StringComparison.Ordinal))
        {
            var r = 11.0;
            var rayLen = 6.0 + 3.0 * Math.Sin(_pulse * Math.PI * 2);
            var rayPen = new Pen(new SolidColorBrush(accent), 2.2, lineCap: PenLineCap.Round);
            for (var i = 0; i < 8; i++)
            {
                var rad = (i * 45.0 + _pulse * 30.0) * Math.PI / 180.0;
                ctx.DrawLine(rayPen,
                    new Point(cx + Math.Cos(rad) * (r + 5), cy + Math.Sin(rad) * (r + 5)),
                    new Point(cx + Math.Cos(rad) * (r + 5 + rayLen), cy + Math.Sin(rad) * (r + 5 + rayLen)));
            }
            ctx.DrawEllipse(new SolidColorBrush(accent), null, new Point(cx, cy), r, r);
            return;
        }

        if (k.Contains("水", StringComparison.Ordinal))
        {
            if (IsTriggered)
            {
                for (var i = 0; i < 2; i++)
                {
                    var p = (_pulse + i * 0.5) % 1.0;
                    var alpha = (byte)((1.0 - p) * 165);
                    ctx.DrawEllipse(null,
                        new Pen(new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B)), 2),
                        new Point(cx, cy + 10), 14 + p * 32, 6 + p * 10);
                }
            }
            var dropGeo = new StreamGeometry();
            using (var sg = dropGeo.Open())
            {
                sg.BeginFigure(new Point(cx, cy - 18), true);
                sg.QuadraticBezierTo(new Point(cx + 12, cy - 2), new Point(cx, cy + 12));
                sg.QuadraticBezierTo(new Point(cx - 12, cy - 2), new Point(cx, cy - 18));
            }
            ctx.DrawGeometry(new SolidColorBrush(accent), null, dropGeo);
            return;
        }

        if (k.Contains("烟", StringComparison.Ordinal) || k.Contains("气", StringComparison.Ordinal))
        {
            if (IsTriggered)
            {
                for (var i = 0; i < 3; i++)
                {
                    var p = (_pulse + i / 3.0) % 1.0;
                    var alpha = (byte)((1.0 - p) * 170);
                    ctx.DrawEllipse(null,
                        new Pen(new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B)), 2.2),
                        new Point(cx, cy), 12 + p * Math.Min(w, h) * 0.36, 12 + p * Math.Min(w, h) * 0.36);
                }
            }
            ctx.DrawEllipse(new SolidColorBrush(isLight ? Color.Parse("#FFFFFF") : Color.Parse("#232836")),
                new Pen(new SolidColorBrush(accent), 2.5), new Point(cx, cy), 16, 16);
            ctx.DrawEllipse(new SolidColorBrush(accent), null, new Point(cx, cy), 6, 6);
            return;
        }

        // 默认人体 / 人在传感器：旋转雷达扫描扇区 + 脉冲波环
        var radarR = Math.Min(w, h) * 0.36;
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(border), 1.4), new Point(cx, cy), radarR, radarR);
        if (IsTriggered)
        {
            var angle = _pulse * Math.PI * 2;
            var sx = cx + Math.Cos(angle) * radarR;
            var sy = cy + Math.Sin(angle) * radarR;
            ctx.DrawLine(new Pen(new SolidColorBrush(accent), 2.2, lineCap: PenLineCap.Round),
                new Point(cx, cy), new Point(sx, sy));
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(70, accent.R, accent.G, accent.B)), null,
                new Point(cx, cy), radarR * _pulse, radarR * _pulse);
        }
        ctx.DrawEllipse(new SolidColorBrush(accent), new Pen(new SolidColorBrush(bg), 2),
            new Point(cx, cy), 8, 8);
    }
}
