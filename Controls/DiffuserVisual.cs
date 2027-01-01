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
/// 香薰机 / 加湿器可视化：极简陶瓷机身 + 呼吸氛围灯环 + 超声波分层雾柱与袅袅水汽。
/// </summary>
public sealed class DiffuserVisual : Control
{
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<DiffuserVisual, bool>(nameof(IsOn));

    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }

    private double _mistPhase;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static DiffuserVisual()
    {
        AffectsRender<DiffuserVisual>(IsOnProperty);
    }

    public DiffuserVisual()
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
        _mistPhase = (_mistPhase + dt * 0.58) % 1.0;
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

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var baseY = h - 12.0;
        var bodyH = 40.0;
        var topY = baseY - bodyH;
        var t = _mistPhase * Math.PI * 2;

        // 底部柔和环境光晕与投影
        if (IsOn)
        {
            var glowAlpha = (byte)(62 + 22 * Math.Sin(t));
            var aura = new RadialGradientBrush
            {
                Center = new RelativePoint(cx, baseY - 12, RelativeUnit.Absolute),
                GradientOrigin = new RelativePoint(cx, baseY - 12, RelativeUnit.Absolute),
                RadiusX = new RelativeScalar(64, RelativeUnit.Absolute),
                RadiusY = new RelativeScalar(34, RelativeUnit.Absolute),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.FromArgb(glowAlpha, 56, 189, 248), 0.0),
                    new GradientStop(Color.FromArgb((byte)(glowAlpha * 0.35), 167, 139, 250), 0.55),
                    new GradientStop(Color.FromArgb(0, 56, 189, 248), 1.0),
                }
            };
            ctx.DrawEllipse(aura, null, new Point(cx, baseY - 10), 64, 34);
        }
        ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(isLight ? (byte)36 : (byte)85, 0, 0, 0)),
            null, new Point(cx, baseY + 1), 30, 5);

        // 分层超声波雾柱与飘散水汽（仅开启时）
        if (IsOn)
        {
            // 核心柔和雾柱
            var colGeo = new StreamGeometry();
            using (var sg = colGeo.Open())
            {
                sg.BeginFigure(new Point(cx - 5, topY + 2), true);
                sg.CubicBezierTo(
                    new Point(cx - 10 + Math.Sin(t) * 3, topY - 18),
                    new Point(cx - 16 + Math.Cos(t) * 4, topY - 38),
                    new Point(cx - 12, 10));
                sg.LineTo(new Point(cx + 12, 10));
                sg.CubicBezierTo(
                    new Point(cx + 16 + Math.Cos(t) * 4, topY - 38),
                    new Point(cx + 10 + Math.Sin(t) * 3, topY - 18),
                    new Point(cx + 5, topY + 2));
                sg.EndFigure(true);
            }
            var colBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(cx, topY + 2, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(cx, 8, RelativeUnit.Absolute),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.FromArgb(isLight ? (byte)115 : (byte)125, 125, 211, 252), 0.0),
                    new GradientStop(Color.FromArgb(isLight ? (byte)65 : (byte)70, 224, 242, 254), 0.55),
                    new GradientStop(Color.FromArgb(0, 224, 242, 254), 1.0),
                }
            };
            ctx.DrawGeometry(colBrush, null, colGeo);

            // 9 团分层飘散雾云（渐显 -> 扩散 -> 渐隐）
            for (var i = 0; i < 9; i++)
            {
                var p = (_mistPhase + i / 9.0) % 1.0;
                var env = Math.Sin(p * Math.PI); // 首尾自然淡入淡出
                var sway = Math.Sin(p * Math.PI * 2.4 + i * 1.3) * (4.0 + p * 18.0);
                var y = topY - 3.0 - p * (topY - 10.0);
                var x = cx + sway;
                var rx = 5.0 + p * 14.0;
                var ry = rx * 0.62;
                var alpha = (byte)(env * (isLight ? 95 : 88));
                var c = i % 2 == 0
                    ? Color.FromArgb(alpha, 186, 230, 253)
                    : Color.FromArgb(alpha, 224, 242, 254);
                ctx.DrawEllipse(new SolidColorBrush(c), null, new Point(x, y), rx, ry);
            }

            // 出雾口微光水珠点
            for (var i = 0; i < 4; i++)
            {
                var p = (_mistPhase * 1.6 + i * 0.25) % 1.0;
                var dx = Math.Sin(i * 2.1 + t) * (4.0 + p * 9.0);
                var dy = topY - 4.0 - p * 26.0;
                var alpha = (byte)((1.0 - p) * 180);
                ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(alpha, 224, 242, 254)),
                    null, new Point(cx + dx, dy), 1.6, 1.6);
            }
        }

        // 极简陶瓷收口机身
        var bodyGeo = new StreamGeometry();
        using (var sg = bodyGeo.Open())
        {
            sg.BeginFigure(new Point(cx - 19, topY + 2), true);
            sg.LineTo(new Point(cx + 19, topY + 2));
            sg.QuadraticBezierTo(new Point(cx + 28, topY + 18), new Point(cx + 25, baseY - 2));
            sg.QuadraticBezierTo(new Point(cx, baseY + 3), new Point(cx - 25, baseY - 2));
            sg.QuadraticBezierTo(new Point(cx - 28, topY + 18), new Point(cx - 19, topY + 2));
            sg.EndFigure(true);
        }
        var bodyBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(cx - 26, topY, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(cx + 26, baseY, RelativeUnit.Absolute),
            GradientStops = new GradientStops
            {
                new GradientStop(isLight ? Color.Parse("#FFFFFF") : Color.Parse("#343B4F"), 0.0),
                new GradientStop(isLight ? Color.Parse("#EDF2F7") : Color.Parse("#232939"), 0.55),
                new GradientStop(isLight ? Color.Parse("#CBD5E1") : Color.Parse("#191E2B"), 1.0),
            }
        };
        ctx.DrawGeometry(bodyBrush, new Pen(new SolidColorBrush(border), 1.1), bodyGeo);

        // 机身左侧陶瓷高光
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(isLight ? (byte)170 : (byte)55, 255, 255, 255)), 2.2,
                lineCap: PenLineCap.Round),
            new Point(cx - 14, topY + 10), new Point(cx - 16, baseY - 10));

        // 顶部出雾盖环与出雾口
        ctx.DrawEllipse(new SolidColorBrush(isLight ? Color.Parse("#E2E8F0") : Color.Parse("#2C3346")),
            new Pen(new SolidColorBrush(border), 1.0), new Point(cx, topY + 2), 19, 4.5);
        ctx.DrawEllipse(
            new SolidColorBrush(IsOn ? Color.Parse("#38BDF8") : (isLight ? Color.Parse("#94A3B8") : Color.Parse("#475569"))),
            null, new Point(cx, topY + 2), 6.5, 2.2);

        // 腰部呼吸氛围灯带
        var bandY = topY + 27.0;
        var bandAlpha = IsOn ? (byte)(185 + 65 * Math.Sin(t)) : (byte)90;
        var bandColor = IsOn
            ? Color.FromArgb(bandAlpha, 56, 189, 248)
            : (isLight ? Color.Parse("#CBD5E1") : Color.Parse("#334155"));
        ctx.DrawLine(new Pen(new SolidColorBrush(bandColor), 2.4, lineCap: PenLineCap.Round),
            new Point(cx - 18, bandY), new Point(cx + 18, bandY));
    }
}
