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

    public void UpdateCaption(Window anchor, string? text, bool isSend, bool isCancel)
    {
        _anchor = anchor;
        var body = string.IsNullOrWhiteSpace(text) ? "正在聆听…" : text.Trim();
        CaptionText.Text = body;
        HintText.Text = isSend
            ? "松开发送指令"
            : isCancel
                ? "松开取消"
                : "↓ 下滑发送 · ↑ 上滑取消";

        Pill.Classes.Set("send", isSend);
        Pill.Classes.Set("cancel", isCancel);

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

        var gap = (int)Math.Round(GapDip * scale);
        var x = anchor.Position.X + (aw - cw) / 2;
        var y = anchor.Position.Y + ah + gap - (int)Math.Round(10 * scale);

        // 若下方空间不足（例如圆环停在屏幕底部），自动翻到圆环上方显示
        if (y + ch > wa.Bottom)
            y = anchor.Position.Y - ch - gap + (int)Math.Round(10 * scale);

        x = Math.Clamp(x, wa.X, Math.Max(wa.X, wa.Right - cw));
        y = Math.Clamp(y, wa.Y, Math.Max(wa.Y, wa.Bottom - ch));
        Position = new PixelPoint(x, y);
    }
}
