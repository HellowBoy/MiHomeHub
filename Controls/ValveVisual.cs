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
/// 阀门开关可视化：手柄在关闭（垂直管道/红）与打开（平行管道/青绿）之间平滑旋转，
/// 打开状态下管道内部有持续流动的水/气粒子。
/// </summary>
public sealed class ValveVisual : Control
{
    public static readonly StyledProperty<bool> IsOpenProperty =
        AvaloniaProperty.Register<ValveVisual, bool>(nameof(IsOpen));

    public bool IsOpen
    {
        get => GetValue(IsOpenProperty);
        set => SetValue(IsOpenProperty, value);
    }

    /// <summary>0 = 全关（手柄横截管道 90°），1 = 全开（手柄顺管 0°）。</summary>
    private double _openAmount;
    private double _flowOffset;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static ValveVisual()
    {
        AffectsRender<ValveVisual>(IsOpenProperty);
    }

    public ValveVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _openAmount = IsOpen ? 1.0 : 0.0;
        if (IsOpen) EnsureTimer();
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
        if (change.Property == IsOpenProperty)
        {
            if (VisualRoot == null)
            {
                _openAmount = IsOpen ? 1.0 : 0.0;
                return;
            }
            EnsureTimer();
        }
    }

    /// <summary>把手角度（度）：全关 90°（阻断），全开 0°（导通）。</summary>
    public static double HandleAngleDegrees(double openAmount) =>
        90.0 * (1.0 - Math.Clamp(openAmount, 0.0, 1.0));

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

        var target = IsOpen ? 1.0 : 0.0;
        var step = dt * 3.0;
        if (Math.Abs(target - _openAmount) <= step) _openAmount = target;
        else _openAmount += Math.Sign(target - _openAmount) * step;

        if (_openAmount > 0.05)
            _flowOffset = (_flowOffset + dt * 42.0) % 28.0;

        InvalidateVisual();

        if (!IsOpen && _openAmount <= 0.001)
        {
            _openAmount = 0.0;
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
        var pipeOuter = isLight ? Color.Parse("#94A3B8") : Color.Parse("#475569");
        var pipeInner = isLight ? Color.Parse("#E2E8F0") : Color.Parse("#1E293B");
        var accent = _openAmount >= 0.5 ? Color.Parse("#2DD4BF") : Color.Parse("#F87171");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cy = h * 0.52;
        var cx = w * 0.5;
        var pipeH = 22.0;
        var padX = 18.0;
        var pipeW = w - padX * 2;

        // 水平管道
        ctx.DrawRectangle(new SolidColorBrush(pipeInner), new Pen(new SolidColorBrush(pipeOuter), 2),
            new RoundedRect(new Rect(padX, cy - pipeH * 0.5, pipeW, pipeH), 4));

        // 流动粒子（打开时平滑向右流动）
        if (_openAmount > 0.08)
        {
            var flowBrush = new SolidColorBrush(Color.FromArgb((byte)(170 * _openAmount), 45, 212, 191));
            for (var x = padX + _flowOffset; x < padX + pipeW - 10; x += 28.0)
            {
                ctx.DrawRectangle(flowBrush, null,
                    new RoundedRect(new Rect(x, cy - 3, 12, 6), 3));
            }
        }

        // 中央阀体法兰
        ctx.DrawEllipse(new SolidColorBrush(bg), new Pen(new SolidColorBrush(pipeOuter), 2.5),
            new Point(cx, cy), 18, 18);

        // 旋转手柄
        var angle = HandleAngleDegrees(_openAmount);
        using (ctx.PushTransform(Matrix.CreateTranslation(-cx, -cy)
            * Matrix.CreateRotation(angle * Math.PI / 180.0)
            * Matrix.CreateTranslation(cx, cy)))
        {
            ctx.DrawLine(new Pen(new SolidColorBrush(accent), 6, lineCap: PenLineCap.Round),
                new Point(cx - 24, cy), new Point(cx + 24, cy));
            ctx.DrawEllipse(new SolidColorBrush(accent), new Pen(new SolidColorBrush(bg), 1.5),
                new Point(cx, cy), 6, 6);
        }
    }
}
