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
/// 智能门锁可视化：锁舌/锁梁在已上锁（翠绿闭合）与已解锁（琥珀开启）之间平滑伸缩/抬升，
/// 解锁状态下附带柔和警示脉冲环。
/// </summary>
public sealed class LockVisual : Control
{
    public static readonly StyledProperty<bool> IsLockedProperty =
        AvaloniaProperty.Register<LockVisual, bool>(nameof(IsLocked), true);

    public bool IsLocked { get => GetValue(IsLockedProperty); set => SetValue(IsLockedProperty, value); }

    /// <summary>0 = 已上锁，1 = 已解锁。</summary>
    private double _unlockAmount;
    private double _pulse;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static LockVisual()
    {
        AffectsRender<LockVisual>(IsLockedProperty);
    }

    public LockVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _unlockAmount = IsLocked ? 0.0 : 1.0;
        if (!IsLocked) EnsureTimer();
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
        if (change.Property == IsLockedProperty)
        {
            if (VisualRoot == null)
            {
                _unlockAmount = IsLocked ? 0.0 : 1.0;
                return;
            }
            EnsureTimer();
        }
    }

    /// <summary>锁梁抬升位移（px）：0 = 闭合上锁，14 = 开启解锁。</summary>
    public static double ShackleLiftPx(double unlockAmount) =>
        14.0 * Math.Clamp(unlockAmount, 0.0, 1.0);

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

        var target = IsLocked ? 0.0 : 1.0;
        var step = dt * 3.5;
        if (Math.Abs(target - _unlockAmount) <= step) _unlockAmount = target;
        else _unlockAmount += Math.Sign(target - _unlockAmount) * step;

        if (_unlockAmount > 0.05)
            _pulse = (_pulse + dt * 0.9) % 1.0;

        InvalidateVisual();

        if (IsLocked && _unlockAmount <= 0.001)
        {
            _unlockAmount = 0.0;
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
        var body = isLight ? Color.Parse("#FFFFFF") : Color.Parse("#232836");
        var accent = _unlockAmount >= 0.5 ? Color.Parse("#F59E0B") : Color.Parse("#34D399");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var cy = h * 0.58;
        var bodyW = 46.0;
        var bodyH = 38.0;

        // 解锁警示扩散环
        if (_unlockAmount > 0.08)
        {
            var rx = 30 + _pulse * 28;
            var ry = 22 + _pulse * 18;
            var alpha = (byte)((1.0 - _pulse) * 140 * _unlockAmount);
            ctx.DrawEllipse(null,
                new Pen(new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B)), 2),
                new Point(cx, cy - 4), rx, ry);
        }

        // U 形锁梁（随解锁平滑上抬）
        var lift = ShackleLiftPx(_unlockAmount);
        var shacklePen = new Pen(new SolidColorBrush(accent), 4.5, lineCap: PenLineCap.Round);
        var shackleTop = cy - bodyH * 0.5 - 16 - lift;
        var shackleGeo = new StreamGeometry();
        using (var sg = shackleGeo.Open())
        {
            sg.BeginFigure(new Point(cx - 12, cy - bodyH * 0.5 + 2 - lift * 0.25), false);
            sg.LineTo(new Point(cx - 12, shackleTop + 10));
            sg.ArcTo(new Point(cx + 12, shackleTop + 10), new Size(12, 10), 0, false, SweepDirection.Clockwise);
            sg.LineTo(new Point(cx + 12, cy - bodyH * 0.5 + 2 - lift));
        }
        ctx.DrawGeometry(null, shacklePen, shackleGeo);

        // 锁体圆角方块
        ctx.DrawRectangle(new SolidColorBrush(body), new Pen(new SolidColorBrush(border), 1.8),
            new RoundedRect(new Rect(cx - bodyW * 0.5, cy - bodyH * 0.5, bodyW, bodyH), 9));

        // 锁孔与状态指示点
        ctx.DrawEllipse(new SolidColorBrush(accent), null, new Point(cx, cy - 4), 5.5, 5.5);
        ctx.DrawRectangle(new SolidColorBrush(accent), null, new RoundedRect(new Rect(cx - 2.2, cy, 4.4, 9), 2));
    }
}
