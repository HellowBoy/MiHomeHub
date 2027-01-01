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
/// 传感器状态可视化：按 <see cref="KindText"/>（人体/人在、门窗、水浸、烟感/燃气等）渲染不同动画，
/// 触发时呈现鲜明脉冲扩散，静息时保持低功耗静止指示。
/// </summary>
public sealed class SensorVisual : Control
{
    public static readonly StyledProperty<bool> IsTriggeredProperty =
        AvaloniaProperty.Register<SensorVisual, bool>(nameof(IsTriggered));

    public static readonly StyledProperty<string?> KindTextProperty =
        AvaloniaProperty.Register<SensorVisual, string?>(nameof(KindText));

    public bool IsTriggered { get => GetValue(IsTriggeredProperty); set => SetValue(IsTriggeredProperty, value); }
    public string? KindText { get => GetValue(KindTextProperty); set => SetValue(KindTextProperty, value); }

    private double _pulse;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static SensorVisual()
    {
        AffectsRender<SensorVisual>(IsTriggeredProperty, KindTextProperty);
    }

    public SensorVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsTriggered) EnsureTimer();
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
        if (change.Property == IsTriggeredProperty || change.Property == KindTextProperty)
        {
            if (IsTriggered && VisualRoot != null) EnsureTimer();
            else StopTimer();
            InvalidateVisual();
        }
    }

    /// <summary>按传感器类别匹配强调色。</summary>
    public static Color AccentForKind(string? kindText, bool triggered)
    {
        if (!triggered) return Color.Parse("#64748B");
        var k = (kindText ?? "").Trim();
        if (k.Contains("水", StringComparison.Ordinal)) return Color.Parse("#38BDF8");
        if (k.Contains("烟", StringComparison.Ordinal) || k.Contains("气", StringComparison.Ordinal)) return Color.Parse("#F87171");
        if (k.Contains("门", StringComparison.Ordinal) || k.Contains("窗", StringComparison.Ordinal)) return Color.Parse("#F59E0B");
        return Color.Parse("#34D399");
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
        _pulse = (_pulse + dt * 0.9) % 1.0;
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
        var accent = AccentForKind(KindText, IsTriggered);

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var cy = h * 0.5;
        var isDoor = (KindText ?? "").Contains("门", StringComparison.Ordinal)
                     || (KindText ?? "").Contains("窗", StringComparison.Ordinal);

        if (isDoor)
        {
            // 门磁两块：触发（打开）时拉开间距并泛光
            var gap = IsTriggered ? 18.0 + Math.Sin(_pulse * Math.PI * 2) * 3.0 : 3.0;
            var left = new RoundedRect(new Rect(cx - gap - 18, cy - 18, 18, 36), 5);
            var right = new RoundedRect(new Rect(cx + gap, cy - 18, 10, 36), 4);
            ctx.DrawRectangle(new SolidColorBrush(accent), null, left);
            ctx.DrawRectangle(new SolidColorBrush(isLight ? Color.Parse("#CBD5E1") : Color.Parse("#334155")), null, right);
            return;
        }

        // 雷达波 / 水浸涟漪 / 烟感报警脉冲环
        if (IsTriggered)
        {
            for (var i = 0; i < 3; i++)
            {
                var p = (_pulse + i / 3.0) % 1.0;
                var r = 12 + p * Math.Min(w, h) * 0.36;
                var alpha = (byte)((1.0 - p) * 160);
                ctx.DrawEllipse(null,
                    new Pen(new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B)), 2),
                    new Point(cx, cy), r, r);
            }
        }

        ctx.DrawEllipse(new SolidColorBrush(accent), new Pen(new SolidColorBrush(bg), 2),
            new Point(cx, cy), 10, 10);
    }
}
