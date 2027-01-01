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
/// 电暖器 / 浴霸可视化：开启时发热鳍片泛暖橙光晕并持续升起柔和热浪波纹。
/// </summary>
public sealed class HeaterVisual : Control
{
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<HeaterVisual, bool>(nameof(IsOn));

    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }

    private double _heatPhase;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static HeaterVisual()
    {
        AffectsRender<HeaterVisual>(IsOnProperty);
    }

    public HeaterVisual()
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
        _heatPhase = (_heatPhase + dt * 2.2) % (Math.PI * 2);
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
        var heat = Color.Parse("#FB923C");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var unitW = Math.Min(w - 60, 128.0);
        var unitH = 34.0;
        var unitY = h - 14 - unitH;

        if (IsOn)
        {
            // 柔和暖光背景晕
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(46, heat.R, heat.G, heat.B)), null,
                new Point(cx, unitY + 4), unitW * 0.65, 34);

            // 上升热浪波纹
            var wavePen = new Pen(new SolidColorBrush(Color.FromArgb(165, heat.R, heat.G, heat.B)),
                2.0, lineCap: PenLineCap.Round);
            for (var i = 0; i < 4; i++)
            {
                var x = cx - unitW * 0.34 + i * (unitW * 0.225);
                var p = _heatPhase + i * 0.9;
                var geo = new StreamGeometry();
                using (var sg = geo.Open())
                {
                    sg.BeginFigure(new Point(x, unitY - 4), false);
                    sg.QuadraticBezierTo(new Point(x + Math.Sin(p) * 6, unitY - 18),
                        new Point(x - Math.Sin(p * 0.8) * 3, unitY - 32));
                }
                ctx.DrawGeometry(null, wavePen, geo);
            }
        }

        // 机身与加热栅格
        ctx.DrawRectangle(new SolidColorBrush(body), new Pen(new SolidColorBrush(border), 1.5),
            new RoundedRect(new Rect(cx - unitW * 0.5, unitY, unitW, unitH), 8));
        var finBrush = new SolidColorBrush(IsOn ? heat : border);
        for (var i = 0; i < 5; i++)
        {
            var fx = cx - unitW * 0.36 + i * (unitW * 0.18);
            ctx.DrawRectangle(finBrush, null, new RoundedRect(new Rect(fx - 3, unitY + 8, 6, unitH - 16), 3));
        }
    }
}
