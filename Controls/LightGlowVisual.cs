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
/// 灯光亮度与色温可视化：现代吊灯造型，按 <see cref="IsOn"/>、<see cref="Brightness"/>（0–100）与
/// <see cref="ColorTemp"/>（Kelvin，2700–6500）平滑过渡体积光锥、桌面反射与冷暖色调。
/// </summary>
public sealed class LightGlowVisual : Control
{
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<LightGlowVisual, bool>(nameof(IsOn));

    public static readonly StyledProperty<double> BrightnessProperty =
        AvaloniaProperty.Register<LightGlowVisual, double>(nameof(Brightness), 100.0);

    public static readonly StyledProperty<double> ColorTempProperty =
        AvaloniaProperty.Register<LightGlowVisual, double>(nameof(ColorTemp), 4000.0);

    public bool IsOn
    {
        get => GetValue(IsOnProperty);
        set => SetValue(IsOnProperty, value);
    }

    public double Brightness
    {
        get => GetValue(BrightnessProperty);
        set => SetValue(BrightnessProperty, value);
    }

    public double ColorTemp
    {
        get => GetValue(ColorTempProperty);
        set => SetValue(ColorTempProperty, value);
    }

    private double _displayLevel;
    private double _displayTemp = 4000.0;
    private double _breathPhase;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static LightGlowVisual()
    {
        AffectsRender<LightGlowVisual>(IsOnProperty, BrightnessProperty, ColorTempProperty);
    }

    public LightGlowVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _displayLevel = TargetLevel();
        _displayTemp = ClampTemp(ColorTemp);
        if (IsOn || _displayLevel > 0.005) EnsureTimer();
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
        if (change.Property == IsOnProperty || change.Property == BrightnessProperty || change.Property == ColorTempProperty)
        {
            if (VisualRoot == null)
            {
                _displayLevel = TargetLevel();
                _displayTemp = ClampTemp(ColorTemp);
                return;
            }
            EnsureTimer();
        }
    }

    private double TargetLevel() => IsOn ? Math.Clamp(Brightness, 0.0, 100.0) / 100.0 : 0.0;
    private static double ClampTemp(double k) => k <= 0 || double.IsNaN(k) ? 4000.0 : Math.Clamp(k, 2200.0, 6500.0);

    /// <summary>将色温（K）线性映射为暖琥珀 → 柔和白 → 冷日光 RGB。</summary>
    public static Color ColorFromKelvin(double kelvin)
    {
        var t = Math.Clamp((kelvin - 2700.0) / (6500.0 - 2700.0), 0.0, 1.0);
        // 暖色 (255, 190, 105) -> 中性白 (255, 244, 224) -> 冷白 (208, 232, 255)
        if (t <= 0.5)
        {
            var u = t * 2.0;
            return Color.FromRgb(255, (byte)(190 + 54 * u), (byte)(105 + 119 * u));
        }
        else
        {
            var u = (t - 0.5) * 2.0;
            return Color.FromRgb((byte)(255 - 47 * u), (byte)(244 - 12 * u), (byte)(224 + 31 * u));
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

        var targetLvl = TargetLevel();
        var targetK = ClampTemp(ColorTemp);
        var lerp = Math.Min(1.0, dt * 8.0);

        _displayLevel += (targetLvl - _displayLevel) * lerp;
        _displayTemp += (targetK - _displayTemp) * lerp;
        _breathPhase = (_breathPhase + dt * 0.42) % 1.0;
        InvalidateVisual();

        var settled = Math.Abs(_displayLevel - targetLvl) < 0.004 && Math.Abs(_displayTemp - targetK) < 8.0;
        if (settled && targetLvl <= 0.001)
        {
            _displayLevel = targetLvl;
            _displayTemp = targetK;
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
        var bg = isLight ? Color.Parse("#ECEFF5") : Color.Parse("#101219");
        var border = isLight ? Color.Parse("#CBD5E1") : Color.Parse("#2B3142");
        var fixtureDark = isLight ? Color.Parse("#334155") : Color.Parse("#475569");
        var fixtureMid = isLight ? Color.Parse("#64748B") : Color.Parse("#64748B");
        var cordColor = isLight ? Color.Parse("#475569") : Color.Parse("#525D75");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var rimY = 38.0;
        var floorY = h - 10.0;
        var rgb = ColorFromKelvin(_displayTemp);
        var breath = 1.0 + 0.045 * Math.Sin(_breathPhase * Math.PI * 2);
        var lvl = Math.Clamp(_displayLevel * breath, 0.0, 1.0);

        // 背景环境漫反射（仅亮灯时）
        if (_displayLevel > 0.01)
        {
            var ambientR = Math.Min(w * 0.44, 150.0) * (0.55 + 0.45 * lvl);
            var ambientBrush = new RadialGradientBrush
            {
                Center = new RelativePoint(cx, rimY + 6, RelativeUnit.Absolute),
                GradientOrigin = new RelativePoint(cx, rimY + 6, RelativeUnit.Absolute),
                RadiusX = new RelativeScalar(ambientR, RelativeUnit.Absolute),
                RadiusY = new RelativeScalar(Math.Max(40, h * 0.85), RelativeUnit.Absolute),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.FromArgb((byte)(lvl * (isLight ? 95 : 115)), rgb.R, rgb.G, rgb.B), 0.0),
                    new GradientStop(Color.FromArgb((byte)(lvl * (isLight ? 38 : 46)), rgb.R, rgb.G, rgb.B), 0.55),
                    new GradientStop(Color.FromArgb(0, rgb.R, rgb.G, rgb.B), 1.0),
                }
            };
            ctx.DrawRectangle(ambientBrush, null, new RoundedRect(new Rect(1, 1, w - 2, h - 2), 11));

            // 向下体积光锥
            var topHalf = 22.0;
            var botHalf = Math.Min(w * 0.40, 128.0) * (0.65 + 0.35 * lvl);
            var coneGeo = new StreamGeometry();
            using (var sg = coneGeo.Open())
            {
                sg.BeginFigure(new Point(cx - topHalf, rimY + 1), true);
                sg.LineTo(new Point(cx + topHalf, rimY + 1));
                sg.LineTo(new Point(cx + botHalf, floorY));
                sg.LineTo(new Point(cx - botHalf, floorY));
                sg.EndFigure(true);
            }
            var coneBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(cx, rimY, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(cx, floorY, RelativeUnit.Absolute),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.FromArgb((byte)(lvl * (isLight ? 110 : 120)), rgb.R, rgb.G, rgb.B), 0.0),
                    new GradientStop(Color.FromArgb((byte)(lvl * (isLight ? 42 : 48)), rgb.R, rgb.G, rgb.B), 0.65),
                    new GradientStop(Color.FromArgb((byte)(lvl * 10), rgb.R, rgb.G, rgb.B), 1.0),
                }
            };
            ctx.DrawGeometry(coneBrush, null, coneGeo);

            // 底部台面光斑反射
            var spotRx = botHalf * 0.72;
            var spotBrush = new RadialGradientBrush
            {
                Center = new RelativePoint(cx, floorY, RelativeUnit.Absolute),
                GradientOrigin = new RelativePoint(cx, floorY, RelativeUnit.Absolute),
                RadiusX = new RelativeScalar(spotRx, RelativeUnit.Absolute),
                RadiusY = new RelativeScalar(8, RelativeUnit.Absolute),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.FromArgb((byte)(lvl * (isLight ? 95 : 130)), rgb.R, rgb.G, rgb.B), 0.0),
                    new GradientStop(Color.FromArgb(0, rgb.R, rgb.G, rgb.B), 1.0),
                }
            };
            ctx.DrawEllipse(spotBrush, null, new Point(cx, floorY), spotRx, 8);
        }

        // 顶部吸顶盘与吊线
        ctx.DrawRectangle(new SolidColorBrush(fixtureDark), null,
            new RoundedRect(new Rect(cx - 14, 0, 28, 4.5), 2));
        ctx.DrawLine(new Pen(new SolidColorBrush(cordColor), 1.8),
            new Point(cx, 4), new Point(cx, 17));

        // 金属灯颈
        ctx.DrawRectangle(new SolidColorBrush(fixtureMid), null,
            new RoundedRect(new Rect(cx - 7, 16, 14, 7), 3));

        // 现代圆顶灯罩
        var shadeGeo = new StreamGeometry();
        using (var sg = shadeGeo.Open())
        {
            sg.BeginFigure(new Point(cx - 8, 22), true);
            sg.QuadraticBezierTo(new Point(cx - 24, 24), new Point(cx - 27, rimY));
            sg.LineTo(new Point(cx + 27, rimY));
            sg.QuadraticBezierTo(new Point(cx + 24, 24), new Point(cx + 8, 22));
            sg.EndFigure(true);
        }

        var shadeBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(cx - 24, 22, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(cx + 24, rimY, RelativeUnit.Absolute),
            GradientStops = new GradientStops
            {
                new GradientStop(isLight ? Color.Parse("#64748B") : Color.Parse("#4B556B"), 0.0),
                new GradientStop(isLight ? Color.Parse("#475569") : Color.Parse("#2D3548"), 0.55),
                new GradientStop(isLight ? Color.Parse("#334155") : Color.Parse("#1F2433"), 1.0),
            }
        };
        ctx.DrawGeometry(shadeBrush, new Pen(new SolidColorBrush(fixtureDark), 1.0), shadeGeo);

        // 灯罩左上高光
        ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(85, 255, 255, 255)), 1.4, lineCap: PenLineCap.Round),
            new Point(cx - 11, 25), new Point(cx - 19, 34));

        // 发光底缘与柔和灯泡芯
        var rimColor = _displayLevel > 0.02
            ? Color.FromArgb((byte)Math.Clamp(110 + lvl * 145, 0, 255), rgb.R, rgb.G, rgb.B)
            : (isLight ? Color.Parse("#CBD5E1") : Color.Parse("#2C3344"));
        ctx.DrawEllipse(new SolidColorBrush(rimColor), new Pen(new SolidColorBrush(fixtureDark), 1.0),
            new Point(cx, rimY + 0.5), 26.5, 4.2);

        if (_displayLevel > 0.02)
        {
            ctx.DrawEllipse(
                new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(150 + lvl * 105, 0, 255), 255, 255, 255)),
                null, new Point(cx, rimY + 1.5), 11 * (0.6 + 0.4 * lvl), 2.8);
        }
    }
}
