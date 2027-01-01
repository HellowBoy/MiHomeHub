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
/// 温控面板可视化：壁挂式圆盘温控器，展示环形温控弧、目标温度刻度和柔和冷暖呼吸光晕。
/// </summary>
public sealed class ThermostatVisual : Control
{
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<ThermostatVisual, bool>(nameof(IsOn));

    public static readonly StyledProperty<double> TargetTempProperty =
        AvaloniaProperty.Register<ThermostatVisual, double>(nameof(TargetTemp), 22.0);

    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }
    public double TargetTemp { get => GetValue(TargetTempProperty); set => SetValue(TargetTempProperty, value); }

    private double _pulse;
    private double _displayTemp = 22.0;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static ThermostatVisual()
    {
        AffectsRender<ThermostatVisual>(IsOnProperty, TargetTempProperty);
    }

    public ThermostatVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _displayTemp = ClampTemp(TargetTemp);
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
        if (change.Property == IsOnProperty || change.Property == TargetTempProperty)
        {
            if (VisualRoot == null)
            {
                _displayTemp = ClampTemp(TargetTemp);
                return;
            }
            EnsureTimer();
        }
    }

    public static double ClampTemp(double t) => double.IsNaN(t) || t <= 0 ? 22.0 : Math.Clamp(t, 5.0, 35.0);

    /// <summary>归一化弧度比例（5°C = 0, 35°C = 1）。</summary>
    public static double TempFraction(double t) => (ClampTemp(t) - 5.0) / 30.0;

    /// <summary>按温度区间返回配色：低温冰蓝、舒适翠绿、升温暖橙。</summary>
    public static Color AccentForTemp(double temp, bool isOn)
    {
        if (!isOn) return Color.Parse("#64748B");
        var t = ClampTemp(temp);
        if (t <= 19.0) return Color.Parse("#38BDF8");
        if (t <= 25.0) return Color.Parse("#34D399");
        return Color.Parse("#FB923C");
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

        var target = ClampTemp(TargetTemp);
        _displayTemp += (target - _displayTemp) * Math.Min(1.0, dt * 7.0);
        if (IsOn) _pulse = (_pulse + dt * 2.0) % (Math.PI * 2);

        InvalidateVisual();
        if (!IsOn && Math.Abs(_displayTemp - target) < 0.02)
        {
            _displayTemp = target;
            StopTimer();
        }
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
        var body = isLight ? Color.Parse("#FFFFFF") : Color.Parse("#1E2330");
        var accent = AccentForTemp(_displayTemp, IsOn);

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var cy = h * 0.5;
        var panelR = Math.Min(w, h) * 0.39;

        // 温控面板呼吸背景光晕
        if (IsOn)
        {
            var glowAlpha = (byte)(36 + 22 * (0.5 + 0.5 * Math.Sin(_pulse)));
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(glowAlpha, accent.R, accent.G, accent.B)),
                null, new Point(cx, cy), panelR + 10, panelR + 10);
        }

        // 圆形玻璃面板
        ctx.DrawEllipse(new SolidColorBrush(body), new Pen(new SolidColorBrush(border), 1.6),
            new Point(cx, cy), panelR, panelR);

        // 底层轨道弧（135° -> 405°）
        var arcR = panelR - 8;
        DrawArc(ctx, cx, cy, arcR, 135, 270,
            new Pen(new SolidColorBrush(isLight ? Color.Parse("#E2E8F0") : Color.Parse("#2E3548")), 4.5, lineCap: PenLineCap.Round));

        // 有效温控进度弧
        var sweep = Math.Max(8, 270 * TempFraction(_displayTemp));
        DrawArc(ctx, cx, cy, arcR, 135, sweep,
            new Pen(new SolidColorBrush(accent), 4.5, lineCap: PenLineCap.Round));

        // 目标温度读数
        var text = $"{_displayTemp:0.#}°";
        var formatted = new FormattedText(
            text,
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface("Segoe UI", FontStyle.Normal, FontWeight.SemiBold),
            Math.Max(14, panelR * 0.44),
            new SolidColorBrush(isLight ? Color.Parse("#0F172A") : Color.Parse("#F1F5F9")));
        ctx.DrawText(formatted, new Point(cx - formatted.Width * 0.5, cy - formatted.Height * 0.52));

        // 弧尾指示圆点
        var endRad = (135 + sweep) * Math.PI / 180.0;
        var kx = cx + Math.Cos(endRad) * arcR;
        var ky = cy + Math.Sin(endRad) * arcR;
        ctx.DrawEllipse(new SolidColorBrush(accent), new Pen(new SolidColorBrush(body), 1.5),
            new Point(kx, ky), 4.5, 4.5);
    }

    private static void DrawArc(DrawingContext ctx, double cx, double cy, double r, double startDeg, double sweepDeg, Pen pen)
    {
        var startRad = startDeg * Math.PI / 180.0;
        var endRad = (startDeg + sweepDeg) * Math.PI / 180.0;
        var p0 = new Point(cx + Math.Cos(startRad) * r, cy + Math.Sin(startRad) * r);
        var p1 = new Point(cx + Math.Cos(endRad) * r, cy + Math.Sin(endRad) * r);
        var geo = new StreamGeometry();
        using (var sg = geo.Open())
        {
            sg.BeginFigure(p0, false);
            sg.ArcTo(p1, new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise);
        }
        ctx.DrawGeometry(null, pen, geo);
    }
}
