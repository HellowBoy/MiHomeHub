// Copyright (C) 2026 Feiyu
// Copyright (C) 2026 HellowBoy (modifications)
// SPDX-License-Identifier: GPL-3.0-only

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace MiHomeHub.Controls;

/// <summary>窗帘可视化样式。</summary>
public enum CurtainStyle
{
    /// <summary>双开布帘（默认）：左右对开。</summary>
    DoubleOpen,
    /// <summary>单开 · 左收：整片帘布向左收起。</summary>
    SingleLeft,
    /// <summary>单开 · 右收：整片帘布向右收起。</summary>
    SingleRight,
    /// <summary>卷帘：自上而下卷放。</summary>
    Roller,
    /// <summary>百叶帘：水平叶片升降 + 翻转。</summary>
    Venetian,
    /// <summary>梦幻帘：竖向帘片同步开合。</summary>
    Dream,
}

/// <summary>窗帘样式键名与解析辅助（供持久化与 XAML 命令参数共用）。</summary>
public static class CurtainStyleKeys
{
    public const string DoubleOpen = "double";
    public const string SingleLeft = "single-left";
    public const string SingleRight = "single-right";
    public const string Roller = "roller";
    public const string Venetian = "venetian";
    public const string Dream = "dream";

    public static CurtainStyle Parse(string? key) => key?.Trim().ToLowerInvariant() switch
    {
        SingleLeft => CurtainStyle.SingleLeft,
        SingleRight => CurtainStyle.SingleRight,
        Roller => CurtainStyle.Roller,
        Venetian => CurtainStyle.Venetian,
        Dream => CurtainStyle.Dream,
        _ => CurtainStyle.DoubleOpen,
    };

    public static string ToKey(CurtainStyle style) => style switch
    {
        CurtainStyle.SingleLeft => SingleLeft,
        CurtainStyle.SingleRight => SingleRight,
        CurtainStyle.Roller => Roller,
        CurtainStyle.Venetian => Venetian,
        CurtainStyle.Dream => Dream,
        _ => DoubleOpen,
    };
}

/// <summary>
/// 窗帘开合的可视化：支持双开布帘、单开（左收/右收）、卷帘、百叶帘与梦幻帘 6 种样式，
/// <see cref="Position"/> 是开合度（0 全关、100 全开）。数值变化时动画平滑追赶。
/// </summary>
public sealed class CurtainVisual : Control
{
    /// <summary>开合度 0–100（可带小数），超出自动夹紧。</summary>
    public static readonly StyledProperty<double> PositionProperty =
        AvaloniaProperty.Register<CurtainVisual, double>(nameof(Position));

    /// <summary>窗帘样式。</summary>
    public static readonly StyledProperty<CurtainStyle> CurtainStyleProperty =
        AvaloniaProperty.Register<CurtainVisual, CurtainStyle>(nameof(CurtainStyle), CurtainStyle.DoubleOpen);

    /// <summary>满程动画时长（秒，2–20）：按剩余开合度比例匀速推进，避免点开/关时瞬间闪完。</summary>
    public static readonly StyledProperty<double> TravelSecondsProperty =
        AvaloniaProperty.Register<CurtainVisual, double>(nameof(TravelSeconds), 6.0);

    private double _shown;
    private long _lastTickMs;
    private bool _ready;
    private bool _paletteReady;
    private DispatcherTimer? _timer;

    private IBrush _backdrop = Brushes.Transparent;
    private IBrush _frame = Brushes.Transparent;
    private IBrush _frameHi = Brushes.Transparent;
    private IBrush _glass = Brushes.Transparent;
    private IBrush _glassLight = Brushes.Transparent;
    private IBrush _rod = Brushes.Transparent;
    private IBrush _sill = Brushes.Transparent;
    private IBrush _sillShade = Brushes.Transparent;
    private IBrush _panel = Brushes.Transparent;
    private IPen _sashPen = new Pen(Brushes.Transparent);
    private IPen _pleatLight = new Pen(Brushes.Transparent);
    private IPen _pleatShade = new Pen(Brushes.Transparent);
    private IPen _hemPen = new Pen(Brushes.Transparent);
    private IPen _gatherPen = new Pen(Brushes.Transparent);
    private IPen _rodPen = new Pen(Brushes.Transparent, 2.6);
    private IPen _edgePen = new Pen(Brushes.Transparent, 2.4);

    static CurtainVisual()
    {
        AffectsRender<CurtainVisual>(PositionProperty, CurtainStyleProperty);
        PositionProperty.Changed.AddClassHandler<CurtainVisual>((c, _) => c.OnPositionChanged());
    }

    /// <summary>开合度 0–100，可带小数。</summary>
    public double Position
    {
        get => GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    /// <summary>当前展示的窗帘样式。</summary>
    public CurtainStyle CurtainStyle
    {
        get => GetValue(CurtainStyleProperty);
        set => SetValue(CurtainStyleProperty, value);
    }

    /// <summary>满程开合动画时长（秒）。</summary>
    public double TravelSeconds
    {
        get => GetValue(TravelSecondsProperty);
        set => SetValue(TravelSecondsProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _shown = Clamp(Position);
        _ready = true;
        SyncPalette();
        ActualThemeVariantChanged += OnThemeVariantChanged;
        InvalidateVisual();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ActualThemeVariantChanged -= OnThemeVariantChanged;
        _timer?.Stop();
        _timer = null;
        _ready = false;
    }

    private void OnThemeVariantChanged(object? sender, EventArgs e)
    {
        SyncPalette();
        InvalidateVisual();
    }

    private void OnPositionChanged()
    {
        var target = Clamp(Position);
        if (!_ready)
        {
            _shown = target;
            return;
        }
        if (Math.Abs(target - _shown) < 0.05) return;

        _timer ??= new DispatcherTimer(TimeSpan.FromMilliseconds(16),
            DispatcherPriority.Render, (_, _) => Tick());
        if (!_timer.IsEnabled)
        {
            _lastTickMs = Environment.TickCount64;
            _timer.Start();
        }
    }

    private void Tick()
    {
        var now = Environment.TickCount64;
        var dtSec = Math.Clamp((now - _lastTickMs) / 1000.0, 0.001, 0.1);
        _lastTickMs = now;

        var target = Clamp(Position);
        var diff = target - _shown;
        var travel = double.IsFinite(TravelSeconds) ? Math.Clamp(TravelSeconds, 2.0, 20.0) : 6.0;
        var maxStep = (100.0 / travel) * dtSec;

        if (Math.Abs(diff) <= Math.Max(0.05, maxStep))
        {
            _shown = target;
            _timer?.Stop();
            InvalidateVisual();
            return;
        }
        _shown += Math.Sign(diff) * maxStep;
        InvalidateVisual();
    }

    private static double Clamp(double value) => Math.Clamp(value, 0, 100);

    public override void Render(DrawingContext context)
    {
        var w = Bounds.Width;
        var h = Bounds.Height;
        if (w < 40 || h < 50) return;
        if (!_paletteReady) SyncPalette();

        const double radius = 14;
        using (context.PushClip(new RoundedRect(new Rect(0, 0, w, h), radius)))
        {
            context.DrawRectangle(_backdrop, null, new Rect(0, 0, w, h));

            // 窗洞：左右留出帘子收起来的位置，下面留窗台
            var win = new Rect(20, 22, w - 40, h - 22 - 17);
            if (win.Width < 20 || win.Height < 20) return;

            var outer = win.Inflate(3.5);
            context.DrawRectangle(_frame, null, outer, 5, 5);
            context.DrawRectangle(_glass, null, win);
            // 斜向的一层天光，玻璃不至于是死板的纯色块
            context.DrawRectangle(_glassLight, null, win);

            // 窗棂：一竖一横，能被帘子遮住，也能在完全打开时看出是扇窗
            var sashX = win.Center.X;
            var sashY = win.Top + win.Height * 0.54;
            context.DrawLine(_sashPen, new Point(sashX, win.Top), new Point(sashX, win.Bottom));
            context.DrawLine(_sashPen, new Point(win.Left, sashY), new Point(win.Right, sashY));
            // 内侧一圈压边，窗框有厚度
            context.DrawRectangle(null, _sashPen, win, 0, 0);

            // 窗台：比窗洞略宽，下面压一道淡影
            var sill = new Rect(win.Left - 5, win.Bottom + 2, win.Width + 10, 5.5);
            context.DrawRectangle(_sillShade, null,
                new Rect(win.Left - 7, sill.Bottom, win.Width + 14, 8), 3, 3);
            context.DrawRectangle(_sill, null, sill, 2.5, 2.5);

            // 窗帘杆：贴顶一根细杆，两端是小圆头
            var rodY = 12.5;
            context.DrawLine(_rodPen, new Point(12, rodY), new Point(w - 12, rodY));
            context.DrawEllipse(_frameHi, null, new Point(12, rodY), 3.6, 3.6);
            context.DrawEllipse(_frameHi, null, new Point(w - 12, rodY), 3.6, 3.6);

            var open = _shown / 100.0;
            var panelTop = rodY + 2;
            var panelBottom = h - 3.5;
            var fullLeft = win.Left - 4;
            var fullRight = win.Right + 4;
            var fullW = fullRight - fullLeft;
            var fullH = panelBottom - panelTop;

            switch (CurtainStyle)
            {
                case CurtainStyle.SingleLeft:
                {
                    var gathered = Math.Min(26, fullW * 0.16);
                    var panelW = gathered + (1 - open) * (fullW - gathered);
                    DrawPanel(context, new Rect(fullLeft, panelTop, panelW, fullH), innerOnRight: true);
                    break;
                }
                case CurtainStyle.SingleRight:
                {
                    var gathered = Math.Min(26, fullW * 0.16);
                    var panelW = gathered + (1 - open) * (fullW - gathered);
                    DrawPanel(context, new Rect(fullRight - panelW, panelTop, panelW, fullH), innerOnRight: false);
                    break;
                }
                case CurtainStyle.Roller:
                {
                    DrawRoller(context, new Rect(fullLeft + 2, panelTop, fullW - 4, fullH), open);
                    break;
                }
                case CurtainStyle.Venetian:
                {
                    DrawVenetian(context, new Rect(fullLeft + 2, panelTop, fullW - 4, fullH), open);
                    break;
                }
                case CurtainStyle.Dream:
                {
                    DrawDream(context, new Rect(fullLeft, panelTop, fullW, fullH), open);
                    break;
                }
                default:
                {
                    // 两片对开：完全关闭时在中线合拢，完全打开时各自收成一小束
                    var half = (win.Right - win.Left) / 2 + 3;
                    var gathered = Math.Min(22, half * 0.24);
                    var panelW = gathered + (1 - open) * (half - gathered);
                    DrawPanel(context, new Rect(fullLeft, panelTop, panelW, fullH), innerOnRight: true);
                    DrawPanel(context, new Rect(fullRight - panelW, panelTop, panelW, fullH), innerOnRight: false);
                    break;
                }
            }
        }
    }

    private void DrawRoller(DrawingContext context, Rect area, double open)
    {
        // 顶部卷轴筒
        var drumH = 8.5;
        var drumRect = new Rect(area.Left - 2, area.Top - 1, area.Width + 4, drumH);
        context.DrawRectangle(_frameHi, null, drumRect, 4, 4);
        context.DrawLine(_pleatLight,
            new Point(drumRect.Left + 4, drumRect.Top + 2.2),
            new Point(drumRect.Right - 4, drumRect.Top + 2.2));

        // 垂下的帘面：open=0 拉到底，open=1 收到卷轴下沿
        var shadeTop = drumRect.Bottom - 2;
        var maxH = Math.Max(6, area.Bottom - shadeTop);
        var shadeH = Math.Max(4, (1 - open) * maxH);
        var shadeRect = new Rect(area.Left, shadeTop, area.Width, shadeH);

        using (context.PushClip(new RoundedRect(shadeRect, 1.5)))
        {
            context.DrawRectangle(_panel, null, shadeRect);
            // 极淡横纹增加布感
            for (var y = shadeRect.Top + 14; y < shadeRect.Bottom - 6; y += 16)
                context.DrawLine(_pleatLight, new Point(shadeRect.Left, y), new Point(shadeRect.Right, y));
        }

        // 底部配重杆
        var barY = shadeRect.Bottom;
        context.DrawLine(_rodPen, new Point(area.Left - 1, barY), new Point(area.Right + 1, barY));
        context.DrawLine(_hemPen, new Point(area.Left, barY + 1.4), new Point(area.Right, barY + 1.4));
    }

    private void DrawVenetian(DrawingContext context, Rect area, double open)
    {
        const int slatCount = 12;
        var maxH = Math.Max(14, area.Height - 4);
        var currentH = Math.Max(16, (1 - open) * maxH + open * 18);
        var step = currentH / slatCount;
        // 叶片厚度随开合度变薄，体现「收拢 + 翻转透光」
        var thickness = Math.Max(1.8, (1 - open * 0.62) * Math.Min(7.5, step * 0.72));

        // 左右两根拉绳
        var cord1X = area.Left + area.Width * 0.22;
        var cord2X = area.Right - area.Width * 0.22;
        var bottomY = area.Top + currentH;
        context.DrawLine(_sashPen, new Point(cord1X, area.Top), new Point(cord1X, bottomY));
        context.DrawLine(_sashPen, new Point(cord2X, area.Top), new Point(cord2X, bottomY));

        for (var i = 0; i < slatCount; i++)
        {
            var y = area.Top + i * step + 1.5;
            var slat = new Rect(area.Left, y, area.Width, thickness);
            context.DrawRectangle(_panel, null, slat, 1.2, 1.2);
            context.DrawLine(_pleatLight, new Point(slat.Left + 2, slat.Top + 0.8), new Point(slat.Right - 2, slat.Top + 0.8));
            context.DrawLine(_pleatShade, new Point(slat.Left + 2, slat.Bottom - 0.6), new Point(slat.Right - 2, slat.Bottom - 0.6));
        }

        // 底轨
        context.DrawLine(_rodPen, new Point(area.Left - 1, bottomY), new Point(area.Right + 1, bottomY));
    }

    private void DrawDream(DrawingContext context, Rect area, double open)
    {
        // 梦幻帘：两侧各一组竖向柔纱帘片，关闭时均匀铺满、打开时向两侧压缩收拢
        const int vanesPerSide = 8;
        var halfW = area.Width / 2.0;
        var sideGather = Math.Min(26, halfW * 0.24);
        var sideSpan = sideGather + (1 - open) * (halfW - sideGather);
        var vaneStep = sideSpan / vanesPerSide;
        var vaneW = Math.Max(3.2, vaneStep * (0.86 - open * 0.28));

        for (var i = 0; i < vanesPerSide; i++)
        {
            // 左侧组
            var lx = area.Left + i * vaneStep;
            var lRect = new Rect(lx, area.Top, vaneW, area.Height);
            context.DrawRectangle(_panel, null, lRect, 1.5, 1.5);
            context.DrawLine(_pleatLight, new Point(lRect.Left + 0.9, lRect.Top + 2), new Point(lRect.Left + 0.9, lRect.Bottom - 2));
            context.DrawLine(_pleatShade, new Point(lRect.Right - 0.7, lRect.Top + 2), new Point(lRect.Right - 0.7, lRect.Bottom - 2));

            // 右侧组
            var rx = area.Right - (i + 1) * vaneStep + (vaneStep - vaneW);
            var rRect = new Rect(rx, area.Top, vaneW, area.Height);
            context.DrawRectangle(_panel, null, rRect, 1.5, 1.5);
            context.DrawLine(_pleatLight, new Point(rRect.Right - 0.9, rRect.Top + 2), new Point(rRect.Right - 0.9, rRect.Bottom - 2));
            context.DrawLine(_pleatShade, new Point(rRect.Left + 0.7, rRect.Top + 2), new Point(rRect.Left + 0.7, rRect.Bottom - 2));
        }

        // 顶部统一帘轨装饰线
        context.DrawLine(_gatherPen, new Point(area.Left + 1, area.Top + 4), new Point(area.Right - 1, area.Top + 4));
    }

    private void DrawPanel(DrawingContext context, Rect rect, bool innerOnRight)
    {
        if (rect.Width <= 0.5 || rect.Height <= 0.5) return;

        using (context.PushClip(new RoundedRect(rect, 2.5)))
        {
            context.DrawRectangle(_panel, null, rect, 2.5, 2.5);

            // 折痕贴着靠窗中线那一侧、按固定间距排，随帘边一起平移、从外侧帘边滑出去。
            // 不按当前帘宽重新等分：宽度每过几像素就整排重算一次，折痕会一起跳一下。
            const double pleatGap = 9.0;
            var edge = innerOnRight ? rect.Right : rect.Left;
            var direction = innerOnRight ? -1.0 : 1.0;
            var limit = innerOnRight ? rect.Left : rect.Right;
            var shade = true;
            for (var x = edge + direction * (pleatGap * 0.5);
                 direction < 0 ? x > limit : x < limit;
                 x += direction * pleatGap)
            {
                context.DrawLine(shade ? _pleatShade : _pleatLight,
                    new Point(x, rect.Top + 3), new Point(x, rect.Bottom - 2));
                shade = !shade;
            }

            // 顶部收褶处压深一点，底部留一道卷边
            context.DrawLine(_gatherPen, new Point(rect.Left + 1, rect.Top + 4.5),
                new Point(rect.Right - 1, rect.Top + 4.5));
            context.DrawLine(_hemPen, new Point(rect.Left + 1, rect.Bottom - 1.2),
                new Point(rect.Right - 1, rect.Bottom - 1.2));

            // 靠窗中线那一侧加一道内阴影，两片合拢时有前后层次
            var edgeX = innerOnRight ? rect.Right - 0.8 : rect.Left + 0.8;
            context.DrawLine(_edgePen,
                new Point(edgeX, rect.Top + 2), new Point(edgeX, rect.Bottom - 1));
        }
    }

    private void SyncPalette()
    {
        _paletteReady = true;
        var light = ActualThemeVariant == ThemeVariant.Light;

        if (light)
        {
            _backdrop = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#EEF1F7"), 0),
                    new GradientStop(Color.Parse("#DCE3EE"), 1),
                },
            };
            _frame = new SolidColorBrush(Color.Parse("#C6CFDE"));
            _frameHi = new SolidColorBrush(Color.Parse("#B4BECE"));
            _glass = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#CFE0F5"), 0),
                    new GradientStop(Color.Parse("#A8C0DE"), 1),
                },
            };
            _glassLight = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.15),
                    new GradientStop(Color.FromArgb(0x40, 255, 255, 255), 0.5),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.85),
                },
            };
            _rod = new SolidColorBrush(Color.Parse("#AEB9C9"));
            _sill = new SolidColorBrush(Color.Parse("#D5DCE7"));
            _sillShade = new SolidColorBrush(Color.FromArgb(0x1F, 0x4A, 0x55, 0x68));
            _panel = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0xD8, 0xFF, 0xFF, 0xFF), 0),
                    new GradientStop(Color.FromArgb(0xA8, 0xFF, 0xFF, 0xFF), 0.6),
                    new GradientStop(Color.FromArgb(0xC8, 0xFF, 0xFF, 0xFF), 1),
                },
            };
            _sashPen = new Pen(new SolidColorBrush(Color.FromArgb(0x8C, 0xC6, 0xCF, 0xDE)), 1.4);
            _pleatLight = new Pen(new SolidColorBrush(Color.FromArgb(0xB0, 0xFF, 0xFF, 0xFF)), 1.2);
            _pleatShade = new Pen(new SolidColorBrush(Color.FromArgb(0x22, 0x59, 0x6A, 0x82)), 1.6);
            _hemPen = new Pen(new SolidColorBrush(Color.FromArgb(0x33, 0x59, 0x6A, 0x82)), 1.2);
            _gatherPen = new Pen(new SolidColorBrush(Color.FromArgb(0x3D, 0x59, 0x6A, 0x82)), 1.1);
            _rodPen = new Pen(_rod, 2.6);
            _edgePen = new Pen(_gatherPen.Brush, 2.4);
        }
        else
        {
            _backdrop = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#1D2433"), 0),
                    new GradientStop(Color.Parse("#0F141D"), 1),
                },
            };
            _frame = new SolidColorBrush(Color.Parse("#2B3344"));
            _frameHi = new SolidColorBrush(Color.Parse("#465168"));
            _glass = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.Parse("#2B3A58"), 0),
                    new GradientStop(Color.Parse("#151D2B"), 1),
                },
            };
            _glassLight = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0, 0x9F, 0xC2, 0xF0), 0.12),
                    new GradientStop(Color.FromArgb(0x24, 0x9F, 0xC2, 0xF0), 0.48),
                    new GradientStop(Color.FromArgb(0, 0x9F, 0xC2, 0xF0), 0.82),
                },
            };
            _rod = new SolidColorBrush(Color.Parse("#39445A"));
            _sill = new SolidColorBrush(Color.Parse("#333C50"));
            _sillShade = new SolidColorBrush(Color.FromArgb(0x52, 0x00, 0x00, 0x00));
            _panel = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0x46, 0xF4, 0xF0, 0xE6), 0),
                    new GradientStop(Color.FromArgb(0x2A, 0xF4, 0xF0, 0xE6), 0.6),
                    new GradientStop(Color.FromArgb(0x40, 0xF4, 0xF0, 0xE6), 1),
                },
            };
            _sashPen = new Pen(new SolidColorBrush(Color.FromArgb(0x9E, 0x2B, 0x33, 0x44)), 1.4);
            _pleatLight = new Pen(new SolidColorBrush(Color.FromArgb(0x3A, 0xFF, 0xFC, 0xF2)), 1.2);
            _pleatShade = new Pen(new SolidColorBrush(Color.FromArgb(0x26, 0x00, 0x00, 0x00)), 1.6);
            _hemPen = new Pen(new SolidColorBrush(Color.FromArgb(0x3D, 0x00, 0x00, 0x00)), 1.2);
            _gatherPen = new Pen(new SolidColorBrush(Color.FromArgb(0x45, 0x00, 0x00, 0x00)), 1.1);
            _rodPen = new Pen(_rod, 2.6);
            _edgePen = new Pen(_gatherPen.Brush, 2.4);
        }
    }
}
