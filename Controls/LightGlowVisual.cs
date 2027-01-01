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
/// 灯光亮度与色温可视化：按 <see cref="IsOn"/>、<see cref="Brightness"/>（0–100）与
/// <see cref="ColorTemp"/>（Kelvin，2700–6500）平滑过渡光晕强度与冷暖色调。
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
        InvalidateVisual();

        if (Math.Abs(_displayLevel - targetLvl) < 0.004 && Math.Abs(_displayTemp - targetK) < 8.0)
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
        var bg = isLight ? Color.Parse("#EEF2F7") : Color.Parse("#11131A");
        var border = isLight ? Color.Parse("#CBD5E1") : Color.Parse("#2B3142");
        var fixture = isLight ? Color.Parse("#475569") : Color.Parse("#64748B");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var lampY = 26.0;
        var rgb = ColorFromKelvin(_displayTemp);

        // 光晕扩散层（开关 + 亮度驱动）
        if (_displayLevel > 0.01)
        {
            var outerAlpha = (byte)Math.Clamp(_displayLevel * 90, 0, 120);
            var innerAlpha = (byte)Math.Clamp(_displayLevel * 185, 0, 210);
            var rx = 40.0 + _displayLevel * Math.Min(w * 0.36, 96.0);
            var ry = 28.0 + _displayLevel * Math.Min(h * 0.56, 56.0);

            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(outerAlpha, rgb.R, rgb.G, rgb.B)), null,
                new Point(cx, lampY + 26), rx, ry);
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(innerAlpha, rgb.R, rgb.G, rgb.B)), null,
                new Point(cx, lampY + 18), rx * 0.48, ry * 0.48);
        }

        // 吊杆与灯罩轮廓
        ctx.DrawLine(new Pen(new SolidColorBrush(fixture), 2), new Point(cx, 0), new Point(cx, lampY - 8));
        var shadeBrush = _displayLevel > 0.02
            ? new SolidColorBrush(Color.FromArgb(255, rgb.R, rgb.G, rgb.B))
            : new SolidColorBrush(isLight ? Color.Parse("#CBD5E1") : Color.Parse("#2D3344"));
        ctx.DrawRectangle(new SolidColorBrush(fixture), null,
            new RoundedRect(new Rect(cx - 24, lampY - 10, 48, 12), 6));
        ctx.DrawEllipse(shadeBrush, new Pen(new SolidColorBrush(fixture), 1.5),
            new Point(cx, lampY + 4), 22, 6);
    }
}
