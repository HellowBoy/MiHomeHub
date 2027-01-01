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
/// 全品类传感器可视化：按 <see cref="KindText"/> 渲染专属造型与动态反馈：
/// - 门窗/门磁：双磁块分离/闭合
/// - 人体/人在：雷达扇区扫描 + 目标光点
/// - 温湿度：玻璃温度计液柱 + 动态水波纹湿度滴
/// - 光照：太阳光芒脉冲
/// - 水浸：3/4 视角圆盘卫士 + 下落水滴与三层水波涟漪
/// - 天然气卫士：方圆壁挂式燃气探测面板 + 金属格栅 + 状态灯带 / 报警火焰声波
/// - 烟感：吸顶式光学烟感圆顶 + 辐射百叶孔 + 升腾烟雾与红色报警波环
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
               || k.Contains("光", StringComparison.Ordinal)
               || k.Contains("气", StringComparison.Ordinal)
               || k.Contains("烟", StringComparison.Ordinal)
               || k.Contains("水", StringComparison.Ordinal);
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
        var speed = IsTriggered ? 0.92 : 0.48;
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
        var bg = isLight ? Color.Parse("#EEF3F8") : Color.Parse("#121620");
        var border = isLight ? Color.Parse("#CBD5E1") : Color.Parse("#2B3142");
        var k = (KindText ?? "").Trim();
        var accent = AccentForKind(k, IsTriggered);

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var cy = h * 0.5;
        var t = _pulse * Math.PI * 2;

        if (k.Contains("门", StringComparison.Ordinal) || k.Contains("窗", StringComparison.Ordinal))
        {
            var gap = IsTriggered ? 18.0 + Math.Sin(t) * 3.0 : 3.0;
            ctx.DrawRectangle(new SolidColorBrush(accent), null,
                new RoundedRect(new Rect(cx - gap - 18, cy - 18, 18, 36), 5));
            ctx.DrawRectangle(new SolidColorBrush(isLight ? Color.Parse("#CBD5E1") : Color.Parse("#334155")), null,
                new RoundedRect(new Rect(cx + gap, cy - 18, 10, 36), 4));
            return;
        }

        if (k.Contains("温", StringComparison.Ordinal) || k.Contains("湿", StringComparison.Ordinal))
        {
            RenderTempHumidity(ctx, cx, cy, isLight, border, t);
            return;
        }

        if (k.Contains("光", StringComparison.Ordinal))
        {
            var r = 11.0;
            var rayLen = 6.0 + 3.0 * Math.Sin(t);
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
            RenderWaterLeak(ctx, cx, cy, w, h, isLight, border, accent, t);
            return;
        }

        if (k.Contains("气", StringComparison.Ordinal) || k.Contains("甲烷", StringComparison.Ordinal))
        {
            RenderGasGuard(ctx, cx, cy, w, h, isLight, border, accent, t);
            return;
        }

        if (k.Contains("烟", StringComparison.Ordinal))
        {
            RenderSmokeDetector(ctx, cx, cy, w, h, isLight, border, accent, t);
            return;
        }

        // 默认人体 / 人在传感器：旋转雷达扫描扇区 + 脉冲波环
        var radarR = Math.Min(w, h) * 0.36;
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(border), 1.4), new Point(cx, cy), radarR, radarR);
        if (IsTriggered)
        {
            var angle = t;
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

    private void RenderTempHumidity(DrawingContext ctx, double cx, double cy, bool isLight, Color border, double t)
    {
        var level = 0.62 + 0.14 * Math.Sin(t);
        var divColor = isLight ? Color.FromArgb(90, 148, 163, 184) : Color.FromArgb(65, 100, 116, 139);
        ctx.DrawLine(new Pen(new SolidColorBrush(divColor), 1), new Point(cx, cy - 22), new Point(cx, cy + 22));

        // 左侧：玻璃温度计 + 刻度 + 呼吸液柱
        var tx = cx - 30.0;
        var tubeBrush = isLight ? Color.Parse("#FFFFFF") : Color.Parse("#1F2533");
        ctx.DrawRectangle(new SolidColorBrush(tubeBrush), new Pen(new SolidColorBrush(border), 1.3),
            new RoundedRect(new Rect(tx - 5.5, cy - 26, 11, 38), 5.5));

        // 右侧刻度线
        var tickPen = new Pen(new SolidColorBrush(isLight ? Color.Parse("#94A3B8") : Color.Parse("#475569")), 1.1,
            lineCap: PenLineCap.Round);
        for (var i = 0; i < 4; i++)
        {
            var ty = cy - 19 + i * 7.5;
            ctx.DrawLine(tickPen, new Point(tx + 8, ty), new Point(tx + (i % 2 == 0 ? 13 : 11), ty));
        }

        // 温度球光晕
        var bulbGlow = new RadialGradientBrush
        {
            Center = new RelativePoint(tx, cy + 16, RelativeUnit.Absolute),
            GradientOrigin = new RelativePoint(tx, cy + 16, RelativeUnit.Absolute),
            RadiusX = new RelativeScalar(18, RelativeUnit.Absolute),
            RadiusY = new RelativeScalar(18, RelativeUnit.Absolute),
            GradientStops = new GradientStops
            {
                new GradientStop(Color.FromArgb((byte)(80 + 35 * Math.Sin(t)), 251, 146, 60), 0.0),
                new GradientStop(Color.FromArgb(0, 251, 146, 60), 1.0),
            }
        };
        ctx.DrawEllipse(bulbGlow, null, new Point(tx, cy + 16), 18, 18);

        var fillBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(tx, cy + 16, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(tx, cy - 24, RelativeUnit.Absolute),
            GradientStops = new GradientStops
            {
                new GradientStop(Color.Parse("#F97316"), 0.0),
                new GradientStop(Color.Parse("#FB923C"), 0.55),
                new GradientStop(Color.Parse("#FBBF24"), 1.0),
            }
        };
        var fh = 30.0 * level;
        ctx.DrawRectangle(fillBrush, null, new RoundedRect(new Rect(tx - 2.6, cy + 12 - fh, 5.2, fh + 2), 2.6));
        ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#F97316")),
            new Pen(new SolidColorBrush(tubeBrush), 1.2), new Point(tx, cy + 15), 8.5, 8.5);
        ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(140, 255, 255, 255)), null,
            new Point(tx - 2.6, cy + 12.2), 2.2, 2.2);

        // 右侧：带动态波浪水位的湿度水滴
        var wx = cx + 30.0;
        var dropGeo = new StreamGeometry();
        using (var sg = dropGeo.Open())
        {
            sg.BeginFigure(new Point(wx, cy - 24), true);
            sg.CubicBezierTo(new Point(wx + 6, cy - 12), new Point(wx + 18, cy + 2), new Point(wx + 16, cy + 10));
            sg.QuadraticBezierTo(new Point(wx + 14, cy + 22), new Point(wx, cy + 22));
            sg.QuadraticBezierTo(new Point(wx - 14, cy + 22), new Point(wx - 16, cy + 10));
            sg.CubicBezierTo(new Point(wx - 18, cy + 2), new Point(wx - 6, cy - 12), new Point(wx, cy - 24));
            sg.EndFigure(true);
        }

        var dropBg = isLight ? Color.FromArgb(45, 56, 189, 248) : Color.FromArgb(32, 56, 189, 248);
        ctx.DrawGeometry(new SolidColorBrush(dropBg), new Pen(new SolidColorBrush(Color.Parse("#38BDF8")), 1.6), dropGeo);

        // 裁剪水滴内部绘制晃动水波
        using (ctx.PushGeometryClip(dropGeo))
        {
            var waveY = cy + 3.0 + Math.Sin(t) * 2.2;
            var waveGeo = new StreamGeometry();
            using (var sg = waveGeo.Open())
            {
                sg.BeginFigure(new Point(wx - 20, cy + 26), true);
                sg.LineTo(new Point(wx - 20, waveY));
                sg.QuadraticBezierTo(new Point(wx - 8, waveY - 4.5 * Math.Cos(t)), new Point(wx, waveY));
                sg.QuadraticBezierTo(new Point(wx + 8, waveY + 4.5 * Math.Cos(t)), new Point(wx + 20, waveY));
                sg.LineTo(new Point(wx + 20, cy + 26));
                sg.EndFigure(true);
            }
            var waveBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(wx, waveY - 4, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(wx, cy + 24, RelativeUnit.Absolute),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.FromArgb(205, 56, 189, 248), 0.0),
                    new GradientStop(Color.FromArgb(230, 14, 165, 233), 1.0),
                }
            };
            ctx.DrawGeometry(waveBrush, null, waveGeo);
        }

        // 水滴高光弧线
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)), 1.8, lineCap: PenLineCap.Round),
            new Point(wx - 6.5, cy - 3), new Point(wx - 9.5, cy + 7));
    }

    private void RenderWaterLeak(DrawingContext ctx, double cx, double cy, double w, double h, bool isLight, Color border, Color accent, double t)
    {
        var floorY = cy + 16.0;

        // 触发态：扩大水洼与三层同心涟漪 + 下落水滴
        if (IsTriggered)
        {
            var puddleBrush = new RadialGradientBrush
            {
                Center = new RelativePoint(cx, floorY + 2, RelativeUnit.Absolute),
                GradientOrigin = new RelativePoint(cx, floorY + 2, RelativeUnit.Absolute),
                RadiusX = new RelativeScalar(Math.Min(w * 0.42, 86), RelativeUnit.Absolute),
                RadiusY = new RelativeScalar(16, RelativeUnit.Absolute),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.FromArgb(125, 56, 189, 248), 0.0),
                    new GradientStop(Color.FromArgb(40, 14, 165, 233), 0.65),
                    new GradientStop(Color.FromArgb(0, 14, 165, 233), 1.0),
                }
            };
            ctx.DrawEllipse(puddleBrush, null, new Point(cx, floorY + 2), Math.Min(w * 0.42, 86), 16);

            for (var i = 0; i < 3; i++)
            {
                var p = (_pulse + i / 3.0) % 1.0;
                var alpha = (byte)((1.0 - p) * 185);
                ctx.DrawEllipse(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(alpha, 56, 189, 248)), 1.8),
                    new Point(cx, floorY + 2), 26 + p * 46, 7 + p * 11);
            }

            // 下落小水滴
            var dp = _pulse;
            var dropY = (cy - 34) + dp * dp * 30.0;
            var dropAlpha = (byte)(dp < 0.9 ? 235 : 0);
            var fallGeo = new StreamGeometry();
            using (var sg = fallGeo.Open())
            {
                sg.BeginFigure(new Point(cx, dropY - 7), true);
                sg.QuadraticBezierTo(new Point(cx + 5, dropY), new Point(cx, dropY + 5));
                sg.QuadraticBezierTo(new Point(cx - 5, dropY), new Point(cx, dropY - 7));
                sg.EndFigure(true);
            }
            ctx.DrawGeometry(new SolidColorBrush(Color.FromArgb(dropAlpha, 56, 189, 248)), null, fallGeo);
        }
        else
        {
            // 待机态：轻微呼吸蓝环
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(isLight ? (byte)28 : (byte)65, 0, 0, 0)),
                null, new Point(cx, floorY + 3), 29, 6);
            var calmR = 26 + 5 * (0.5 + 0.5 * Math.Sin(t));
            ctx.DrawEllipse(null,
                new Pen(new SolidColorBrush(Color.FromArgb((byte)(35 + 25 * Math.Sin(t)), 56, 189, 248)), 1.1),
                new Point(cx, floorY + 2), calmR, calmR * 0.25);
        }

        // 3/4 视角低矮圆盘水浸卫士
        var puckTop = isLight ? Color.Parse("#FFFFFF") : Color.Parse("#2B3245");
        var puckSide = isLight ? Color.Parse("#CBD5E1") : Color.Parse("#1A202E");
        ctx.DrawRectangle(new SolidColorBrush(puckSide), new Pen(new SolidColorBrush(border), 1.0),
            new RoundedRect(new Rect(cx - 26, floorY - 12, 52, 13), 6));
        ctx.DrawEllipse(new SolidColorBrush(puckTop), new Pen(new SolidColorBrush(border), 1.1),
            new Point(cx, floorY - 11), 26, 8);

        // 顶部水滴徽标与状态环
        var ringColor = IsTriggered
            ? Color.FromArgb((byte)(170 + 80 * Math.Sin(t * 2)), 56, 189, 248)
            : Color.FromArgb((byte)(110 + 45 * Math.Sin(t)), 148, 163, 184);
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(ringColor), 1.8), new Point(cx, floorY - 11), 10, 3.4);
        ctx.DrawEllipse(new SolidColorBrush(IsTriggered ? accent : Color.Parse("#38BDF8")), null,
            new Point(cx, floorY - 11), 3.4, 1.6);

        // 底部双金属探针点
        var probeColor = IsTriggered ? Color.Parse("#38BDF8") : Color.Parse("#94A3B8");
        ctx.DrawEllipse(new SolidColorBrush(probeColor), null, new Point(cx - 11, floorY + 0.5), 2.2, 1.1);
        ctx.DrawEllipse(new SolidColorBrush(probeColor), null, new Point(cx + 11, floorY + 0.5), 2.2, 1.1);
    }

    private void RenderGasGuard(DrawingContext ctx, double cx, double cy, double w, double h, bool isLight, Color border, Color accent, double t)
    {
        var boxSize = 54.0;
        var rect = new Rect(cx - boxSize * 0.5, cy - boxSize * 0.5, boxSize, boxSize);

        if (IsTriggered)
        {
            // 报警脉冲声波环
            for (var i = 0; i < 3; i++)
            {
                var p = (_pulse + i / 3.0) % 1.0;
                var alpha = (byte)((1.0 - p) * 185);
                var rad = 26 + p * Math.Min(w, h) * 0.42;
                ctx.DrawEllipse(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(alpha, 248, 113, 113)), 2.2),
                    new Point(cx, cy), rad, rad);
            }
        }

        // 方圆壁挂式天然气卫士机身
        var bodyBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(rect.Left, rect.Top, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(rect.Right, rect.Bottom, RelativeUnit.Absolute),
            GradientStops = new GradientStops
            {
                new GradientStop(isLight ? Color.Parse("#FFFFFF") : Color.Parse("#2D3448"), 0.0),
                new GradientStop(isLight ? Color.Parse("#E2E8F0") : Color.Parse("#1C2230"), 1.0),
            }
        };
        ctx.DrawRectangle(bodyBrush, new Pen(new SolidColorBrush(IsTriggered ? Color.Parse("#F87171") : border), 1.4),
            new RoundedRect(rect, 14));

        // 圆形金属格栅纹理
        var grillColor = isLight ? Color.Parse("#CBD5E1") : Color.Parse("#364059");
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(grillColor), 1.3), new Point(cx, cy - 3), 16, 16);
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(grillColor), 1.1), new Point(cx, cy - 3), 10.5, 10.5);

        // 中心图标：正常=绿色守护圆点，报警=跳动橙红火焰
        if (IsTriggered)
        {
            var flicker = 1.0 + 0.14 * Math.Sin(t * 3.0);
            var flameGeo = new StreamGeometry();
            using (var sg = flameGeo.Open())
            {
                sg.BeginFigure(new Point(cx, cy - 13 * flicker), true);
                sg.QuadraticBezierTo(new Point(cx + 8, cy - 3), new Point(cx + 5.5, cy + 4));
                sg.QuadraticBezierTo(new Point(cx, cy + 8), new Point(cx - 5.5, cy + 4));
                sg.QuadraticBezierTo(new Point(cx - 8, cy - 3), new Point(cx, cy - 13 * flicker));
                sg.EndFigure(true);
            }
            ctx.DrawGeometry(new SolidColorBrush(Color.Parse("#EF4444")), null, flameGeo);
            ctx.DrawEllipse(new SolidColorBrush(Color.Parse("#FDE047")), null, new Point(cx, cy + 1.5), 2.5, 3.2);
        }
        else
        {
            var okAlpha = (byte)(170 + 75 * (0.5 + 0.5 * Math.Sin(t)));
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(45, 52, 211, 153)), null, new Point(cx, cy - 3), 7.5, 7.5);
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(okAlpha, 52, 211, 153)), null, new Point(cx, cy - 3), 4, 4);
        }

        // 底部长条状态灯
        var ledColor = IsTriggered
            ? Color.FromArgb((byte)(150 + 105 * (0.5 + 0.5 * Math.Sin(t * 3.0))), 248, 113, 113)
            : Color.FromArgb((byte)(150 + 95 * (0.5 + 0.5 * Math.Sin(t))), 52, 211, 153);
        ctx.DrawLine(new Pen(new SolidColorBrush(ledColor), 2.8, lineCap: PenLineCap.Round),
            new Point(cx - 11, rect.Bottom - 8), new Point(cx + 11, rect.Bottom - 8));
    }

    private void RenderSmokeDetector(DrawingContext ctx, double cx, double cy, double w, double h, bool isLight, Color border, Color accent, double t)
    {
        var baseY = cy + 6.0;

        // 报警态：红色脉冲波环 + 升腾烟雾团
        if (IsTriggered)
        {
            for (var i = 0; i < 3; i++)
            {
                var p = (_pulse + i / 3.0) % 1.0;
                var alpha = (byte)((1.0 - p) * 185);
                var rad = 22 + p * Math.Min(w, h) * 0.42;
                ctx.DrawEllipse(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(alpha, 248, 113, 113)), 2.2),
                    new Point(cx, baseY - 2), rad, rad * 0.65);
            }

            // 升腾烟雾团
            for (var i = 0; i < 5; i++)
            {
                var p = (_pulse + i / 5.0) % 1.0;
                var env = Math.Sin(p * Math.PI);
                var sx = cx + Math.Sin(p * Math.PI * 2 + i * 1.4) * (14 + p * 18);
                var sy = baseY - 8 - p * 30.0;
                var r = 6 + p * 9.0;
                var a = (byte)(env * (isLight ? 95 : 80));
                ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(a, 148, 163, 184)), null, new Point(sx, sy), r, r * 0.65);
            }
        }

        // 吸顶式圆盘烟感底座
        var domeBrush = new RadialGradientBrush
        {
            Center = new RelativePoint(cx - 8, baseY - 12, RelativeUnit.Absolute),
            GradientOrigin = new RelativePoint(cx - 8, baseY - 12, RelativeUnit.Absolute),
            RadiusX = new RelativeScalar(34, RelativeUnit.Absolute),
            RadiusY = new RelativeScalar(28, RelativeUnit.Absolute),
            GradientStops = new GradientStops
            {
                new GradientStop(isLight ? Color.Parse("#FFFFFF") : Color.Parse("#363E54"), 0.0),
                new GradientStop(isLight ? Color.Parse("#E2E8F0") : Color.Parse("#1F2536"), 0.8),
                new GradientStop(isLight ? Color.Parse("#CBD5E1") : Color.Parse("#171C29"), 1.0),
            }
        };
        ctx.DrawEllipse(domeBrush, new Pen(new SolidColorBrush(IsTriggered ? Color.Parse("#F87171") : border), 1.4),
            new Point(cx, baseY), 28, 28);

        // 光学进烟百叶孔（12 条径向短刻度）
        var slatPen = new Pen(new SolidColorBrush(isLight ? Color.Parse("#94A3B8") : Color.Parse("#475569")), 1.8,
            lineCap: PenLineCap.Round);
        for (var i = 0; i < 12; i++)
        {
            var rad = i * 30.0 * Math.PI / 180.0;
            ctx.DrawLine(slatPen,
                new Point(cx + Math.Cos(rad) * 14, baseY + Math.Sin(rad) * 14),
                new Point(cx + Math.Cos(rad) * 21.5, baseY + Math.Sin(rad) * 21.5));
        }

        // 中心内凹光学灯眼
        ctx.DrawEllipse(new SolidColorBrush(isLight ? Color.Parse("#E2E8F0") : Color.Parse("#151926")),
            new Pen(new SolidColorBrush(border), 1.0), new Point(cx, baseY), 9.5, 9.5);

        if (IsTriggered)
        {
            var alpha = (byte)(170 + 85 * (0.5 + 0.5 * Math.Sin(t * 3.0)));
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(95, 248, 113, 113)), null, new Point(cx, baseY), 11, 11);
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, 239, 68, 68)), null, new Point(cx, baseY), 5.2, 5.2);
        }
        else
        {
            var okAlpha = (byte)(130 + 95 * (0.5 + 0.5 * Math.Sin(t)));
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(okAlpha, 52, 211, 153)), null, new Point(cx, baseY), 3.6, 3.6);
        }
    }
}
