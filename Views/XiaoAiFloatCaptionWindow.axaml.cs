// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace MiHomeHub.Views;

/// <summary>
/// 悬浮圆环下方的实时语音识别字幕气泡：独立无焦点窗口，
/// 不改动圆环自身的 80×80 尺寸、拖动与贴边逻辑；靠近屏幕底部时自动翻到圆环上方。
/// </summary>
public partial class XiaoAiFloatCaptionWindow : Window
{
    private const int GapDip = 4;

    public XiaoAiFloatCaptionWindow()
    {
        InitializeComponent();
        SizeChanged += (_, _) =>
        {
            if (_anchor is { } anchor && IsVisible)
                PositionNear(anchor);
        };
    }

    private Window? _anchor;

    public void UpdateCaption(Window anchor, string? text, bool isSend, bool isAi)
    {
        _anchor = anchor;
        var body = string.IsNullOrWhiteSpace(text) ? "正在聆听…" : text.Trim();
        CaptionText.Text = body;
        HintText.Text = isSend
            ? "松开发给小爱同学"
            : isAi
                ? "松开发给 AI 小爱管家"
                : "↑ AI 管家 · ↓ 小爱同学 · 松手取消";

        Pill.Classes.Set("send", isSend);
        Pill.Classes.Set("ai", isAi);

        if (!IsVisible) Show();
        Dispatcher.UIThread.Post(() => PositionNear(anchor), DispatcherPriority.Render);
    }

    private void PositionNear(Window anchor)
    {
        if (!IsVisible || !anchor.IsVisible) return;
        var screen = anchor.Screens.ScreenFromWindow(anchor) ?? anchor.Screens.Primary;
        if (screen is null) return;

        var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
        var wa = screen.WorkingArea;
        var aw = Math.Max(80, (int)Math.Ceiling(anchor.Width * scale));
        var ah = Math.Max(80, (int)Math.Ceiling(anchor.Height * scale));
        var cw = (int)Math.Ceiling(Bounds.Width * scale);
        var ch = (int)Math.Ceiling(Bounds.Height * scale);
        if (cw < 4 || ch < 4) return;

        // 视觉内缩补偿：圆环窗口 80dp 里圆环占 52dp（每边留白 14dp），字幕窗口每边投影留白 10dp
        var gap = (int)Math.Round(GapDip * scale);
        var ringPad = (int)Math.Round(14 * scale);
        var capPad = (int)Math.Round(10 * scale);

        var ringLeft = anchor.Position.X + ringPad;
        var ringRight = anchor.Position.X + aw - ringPad;
        var ringTop = anchor.Position.Y + ringPad;
        var ringBottom = anchor.Position.Y + ah - ringPad;
        var ringCenterX = anchor.Position.X + aw / 2;
        var ringCenterY = anchor.Position.Y + ah / 2;

        // 居中放在上下时是否会碰到左右屏幕边缘
        var idealCenteredLeft = ringCenterX - cw / 2 + capPad;
        var idealCenteredRight = ringCenterX + cw / 2 - capPad;
        var nearLeftEdge = idealCenteredLeft < wa.X;
        var nearRightEdge = idealCenteredRight > wa.Right;

        var spaceLeft = ringLeft - wa.X;
        var spaceRight = wa.Right - ringRight;
        var spaceAbove = ringTop - wa.Y;
        var spaceBelow = wa.Bottom - ringBottom;
        var visibleCw = Math.Max(1, cw - capPad * 2);
        var visibleCh = Math.Max(1, ch - capPad * 2);

        int x, y;
        if (nearRightEdge && spaceLeft >= visibleCw + gap)
        {
            // 靠近右侧边缘：放到圆环左侧，垂直居中
            x = ringLeft - gap - cw + capPad;
            y = ringCenterY - ch / 2;
        }
        else if (nearLeftEdge && spaceRight >= visibleCw + gap)
        {
            // 靠近左侧边缘：放到圆环右侧，垂直居中
            x = ringRight + gap - capPad;
            y = ringCenterY - ch / 2;
        }
        else if (spaceBelow >= visibleCh + gap || spaceBelow >= spaceAbove)
        {
            // 水平居中无遮挡且下方空间充足：默认放下方
            x = ringCenterX - cw / 2;
            y = ringBottom + gap - capPad;
        }
        else
        {
            // 下方空间不足（靠近底部）：自动翻到圆环上方
            x = ringCenterX - cw / 2;
            y = ringTop - gap - ch + capPad;
        }

        x = Math.Clamp(x, wa.X, Math.Max(wa.X, wa.Right - cw));
        y = Math.Clamp(y, wa.Y, Math.Max(wa.Y, wa.Bottom - ch));
        Position = new PixelPoint(x, y);
    }
}
