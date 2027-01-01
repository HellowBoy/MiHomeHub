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
/// 空调室内机与气流可视化：按开关状态、目标温度与模式渲染导风板角度和流动冷/暖风波纹。
/// </summary>
public sealed class AcVisual : Control
{
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<AcVisual, bool>(nameof(IsOn));

    public static readonly StyledProperty<double> TargetTempProperty =
        AvaloniaProperty.Register<AcVisual, double>(nameof(TargetTemp), 24.0);

    public static readonly StyledProperty<string?> ModeTextProperty =
        AvaloniaProperty.Register<AcVisual, string?>(nameof(ModeText));

    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }
    public double TargetTemp { get => GetValue(TargetTempProperty); set => SetValue(TargetTempProperty, value); }
    public string? ModeText { get => GetValue(ModeTextProperty); set => SetValue(ModeTextProperty, value); }

    private double _flow;
    private double _openAmount;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static AcVisual()
    {
        AffectsRender<AcVisual>(IsOnProperty, TargetTempProperty, ModeTextProperty);
    }

    public AcVisual()
    {
        ClipToBounds = true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _openAmount = IsOn ? 1.0 : 0.0;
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
        if (change.Property == IsOnProperty || change.Property == ModeTextProperty || change.Property == TargetTempProperty)
        {
            if (VisualRoot == null)
            {
                _openAmount = IsOn ? 1.0 : 0.0;
                return;
            }
            EnsureTimer();
        }
    }

    /// <summary>按模式或温度推断气流主题色：制热暖橙、送风/除湿柔和青、制冷冰蓝。</summary>
    public static Color AirflowColor(string? modeText, double targetTemp)
    {
        var m = (modeText ?? "").Trim();
        if (m.Contains("热", StringComparison.Ordinal) || m.Contains("Heat", StringComparison.OrdinalIgnoreCase))
            return Color.Parse("#FB923C");
        if (m.Contains("湿", StringComparison.Ordinal) || m.Contains("风", StringComparison.Ordinal)
            || m.Contains("Dry", StringComparison.OrdinalIgnoreCase) || m.Contains("Fan", StringComparison.OrdinalIgnoreCase))
            return Color.Parse("#2DD4BF");
        if (m.Contains("冷", StringComparison.Ordinal) || m.Contains("Cool", StringComparison.OrdinalIgnoreCase))
            return Color.Parse("#38BDF8");
        return targetTemp >= 27.0 ? Color.Parse("#FB923C") : Color.Parse("#38BDF8");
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

        var target = IsOn ? 1.0 : 0.0;
        var step = dt * 3.0;
        if (Math.Abs(target - _openAmount) <= step) _openAmount = target;
        else _openAmount += Math.Sign(target - _openAmount) * step;

        if (_openAmount > 0.05)
            _flow = (_flow + dt * 2.4) % (Math.PI * 2);

        InvalidateVisual();
        if (!IsOn && _openAmount <= 0.001)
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
        var body = isLight ? Color.Parse("#FFFFFF") : Color.Parse("#232836");
        var accent = AirflowColor(ModeText, TargetTemp);

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var unitW = Math.Min(w - 40, 220.0);
        var unitX = (w - unitW) * 0.5;
        var unitY = 14.0;
        var unitH = 38.0;

        // 室内机外壳
        ctx.DrawRectangle(new SolidColorBrush(body), new Pen(new SolidColorBrush(border), 1.5),
            new RoundedRect(new Rect(unitX, unitY, unitW, unitH), 9));

        // 右侧温度指示灯
        if (_openAmount > 0.1)
        {
            var dotBrush = new SolidColorBrush(Color.FromArgb((byte)(220 * _openAmount), accent.R, accent.G, accent.B));
            ctx.DrawEllipse(dotBrush, null, new Point(unitX + unitW - 18, unitY + 14), 3.5, 3.5);
        }

        // 出风口导风板
        var ventY = unitY + unitH - 6;
        var louverOffset = _openAmount * 5.0;
        ctx.DrawLine(new Pen(new SolidColorBrush(border), 2.5, lineCap: PenLineCap.Round),
            new Point(unitX + 16, ventY + louverOffset),
            new Point(unitX + unitW - 16, ventY + louverOffset));

        // 流动气流波纹（开机时柔和吹拂）
        if (_openAmount > 0.08)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(165 * _openAmount), accent.R, accent.G, accent.B)),
                2.0, lineCap: PenLineCap.Round);
            for (var i = 0; i < 4; i++)
            {
                var startX = unitX + 28 + i * ((unitW - 56) / 3.0);
                var phase = _flow + i * 0.9;
                var y1 = ventY + 10 + Math.Sin(phase) * 3.0;
                var y2 = y1 + 14;
                var y3 = y2 + 14;
                var geo = new StreamGeometry();
                using (var sg = geo.Open())
                {
                    sg.BeginFigure(new Point(startX, y1), false);
                    sg.QuadraticBezierTo(new Point(startX + Math.Sin(phase) * 8, y2),
                        new Point(startX - 4, y3));
                }
                ctx.DrawGeometry(null, pen, geo);
            }
        }
    }
}
