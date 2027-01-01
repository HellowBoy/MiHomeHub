// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace MiHomeHub.Controls;

/// <summary>
/// 温控面板可视化：左盘右览双区布局——
/// 左侧为带 24 道精密刻度、模式配色与动态光环的旋转温控圆盘，
/// 右侧展示当前模式状态胶囊、室温/湿度环境读数与舒适区间提示。
/// </summary>
public sealed class ThermostatVisual : Control
{
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<ThermostatVisual, bool>(nameof(IsOn));

    public static readonly StyledProperty<double> TargetTempProperty =
        AvaloniaProperty.Register<ThermostatVisual, double>(nameof(TargetTemp), 22.0);

    public static readonly StyledProperty<string?> ModeTextProperty =
        AvaloniaProperty.Register<ThermostatVisual, string?>(nameof(ModeText));

    public static readonly StyledProperty<double> CurrentTempProperty =
        AvaloniaProperty.Register<ThermostatVisual, double>(nameof(CurrentTemp), double.NaN);

    public static readonly StyledProperty<double> CurrentHumidityProperty =
        AvaloniaProperty.Register<ThermostatVisual, double>(nameof(CurrentHumidity), double.NaN);

    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }
    public double TargetTemp { get => GetValue(TargetTempProperty); set => SetValue(TargetTempProperty, value); }
    public string? ModeText { get => GetValue(ModeTextProperty); set => SetValue(ModeTextProperty, value); }
    public double CurrentTemp { get => GetValue(CurrentTempProperty); set => SetValue(CurrentTempProperty, value); }
    public double CurrentHumidity { get => GetValue(CurrentHumidityProperty); set => SetValue(CurrentHumidityProperty, value); }

    private double _pulse;
    private double _displayTemp = 22.0;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static ThermostatVisual()
    {
        AffectsRender<ThermostatVisual>(IsOnProperty, TargetTempProperty, ModeTextProperty, CurrentTempProperty, CurrentHumidityProperty);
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
        if (change.Property == IsOnProperty || change.Property == TargetTempProperty || change.Property == ModeTextProperty)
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

    /// <summary>优先按运行模式匹配配色，无模式信息时回退到温度区间配色。</summary>
    public static Color AccentForMode(string? modeText, double temp, bool isOn)
    {
        if (!isOn) return Color.Parse("#64748B");
        var m = (modeText ?? "").Trim();
        if (m.Contains("热", StringComparison.Ordinal)) return Color.Parse("#FB923C");
        if (m.Contains("冷", StringComparison.Ordinal)) return Color.Parse("#38BDF8");
        if (m.Contains("湿", StringComparison.Ordinal)) return Color.Parse("#2DD4BF");
        if (m.Contains("风", StringComparison.Ordinal)) return Color.Parse("#34D399");
        return AccentForTemp(temp, true);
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

        var target = ClampTemp(TargetTemp);
        _displayTemp += (target - _displayTemp) * Math.Min(1.0, dt * 7.5);
        if (IsOn) _pulse = (_pulse + dt * 0.52) % 1.0;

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
        var panelBg = isLight ? Color.Parse("#FFFFFF") : Color.Parse("#1C2130");
        var border = isLight ? Color.Parse("#CBD5E1") : Color.Parse("#2C3346");
        var muted = isLight ? Color.Parse("#64748B") : Color.Parse("#94A3B8");
        var primary = isLight ? Color.Parse("#0F172A") : Color.Parse("#F1F5F9");
        var accent = AccentForMode(ModeText, _displayTemp, IsOn);
        var t = _pulse * Math.PI * 2;

        // 宽屏使用「左圆盘 + 右信息列」均衡布局，避免两侧大面积留白
        var splitLayout = w >= 220;
        var panelR = Math.Clamp(Math.Min(h * 0.42, splitLayout ? 56.0 : w * 0.36), 34.0, 56.0);
        var cx = splitLayout ? Math.Max(panelR + 22, w * 0.30) : w * 0.5;
        var cy = h * 0.5;

        // 温控面板呼吸径向光晕（随模式变色）
        if (IsOn)
        {
            var glowR = panelR + 18 + 4 * Math.Sin(t);
            var aura = new RadialGradientBrush
            {
                Center = new RelativePoint(cx, cy, RelativeUnit.Absolute),
                GradientOrigin = new RelativePoint(cx, cy, RelativeUnit.Absolute),
                RadiusX = new RelativeScalar(glowR, RelativeUnit.Absolute),
                RadiusY = new RelativeScalar(glowR, RelativeUnit.Absolute),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.FromArgb((byte)(72 + 24 * Math.Sin(t)), accent.R, accent.G, accent.B), 0.0),
                    new GradientStop(Color.FromArgb((byte)(28 + 10 * Math.Sin(t)), accent.R, accent.G, accent.B), 0.62),
                    new GradientStop(Color.FromArgb(0, accent.R, accent.G, accent.B), 1.0),
                }
            };
            ctx.DrawEllipse(aura, null, new Point(cx, cy), glowR, glowR);
        }

        // 圆形玻璃表盘主体
        var dialBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(cx - panelR, cy - panelR, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(cx + panelR, cy + panelR, RelativeUnit.Absolute),
            GradientStops = new GradientStops
            {
                new GradientStop(isLight ? Color.Parse("#FFFFFF") : Color.Parse("#252B3D"), 0.0),
                new GradientStop(panelBg, 0.7),
                new GradientStop(isLight ? Color.Parse("#EDF2F7") : Color.Parse("#151924"), 1.0),
            }
        };
        ctx.DrawEllipse(dialBrush, new Pen(new SolidColorBrush(IsOn ? Color.FromArgb(140, accent.R, accent.G, accent.B) : border), 1.4),
            new Point(cx, cy), panelR, panelR);

        // 24 道精密刻度线（135° -> 405°）
        var frac = TempFraction(_displayTemp);
        var tickOuter = panelR - 6.0;
        for (var i = 0; i <= 24; i++)
        {
            var deg = 135.0 + (270.0 * i / 24.0);
            var rad = deg * Math.PI / 180.0;
            var isMajor = i % 6 == 0;
            var len = isMajor ? 5.2 : 3.2;
            var active = i / 24.0 <= frac + 0.01 && IsOn;
            var tc = active
                ? accent
                : (isLight ? Color.FromArgb(120, 148, 163, 184) : Color.FromArgb(90, 100, 116, 139));
            ctx.DrawLine(new Pen(new SolidColorBrush(tc), isMajor ? 1.6 : 1.0, lineCap: PenLineCap.Round),
                new Point(cx + Math.Cos(rad) * (tickOuter - len), cy + Math.Sin(rad) * (tickOuter - len)),
                new Point(cx + Math.Cos(rad) * tickOuter, cy + Math.Sin(rad) * tickOuter));
        }

        // 底层轨道弧
        var arcR = panelR - 14.5;
        DrawArc(ctx, cx, cy, arcR, 135, 270,
            new Pen(new SolidColorBrush(isLight ? Color.Parse("#E2E8F0") : Color.Parse("#2B3347")), 4.8, lineCap: PenLineCap.Round));

        // 有效温控进度弧 + 光点流动
        var sweep = Math.Max(8, 270 * frac);
        DrawArc(ctx, cx, cy, arcR, 135, sweep,
            new Pen(new SolidColorBrush(accent), 4.8, lineCap: PenLineCap.Round));

        if (IsOn)
        {
            var flowDeg = 135 + sweep * _pulse;
            var flowRad = flowDeg * Math.PI / 180.0;
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)), null,
                new Point(cx + Math.Cos(flowRad) * arcR, cy + Math.Sin(flowRad) * arcR), 2.1, 2.1);
        }

        // 弧尾旋钮圆点
        var endRad = (135 + sweep) * Math.PI / 180.0;
        var kx = cx + Math.Cos(endRad) * arcR;
        var ky = cy + Math.Sin(endRad) * arcR;
        ctx.DrawEllipse(new SolidColorBrush(accent), new Pen(new SolidColorBrush(panelBg), 1.8),
            new Point(kx, ky), 5.0, 5.0);
        ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)), null,
            new Point(kx, ky), 1.8, 1.8);

        // 表盘中心大号目标温度 + 副标签
        var tempFt = MakeText($"{_displayTemp:0.#}°", Math.Max(18, panelR * 0.44), FontWeight.Bold, primary);
        ctx.DrawText(tempFt, new Point(cx - tempFt.Width * 0.5, cy - tempFt.Height * 0.56));

        var subLabel = IsOn ? "目标温度" : "已关机";
        var subFt = MakeText(subLabel, 9.5, FontWeight.Medium, muted);
        ctx.DrawText(subFt, new Point(cx - subFt.Width * 0.5, cy + panelR * 0.24));

        // 底部量程端值（5° / 35°）
        var minFt = MakeText("5°", 8.5, FontWeight.Normal, muted);
        var maxFt = MakeText("35°", 8.5, FontWeight.Normal, muted);
        ctx.DrawText(minFt, new Point(cx - panelR * 0.44 - minFt.Width * 0.5, cy + panelR * 0.62));
        ctx.DrawText(maxFt, new Point(cx + panelR * 0.44 - maxFt.Width * 0.5, cy + panelR * 0.62));

        // ---- 右侧：模式状态与环境读数信息列 ----
        if (!splitLayout) return;

        var rx = cx + panelR + 24.0;
        var rw = Math.Max(60.0, w - rx - 8.0);
        var ry = cy - 36.0;

        // 1. 模式状态胶囊
        var modeName = (ModeText ?? "").Trim();
        var statusLabel = !IsOn
            ? "待机已关闭"
            : (string.IsNullOrEmpty(modeName) ? "运行中" : $"{modeName}中");
        var pillW = Math.Min(rw, 108.0);
        var pillRect = new Rect(rx, ry, pillW, 24);
        ctx.DrawRectangle(
            new SolidColorBrush(Color.FromArgb(isLight ? (byte)32 : (byte)42, accent.R, accent.G, accent.B)),
            new Pen(new SolidColorBrush(Color.FromArgb(110, accent.R, accent.G, accent.B)), 1.0),
            new RoundedRect(pillRect, 12));

        var dotAlpha = IsOn ? (byte)(170 + 85 * Math.Sin(t)) : (byte)150;
        ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(dotAlpha, accent.R, accent.G, accent.B)),
            null, new Point(rx + 12, ry + 12), 3.4, 3.4);
        var pillFt = MakeText(statusLabel, 11.5, FontWeight.SemiBold, IsOn ? accent : muted);
        ctx.DrawText(pillFt, new Point(rx + 21, ry + (24 - pillFt.Height) * 0.5));

        // 2. 环境温度 / 湿度（有真实读数时显示，否则展示舒适度判定）
        var infoY = ry + 34.0;
        var hasAmbient = !double.IsNaN(CurrentTemp) && CurrentTemp > -40 && CurrentTemp < 80;
        var hasHum = !double.IsNaN(CurrentHumidity) && CurrentHumidity >= 0 && CurrentHumidity <= 100;

        if (hasAmbient)
        {
            var roomFt = MakeText($"当前室温  {CurrentTemp:0.#}℃", 11.5, FontWeight.Medium, primary);
            ctx.DrawText(roomFt, new Point(rx, infoY));
            infoY += 20.0;
        }
        if (hasHum)
        {
            var humFt = MakeText($"当前湿度  {CurrentHumidity:0}%", 11.5, FontWeight.Medium, primary);
            ctx.DrawText(humFt, new Point(rx, infoY));
            infoY += 20.0;
        }

        // 3. 舒适度区间提示
        var comfortText = _displayTemp <= 19.0
            ? "偏凉 · 建议 20–26°"
            : _displayTemp <= 25.5
                ? "舒适区间 · 节能"
                : "偏暖 · 建议 20–26°";
        var comfortFt = MakeText(comfortText, 10.5, FontWeight.Normal, muted);
        ctx.DrawText(comfortFt, new Point(rx, infoY + (hasAmbient || hasHum ? 2 : 4)));

        // 底部迷你温区色条
        var barY = infoY + (hasAmbient || hasHum ? 20 : 22);
        var barW = Math.Min(rw, 128.0);
        if (barY + 5 < h - 4)
        {
            var grad = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(rx, barY, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(rx + barW, barY, RelativeUnit.Absolute),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.Parse("#38BDF8"), 0.0),
                    new GradientStop(Color.Parse("#34D399"), 0.5),
                    new GradientStop(Color.Parse("#FB923C"), 1.0),
                }
            };
            ctx.DrawRectangle(grad, null, new RoundedRect(new Rect(rx, barY, barW, 4), 2));
            var markerX = rx + barW * frac;
            ctx.DrawEllipse(new SolidColorBrush(primary), new Pen(new SolidColorBrush(panelBg), 1.4),
                new Point(markerX, barY + 2), 4.0, 4.0);
        }
    }

    private static FormattedText MakeText(string text, double size, FontWeight weight, Color color) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI", FontStyle.Normal, weight), size, new SolidColorBrush(color));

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
