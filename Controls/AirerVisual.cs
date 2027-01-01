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
/// 晾衣架升降可视化（仿 CurtainVisual 风格）：
/// <see cref="Position"/> 为 0（降到底/最低）~ 100（升到顶/收起），变化时剪刀臂与晾杆平滑追赶。
/// </summary>
public sealed class AirerVisual : Control
{
    public static readonly StyledProperty<double> PositionProperty =
        AvaloniaProperty.Register<AirerVisual, double>(nameof(Position), 100.0);

    public static readonly StyledProperty<double> TravelSecondsProperty =
        AvaloniaProperty.Register<AirerVisual, double>(nameof(TravelSeconds), 3.0);

    public double Position
    {
        get => GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    public double TravelSeconds
    {
        get => GetValue(TravelSecondsProperty);
        set => SetValue(TravelSecondsProperty, value);
    }

    private double _display = 100.0;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static AirerVisual()
    {
        AffectsRender<AirerVisual>(PositionProperty);
    }

    public AirerVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _display = ClampPos(Position);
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
        if (change.Property == PositionProperty)
        {
            if (!IsAttachedToVisualTree)
            {
                _display = ClampPos(Position);
                return;
            }
            EnsureTimer();
        }
    }

    public static double ClampPos(double value) => double.IsNaN(value) ? 100.0 : Math.Clamp(value, 0.0, 100.0);

    /// <summary>计算从 current 向 target 推进 dt 秒后的新位置。</summary>
    public static double StepPosition(double current, double target, double dtSeconds, double travelSeconds)
    {
        var speed = 100.0 / Math.Clamp(travelSeconds, 0.5, 20.0);
        var maxStep = speed * Math.Max(0.0, dtSeconds);
        var diff = target - current;
        if (Math.Abs(diff) <= maxStep) return target;
        return current + Math.Sign(diff) * maxStep;
    }

    private bool IsAttachedToVisualTree => VisualRoot != null;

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

        var target = ClampPos(Position);
        var next = StepPosition(_display, target, dt, TravelSeconds);
        _display = next;
        InvalidateVisual();

        if (Math.Abs(_display - target) < 0.05)
        {
            _display = target;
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
        var frame = isLight ? Color.Parse("#CBD5E1") : Color.Parse("#2B3142");
        var metal = isLight ? Color.Parse("#64748B") : Color.Parse("#94A3B8");
        var accent = Color.Parse("#7C6AF6");
        var cloth = isLight ? Color.FromArgb(140, 124, 106, 246) : Color.FromArgb(110, 155, 138, 255);

        // 背景圆角舞台
        var stage = new RoundedRect(new Rect(0, 0, w, h), 12);
        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(frame), 1), stage);

        var padX = Math.Max(22, w * 0.14);
        var ceilY = 16.0;
        var rodW = w - padX * 2;

        // 顶部主机盒
        var boxH = 12.0;
        var boxRect = new RoundedRect(new Rect(padX - 6, ceilY, rodW + 12, boxH), 5);
        ctx.DrawRectangle(new SolidColorBrush(frame), null, boxRect);

        // 计算晾杆高度（100 = 最高贴顶，0 = 降到下方）
        var minY = ceilY + boxH + 14;
        var maxY = h - 38;
        var ratio = ClampPos(_display) / 100.0;
        var rodY = maxY - ratio * (maxY - minY);

        // 两侧剪刀臂支架
        var armPen = new Pen(new SolidColorBrush(metal), 2.0, lineCap: PenLineCap.Round);
        var leftX = padX + rodW * 0.18;
        var rightX = padX + rodW * 0.82;
        DrawScissorArm(ctx, armPen, leftX, ceilY + boxH, rodY, 16);
        DrawScissorArm(ctx, armPen, rightX, ceilY + boxH, rodY, 16);

        // 主晾杆与副杆
        var rodPen = new Pen(new SolidColorBrush(accent), 3.0, lineCap: PenLineCap.Round);
        ctx.DrawLine(rodPen, new Point(padX, rodY), new Point(padX + rodW, rodY));
        ctx.DrawLine(new Pen(new SolidColorBrush(metal), 2.0, lineCap: PenLineCap.Round),
            new Point(padX + 12, rodY + 7), new Point(padX + rodW - 12, rodY + 7));

        // 挂着的衣物轮廓（随晾杆同步升降）
        var clothBrush = new SolidColorBrush(cloth);
        for (var i = 0; i < 2; i++)
        {
            var cx = padX + rodW * (0.34 + i * 0.32);
            var shirtH = Math.Min(26.0, Math.Max(14.0, h - rodY - 12));
            var rect = new RoundedRect(new Rect(cx - 12, rodY + 6, 24, shirtH), 4);
            ctx.DrawRectangle(clothBrush, null, rect);
        }
    }

    private static void DrawScissorArm(DrawingContext ctx, Pen pen, double cx, double topY, double botY, double halfSpan)
    {
        var midY = (topY + botY) * 0.5;
        ctx.DrawLine(pen, new Point(cx - halfSpan * 0.7, topY), new Point(cx + halfSpan, midY));
        ctx.DrawLine(pen, new Point(cx + halfSpan * 0.7, topY), new Point(cx - halfSpan, midY));
        ctx.DrawLine(pen, new Point(cx + halfSpan, midY), new Point(cx - halfSpan * 0.7, botY));
        ctx.DrawLine(pen, new Point(cx - halfSpan, midY), new Point(cx + halfSpan * 0.7, botY));
    }
}
