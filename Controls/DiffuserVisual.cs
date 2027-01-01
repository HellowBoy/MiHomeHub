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
/// 香薰机 / 加湿器可视化：开启时从出雾口持续升起柔和的半透明雾气气泡与飘带。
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
        _mistPhase = (_mistPhase + dt * 0.65) % 1.0;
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

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var baseBottom = h - 14.0;
        var nozzleY = baseBottom - 36.0;

        // 上升雾气（仅开启时渲染）
        if (IsOn)
        {
            for (var i = 0; i < 6; i++)
            {
                var p = (_mistPhase + i / 6.0) % 1.0;
                var y = nozzleY - 6 - p * (nozzleY - 12);
                var x = cx + Math.Sin(p * Math.PI * 2 + i * 1.1) * (8 + p * 12);
                var r = 6 + p * 12;
                var alpha = (byte)((1.0 - p) * (isLight ? 120 : 95));
                var mistColor = isLight ? Color.FromArgb(alpha, 56, 189, 248) : Color.FromArgb(alpha, 186, 230, 253);
                ctx.DrawEllipse(new SolidColorBrush(mistColor), null, new Point(x, y), r, r * 0.72);
            }
        }

        // 机身底座与出雾口
        ctx.DrawRectangle(new SolidColorBrush(body), new Pen(new SolidColorBrush(border), 1.5),
            new RoundedRect(new Rect(cx - 26, nozzleY, 52, 36), 10));
        ctx.DrawRectangle(new SolidColorBrush(IsOn ? Color.Parse("#38BDF8") : border), null,
            new RoundedRect(new Rect(cx - 10, nozzleY + 4, 20, 4), 2));
    }
}
