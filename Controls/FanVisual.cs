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
/// 风扇 / 循环扇旋转扇叶可视化：开启时三叶扇平滑加速旋转，关闭时惯性减速停止。
/// </summary>
public sealed class FanVisual : Control
{
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<FanVisual, bool>(nameof(IsOn));

    public static readonly StyledProperty<double> SpeedRatioProperty =
        AvaloniaProperty.Register<FanVisual, double>(nameof(SpeedRatio), 0.7);

    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }
    public double SpeedRatio { get => GetValue(SpeedRatioProperty); set => SetValue(SpeedRatioProperty, value); }

    private double _angleDeg;
    private double _rpmFactor;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static FanVisual()
    {
        AffectsRender<FanVisual>(IsOnProperty, SpeedRatioProperty);
    }

    public FanVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _rpmFactor = TargetSpeed();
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
        if (change.Property == IsOnProperty || change.Property == SpeedRatioProperty)
        {
            if (VisualRoot == null)
            {
                _rpmFactor = TargetSpeed();
                return;
            }
            EnsureTimer();
        }
    }

    private double TargetSpeed() => IsOn ? Math.Clamp(SpeedRatio, 0.25, 1.0) : 0.0;

    /// <summary>计算每帧平滑旋转角速度（度/秒）。</summary>
    public static double AngularVelocityDegPerSec(double speedFactor) =>
        Math.Clamp(speedFactor, 0.0, 1.0) * 540.0;

    private void EnsureTimer()
    {
        if (_timer != null) return;
        _lastTick = DateTime.UtcNow;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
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

        var target = TargetSpeed();
        var lerp = Math.Min(1.0, dt * (IsOn ? 3.5 : 1.6));
        _rpmFactor += (target - _rpmFactor) * lerp;
        _angleDeg = (_angleDeg + AngularVelocityDegPerSec(_rpmFactor) * dt) % 360.0;
        InvalidateVisual();

        if (!IsOn && _rpmFactor < 0.015)
        {
            _rpmFactor = 0.0;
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
        var accent = _rpmFactor > 0.08 ? Color.Parse("#38BDF8") : Color.Parse("#64748B");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var cy = h * 0.5;
        var radius = Math.Min(w, h) * 0.34;

        // 外防护网圆环
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(border), 2), new Point(cx, cy), radius, radius);
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(80, border.R, border.G, border.B)), 1),
            new Point(cx, cy), radius * 0.65, radius * 0.65);

        // 三片旋转扇叶
        var bladeBrush = new SolidColorBrush(Color.FromArgb(205, accent.R, accent.G, accent.B));
        for (var i = 0; i < 3; i++)
        {
            var angle = (_angleDeg + i * 120.0) * Math.PI / 180.0;
            using (ctx.PushTransform(Matrix.CreateTranslation(-cx, -cy)
                * Matrix.CreateRotation(angle)
                * Matrix.CreateTranslation(cx, cy)))
            {
                ctx.DrawEllipse(bladeBrush, null,
                    new Point(cx, cy - radius * 0.46), radius * 0.22, radius * 0.42);
            }
        }

        // 中央电机轴
        ctx.DrawEllipse(new SolidColorBrush(isLight ? Color.Parse("#FFFFFF") : Color.Parse("#232836")),
            new Pen(new SolidColorBrush(accent), 2),
            new Point(cx, cy), 6, 6);
    }
}
