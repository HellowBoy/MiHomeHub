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
/// 台式电脑开机卡可视化：显示器 + 主机机箱组合场景。
/// 关机待机时呈暗屏与弱呼吸指示灯；开机时依次触发电源键脉冲 → 信号传输 → 屏幕点亮与进度条 → 运行态微光；
/// 关机时平滑熄灭回到待机态。
/// </summary>
public sealed class PcBootVisual : Control
{
    public static readonly StyledProperty<bool> IsOnProperty =
        AvaloniaProperty.Register<PcBootVisual, bool>(nameof(IsOn));

    public bool IsOn { get => GetValue(IsOnProperty); set => SetValue(IsOnProperty, value); }

    private double _powerLevel; // 0 = 关机待机，1 = 运行中
    private double _bootElapsed; // 仅开机过渡计时
    private double _phase;       // 连续运行态呼吸相位
    private bool _booting;
    private DispatcherTimer? _timer;
    private DateTime _lastTick;

    static PcBootVisual()
    {
        AffectsRender<PcBootVisual>(IsOnProperty);
    }

    public PcBootVisual()
    {
        ClipToBounds = true;
    }

    /// <summary>计算开机启动动画归一化进度（0–1），供单元测试与渲染共用。</summary>
    public static double BootProgress(double elapsedSeconds, double durationSeconds = 1.6)
    {
        if (durationSeconds <= 0 || double.IsNaN(elapsedSeconds)) return 1.0;
        return Math.Clamp(elapsedSeconds / durationSeconds, 0.0, 1.0);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _powerLevel = IsOn ? 1.0 : 0.0;
        _bootElapsed = IsOn ? 1.6 : 0.0;
        _booting = false;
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
        if (change.Property != IsOnProperty) return;

        if (VisualRoot == null)
        {
            _powerLevel = IsOn ? 1.0 : 0.0;
            _bootElapsed = IsOn ? 1.6 : 0.0;
            _booting = false;
            return;
        }

        if (IsOn)
        {
            _booting = true;
            _bootElapsed = 0.0;
        }
        else
        {
            _booting = false;
        }
        EnsureTimer();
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

        _phase = (_phase + dt * 0.55) % 1.0;

        var target = IsOn ? 1.0 : 0.0;
        var speed = IsOn ? 4.2 : 3.2;
        _powerLevel += (target - _powerLevel) * Math.Min(1.0, dt * speed);

        if (_booting)
        {
            _bootElapsed += dt;
            if (_bootElapsed >= 1.6)
            {
                _bootElapsed = 1.6;
                _booting = false;
            }
        }

        InvalidateVisual();

        if (!IsOn && _powerLevel < 0.01)
        {
            _powerLevel = 0.0;
            StopTimer();
        }
    }

    public override void Render(DrawingContext ctx)
    {
        base.Render(ctx);
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 40 || h < 30) return;

        var isLight = ActualThemeVariant == ThemeVariant.Light;
        var bg = isLight ? Color.Parse("#EEF3F8") : Color.Parse("#11151F");
        var border = isLight ? Color.Parse("#CBD5E1") : Color.Parse("#2B3142");
        var deskLine = isLight ? Color.FromArgb(130, 148, 163, 184) : Color.FromArgb(80, 71, 85, 105);
        var chassisFill = isLight ? Color.Parse("#FFFFFF") : Color.Parse("#202636");
        var chassisDark = isLight ? Color.Parse("#CBD5E1") : Color.Parse("#151A26");
        var standColor = isLight ? Color.Parse("#94A3B8") : Color.Parse("#3E4860");

        ctx.DrawRectangle(new SolidColorBrush(bg), new Pen(new SolidColorBrush(border), 1),
            new RoundedRect(new Rect(0, 0, w, h), 12));

        var cx = w * 0.5;
        var deskY = h - 14.0;
        var t = _phase * Math.PI * 2;
        var lvl = Math.Clamp(_powerLevel, 0.0, 1.0);
        var bootP = BootProgress(_bootElapsed);

        // 桌面基准线
        ctx.DrawLine(new Pen(new SolidColorBrush(deskLine), 1.2, lineCap: PenLineCap.Round),
            new Point(cx - 102, deskY), new Point(cx + 102, deskY));

        // 几何布局：左侧显示器 + 右侧主机机箱
        var monW = 86.0;
        var monH = 54.0;
        var monX = cx - 64.0;
        var monY = deskY - 12.0 - monH;
        var monRect = new Rect(monX, monY, monW, monH);

        var towerW = 34.0;
        var towerH = 66.0;
        var towerX = monX + monW + 16.0;
        var towerY = deskY - towerH;
        var towerRect = new Rect(towerX, towerY, towerW, towerH);

        // 桌面与主机后方环境光晕（仅开机时）
        if (lvl > 0.02)
        {
            var aura = new RadialGradientBrush
            {
                Center = new RelativePoint(monX + monW * 0.5, monY + monH * 0.5, RelativeUnit.Absolute),
                GradientOrigin = new RelativePoint(monX + monW * 0.5, monY + monH * 0.5, RelativeUnit.Absolute),
                RadiusX = new RelativeScalar(88, RelativeUnit.Absolute),
                RadiusY = new RelativeScalar(52, RelativeUnit.Absolute),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.FromArgb((byte)(lvl * (isLight ? 60 : 88)), 56, 189, 248), 0.0),
                    new GradientStop(Color.FromArgb((byte)(lvl * 30), 129, 140, 248), 0.55),
                    new GradientStop(Color.FromArgb(0, 56, 189, 248), 1.0),
                }
            };
            ctx.DrawEllipse(aura, null, new Point(monX + monW * 0.5, monY + monH * 0.5), 88, 52);
        }

        // 信号连接线（主机 -> 显示器），开机瞬时流过光点
        var cableY = deskY - 4.0;
        ctx.DrawLine(new Pen(new SolidColorBrush(standColor), 1.6, lineCap: PenLineCap.Round),
            new Point(towerX + 2, cableY), new Point(monX + monW - 4, cableY));
        if (_booting && bootP < 0.72)
        {
            var sp = Math.Clamp(bootP / 0.55, 0.0, 1.0);
            var sx = towerX + 2 - sp * (towerX + 2 - (monX + monW - 4));
            ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(230, 56, 189, 248)), null, new Point(sx, cableY), 3.4, 3.4);
        }

        // ---- 左侧：显示器 ----
        // 支架与底座
        ctx.DrawRectangle(new SolidColorBrush(standColor), null,
            new RoundedRect(new Rect(monX + monW * 0.5 - 3.5, monRect.Bottom - 1, 7, 11), 2));
        ctx.DrawRectangle(new SolidColorBrush(standColor), null,
            new RoundedRect(new Rect(monX + monW * 0.5 - 18, deskY - 3, 36, 3.5), 1.8));

        // 屏幕外框
        ctx.DrawRectangle(new SolidColorBrush(chassisDark), new Pen(new SolidColorBrush(border), 1.2),
            new RoundedRect(monRect, 6));

        var screenRect = monRect.Deflate(3.5);
        if (lvl > 0.02)
        {
            var screenBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(screenRect.Left, screenRect.Top, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(screenRect.Right, screenRect.Bottom, RelativeUnit.Absolute),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.FromArgb((byte)(lvl * 255), 15, 23, 42), 0.0),
                    new GradientStop(Color.FromArgb((byte)(lvl * 255), 30, 58, 138), 0.55),
                    new GradientStop(Color.FromArgb((byte)(lvl * 255), 14, 116, 144), 1.0),
                }
            };
            ctx.DrawRectangle(screenBrush, null, new RoundedRect(screenRect, 3.5));

            if (_booting && bootP < 0.95)
            {
                // 启动加载动画：中心图标 + 进度条
                var barW = screenRect.Width * 0.54;
                var barX = screenRect.Left + (screenRect.Width - barW) * 0.5;
                var barY = screenRect.Bottom - 14.0;
                ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(210 * lvl), 186, 230, 253)), null,
                    new Point(screenRect.Center.X, screenRect.Center.Y - 6), 6.5, 6.5);
                ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), null,
                    new RoundedRect(new Rect(barX, barY, barW, 3.2), 1.6));
                var prog = Math.Clamp((bootP - 0.15) / 0.80, 0.05, 1.0);
                ctx.DrawRectangle(new SolidColorBrush(Color.Parse("#38BDF8")), null,
                    new RoundedRect(new Rect(barX, barY, barW * prog, 3.2), 1.6));
            }
            else
            {
                // 稳定运行态：简洁桌面仪表柱与高光
                var barBaseY = screenRect.Bottom - 9.0;
                var barStartX = screenRect.Left + 14.0;
                for (var i = 0; i < 6; i++)
                {
                    var bh = 8.0 + (0.45 + 0.45 * Math.Sin(t * 1.4 + i * 0.9)) * 16.0;
                    var a = (byte)(lvl * (150 + i * 15));
                    ctx.DrawRectangle(new SolidColorBrush(Color.FromArgb(a, 125, 211, 252)), null,
                        new RoundedRect(new Rect(barStartX + i * 9.0, barBaseY - bh, 5.2, bh), 2.2));
                }
                ctx.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb((byte)(lvl * 90), 255, 255, 255)), 1.6,
                        lineCap: PenLineCap.Round),
                    new Point(screenRect.Left + 8, screenRect.Top + 7),
                    new Point(screenRect.Left + 26, screenRect.Top + 7));
            }
        }
        else
        {
            ctx.DrawRectangle(new SolidColorBrush(isLight ? Color.Parse("#1E293B") : Color.Parse("#0B0E16")),
                null, new RoundedRect(screenRect, 3.5));
        }

        // 显示器底边指示灯
        ctx.DrawEllipse(
            new SolidColorBrush(lvl > 0.2 ? Color.Parse("#38BDF8") : Color.Parse("#475569")),
            null, new Point(monRect.Center.X, monRect.Bottom - 1.8), 1.5, 1.5);

        // ---- 右侧：台式主机机箱 ----
        // 机箱脚垫
        ctx.DrawRectangle(new SolidColorBrush(standColor), null,
            new RoundedRect(new Rect(towerX + 4, deskY - 2, 7, 2.5), 1));
        ctx.DrawRectangle(new SolidColorBrush(standColor), null,
            new RoundedRect(new Rect(towerRect.Right - 11, deskY - 2, 7, 2.5), 1));

        // 机箱主体
        var towerBrush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(towerRect.Left, towerRect.Top, RelativeUnit.Absolute),
            EndPoint = new RelativePoint(towerRect.Right, towerRect.Bottom, RelativeUnit.Absolute),
            GradientStops = new GradientStops
            {
                new GradientStop(isLight ? Color.Parse("#FFFFFF") : Color.Parse("#30384D"), 0.0),
                new GradientStop(chassisFill, 0.6),
                new GradientStop(isLight ? Color.Parse("#E2E8F0") : Color.Parse("#181D2A"), 1.0),
            }
        };
        ctx.DrawRectangle(towerBrush, new Pen(new SolidColorBrush(lvl > 0.2 ? Color.Parse("#38BDF8") : border), 1.2),
            new RoundedRect(towerRect, 6));

        // 前置进风灯条 / 格栅
        var stripX = towerX + 8.5;
        if (lvl > 0.02)
        {
            var stripAlpha = (byte)(lvl * (175 + 75 * (0.5 + 0.5 * Math.Sin(t))));
            var stripBrush = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(stripX, towerY + 18, RelativeUnit.Absolute),
                EndPoint = new RelativePoint(stripX, deskY - 12, RelativeUnit.Absolute),
                GradientStops = new GradientStops
                {
                    new GradientStop(Color.FromArgb(stripAlpha, 56, 189, 248), 0.0),
                    new GradientStop(Color.FromArgb(stripAlpha, 52, 211, 153), 1.0),
                }
            };
            ctx.DrawLine(new Pen(stripBrush, 2.8, lineCap: PenLineCap.Round),
                new Point(stripX, towerY + 20), new Point(stripX, deskY - 12));
        }
        else
        {
            ctx.DrawLine(new Pen(new SolidColorBrush(border), 2.2, lineCap: PenLineCap.Round),
                new Point(stripX, towerY + 20), new Point(stripX, deskY - 12));
        }

        // 双散热风扇轮廓（侧透示意）
        var fanX = towerRect.Right - 11.5;
        for (var i = 0; i < 2; i++)
        {
            var fy = towerY + 29.0 + i * 20.0;
            var fanColor = lvl > 0.02
                ? Color.FromArgb((byte)(lvl * 185), 56, 189, 248)
                : (isLight ? Color.Parse("#CBD5E1") : Color.Parse("#334155"));
            ctx.DrawEllipse(null, new Pen(new SolidColorBrush(fanColor), 1.4), new Point(fanX, fy), 6.2, 6.2);
            if (lvl > 0.02)
            {
                var a = t * 2.2 + i * 1.1;
                ctx.DrawLine(new Pen(new SolidColorBrush(fanColor), 1.4, lineCap: PenLineCap.Round),
                    new Point(fanX - Math.Cos(a) * 4.5, fy - Math.Sin(a) * 4.5),
                    new Point(fanX + Math.Cos(a) * 4.5, fy + Math.Sin(a) * 4.5));
                ctx.DrawLine(new Pen(new SolidColorBrush(fanColor), 1.4, lineCap: PenLineCap.Round),
                    new Point(fanX - Math.Cos(a + Math.PI * 0.5) * 4.5, fy - Math.Sin(a + Math.PI * 0.5) * 4.5),
                    new Point(fanX + Math.Cos(a + Math.PI * 0.5) * 4.5, fy + Math.Sin(a + Math.PI * 0.5) * 4.5));
            }
        }

        // 顶部圆形电源键（开机时脉冲光环）
        var pwrPt = new Point(towerX + towerW * 0.5, towerY + 9.5);
        if (_booting)
        {
            var rp = Math.Clamp(bootP / 0.5, 0.0, 1.0);
            ctx.DrawEllipse(null,
                new Pen(new SolidColorBrush(Color.FromArgb((byte)((1.0 - rp) * 200), 52, 211, 153)), 2.0),
                pwrPt, 5.0 + rp * 12.0, 5.0 + rp * 12.0);
        }
        var pwrColor = lvl > 0.2 ? Color.Parse("#34D399") : Color.Parse("#64748B");
        ctx.DrawEllipse(new SolidColorBrush(Color.FromArgb(lvl > 0.2 ? (byte)70 : (byte)25, pwrColor.R, pwrColor.G, pwrColor.B)),
            new Pen(new SolidColorBrush(pwrColor), 1.6), pwrPt, 4.4, 4.4);
        ctx.DrawEllipse(new SolidColorBrush(pwrColor), null, pwrPt, 1.6, 1.6);
    }
}
