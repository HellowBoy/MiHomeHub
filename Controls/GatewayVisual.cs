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
/// 多模网关中枢可视化（重设计）：
/// 圆角扁平中枢主机 + 中央呼吸状态环 + 三路子设备 Mesh 节点（Zigbee / BLE / Wi-Fi）脉冲连线。
/// </summary>
public sealed class GatewayVisual : Control
{
    public static readonly StyledProperty<bool> IsOnlineProperty =
        AvaloniaProperty.Register<GatewayVisual, bool>(nameof(IsOnline), true);

    public bool IsOnline { get => GetValue(IsOnlineProperty); set => SetValue(IsOnlineProperty, value); }

    private double _phase;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static GatewayVisual()
    {
        AffectsRender<GatewayVisual>(IsOnlineProperty);
    }

    public GatewayVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (IsOnline) EnsureTimer();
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
        if (change.Property == IsOnlineProperty)
        {
            if (IsOnline && VisualRoot != null) EnsureTimer();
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
        _phase = (_phase + dt * 0.65) % 1.0;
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
        var hubBody = isLight ? Color.Parse("#FFFFFF") : Color.Parse("#212636");
        var accent = IsOnline ? Color.Parse("#34D399") : Color.Parse("#64748B");
        var subLine = isLight ? Color.Parse("#CBD5E1") : Color.Parse("#2F364A");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var cy = h * 0.52;

        // 三个外围子设备节点位置（呈稳定三角分布）
        var nodes = new[]
        {
            new Point(cx - Math.Min(w * 0.34, 92), cy - 18),
            new Point(cx + Math.Min(w * 0.34, 92), cy - 18),
            new Point(cx + Math.Min(w * 0.24, 66), cy + 26),
        };
        var nodeColors = new[]
        {
            Color.Parse("#7C6AF6"), // Zigbee
            Color.Parse("#38BDF8"), // BLE Mesh
            Color.Parse("#34D399"), // Wi-Fi
        };

        // 拓扑连线 + 沿线滑动的数据脉冲光点
        for (var i = 0; i < nodes.Length; i++)
        {
            var pt = nodes[i];
            var nc = IsOnline ? nodeColors[i] : Color.Parse("#64748B");
            ctx.DrawLine(new Pen(new SolidColorBrush(subLine), 1.4,
                dashStyle: new DashStyle(new[] { 4.0, 4.0 }, 0)), new Point(cx, cy), pt);

            if (IsOnline)
            {
                var p = (_phase + i * 0.33) % 1.0;
                var px = cx + (pt.X - cx) * p;
                var py = cy + (pt.Y - cy) * p;
                ctx.DrawEllipse(new SolidColorBrush(nc), null, new Point(px, py), 3.0, 3.0);
            }

            ctx.DrawEllipse(new SolidColorBrush(hubBody), new Pen(new SolidColorBrush(nc), 1.8), pt, 6.5, 6.5);
            ctx.DrawEllipse(new SolidColorBrush(nc), null, pt, 2.5, 2.5);
        }

        // 柔和中枢信号扩散环
        if (IsOnline)
        {
            var r = 24 + _phase * 20;
            var alpha = (byte)((1.0 - _phase) * 120);
            ctx.DrawEllipse(null,
                new Pen(new SolidColorBrush(Color.FromArgb(alpha, accent.R, accent.G, accent.B)), 1.6),
                new Point(cx, cy), r, r);
        }

        // 小米多模网关造型（圆角方形扁平主机 + 呼吸中心灯环）
        ctx.DrawRectangle(new SolidColorBrush(hubBody), new Pen(new SolidColorBrush(border), 1.8),
            new RoundedRect(new Rect(cx - 22, cy - 22, 44, 44), 12));
        ctx.DrawEllipse(null, new Pen(new SolidColorBrush(accent), 2.4), new Point(cx, cy), 10, 10);
        ctx.DrawEllipse(new SolidColorBrush(accent), null, new Point(cx, cy), 3.2, 3.2);
    }
}
