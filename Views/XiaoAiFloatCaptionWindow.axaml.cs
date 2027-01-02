// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy (modifications)
// SPDX-License-Identifier: GPL-3.0-only

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace MiHomeHub.Views;

public enum CaptionBubbleMode
{
    Listening,
    PreviewAi,
    PreviewSpeaker,
    PreviewCancel,
    AiWaiting,
    AiResult,
    SpeakerSent,
    Error,
}

/// <summary>
/// 悬浮圆环旁的多状态语音气泡：
/// 统一承载「实时识别字幕 + 斜十字手势提示 + 等待 AI 动画 + AI 回复 + 小爱发送状态 + 错误提示」。
/// 聆听期间保持不拦截点击（IsHitTestVisible=false）；进入结果态后允许悬停暂停自动关闭、滚动与点击关闭。
/// </summary>
public partial class XiaoAiFloatCaptionWindow : Window
{
    private const int GapDip = 4;

    private Window? _anchor;
    private DispatcherTimer? _dismissTimer;
    private DispatcherTimer? _waitAnimTimer;
    private DispatcherTimer? _outsideClickTimer;
    private bool _wasPointerDown;
    private long _outsideWatchStartMs;
    private int _waitStep;
    private bool _isHovered;
    private bool _isSpeaking;
    private bool _hasPausedSpeech;
    private bool _syncingAutoSpeakSlider;
    private bool _volumeDirty;
    private int _pendingVolume;
    private DispatcherTimer? _volSaveTimer;
    private DispatcherTimer? _replaySpinTimer;
    private long _replaySpinStartMs;
    private TimeSpan? _pendingDismiss;
    private Action? _actionCallback;
    private CaptionBubbleMode _mode = CaptionBubbleMode.Listening;

    public CaptionBubbleMode CurrentMode => _mode;

    public XiaoAiFloatCaptionWindow()
    {
        InitializeComponent();
        AddHandler(PointerPressedEvent, (_, _) => Services.AuxiliaryWindowFocus.NoteInteraction(),
            RoutingStrategies.Tunnel, handledEventsToo: true);
        SizeChanged += (_, _) =>
        {
            if (_anchor is { } anchor && IsVisible)
                PositionNear(anchor);
        };
        Closed += (_, _) =>
        {
            StopDismissTimer();
            StopWaitAnimation();
            StopOutsideClickWatch();
            FlushPendingVolume();
            Services.Speech.TtsService.Stop();
        };
    }

    public void ShowListening(Window anchor, string? text, CaptionBubbleMode mode)
    {
        var body = string.IsNullOrWhiteSpace(text) ? "正在聆听…" : text.Trim();

        // 已在同类聆听态且窗口可见：仅刷新文字，避免反复重设样式与异步重算定位
        if (IsVisible && _mode == mode && ReferenceEquals(_anchor, anchor))
        {
            if (!string.Equals(CaptionText.Text, body, StringComparison.Ordinal))
                CaptionText.Text = body;
            return;
        }

        StopDismissTimer();
        StopWaitAnimation();
        StopOutsideClickWatch();
        Services.Speech.TtsService.Stop();
        _isSpeaking = false;
        _hasPausedSpeech = false;
        _isHovered = false;
        _pendingDismiss = null;
        _actionCallback = null;
        _mode = mode;

        IsHitTestVisible = false;
        CloseBtn.IsVisible = false;
        AutoSpeakBar.IsVisible = false;
        QuoteText.IsVisible = false;
        WaitingRow.IsVisible = false;
        ActionBtn.IsVisible = false;
        HintText.IsVisible = true;
        BodyScroll.IsVisible = true;

        CaptionText.Text = body;
        CaptionText.TextAlignment = TextAlignment.Center;

        switch (mode)
        {
            case CaptionBubbleMode.PreviewAi:
                BadgeText.Text = "AI 小爱管家";
                HintText.Text = "松开发给 AI 小爱管家";
                ApplyTheme("ai");
                break;
            case CaptionBubbleMode.PreviewSpeaker:
                BadgeText.Text = "小爱同学";
                HintText.Text = "松开发给小爱同学";
                ApplyTheme("send");
                break;
            case CaptionBubbleMode.PreviewCancel:
                BadgeText.Text = "取消发送";
                HintText.Text = "松手取消本次语音";
                ApplyTheme("cancel");
                break;
            default:
                BadgeText.Text = "正在聆听";
                HintText.Text = "↑ AI 管家 · ↓ 小爱同学 · 左右/松手取消";
                ApplyTheme(null);
                break;
        }

        ShowAt(anchor);
    }

    public void ShowAiWaiting(Window anchor, string userQuery)
    {
        StopDismissTimer();
        Services.Speech.TtsService.Stop();
        _isSpeaking = false;
        _hasPausedSpeech = false;
        _actionCallback = null;
        _mode = CaptionBubbleMode.AiWaiting;

        IsHitTestVisible = true;
        CloseBtn.IsVisible = true;
        AutoSpeakBar.IsVisible = false;
        HintText.IsVisible = false;
        ActionBtn.IsVisible = false;
        BodyScroll.IsVisible = false;
        QuoteText.IsVisible = !string.IsNullOrWhiteSpace(userQuery);
        QuoteText.Text = userQuery;
        WaitingRow.IsVisible = true;
        BadgeText.Text = "AI 小爱管家";
        ApplyTheme("ai");

        StartWaitAnimation();
        ShowAt(anchor);
        StartOutsideClickWatch();
    }

    public void ShowAiResult(
        Window anchor,
        string userQuery,
        string replyText,
        TimeSpan autoDismiss,
        string? actionLabel = null,
        Action? onAction = null)
    {
        StopWaitAnimation();
        _mode = CaptionBubbleMode.AiResult;
        _actionCallback = onAction;

        IsHitTestVisible = true;
        CloseBtn.IsVisible = true;
        AutoSpeakBar.IsVisible = true;
        UpdateAutoSpeakVisual();
        HintText.IsVisible = false;
        WaitingRow.IsVisible = false;
        QuoteText.IsVisible = !string.IsNullOrWhiteSpace(userQuery);
        QuoteText.Text = userQuery;
        BodyScroll.IsVisible = true;
        var bodyText = string.IsNullOrWhiteSpace(replyText) ? "已完成" : replyText.Trim();
        CaptionText.Text = bodyText;
        CaptionText.TextAlignment = TextAlignment.Left;
        BadgeText.Text = "AI 小爱管家";
        ActionBtn.IsVisible = onAction is not null;
        if (!string.IsNullOrWhiteSpace(actionLabel)) ActionBtn.Content = actionLabel;
        ApplyTheme("ai");

        ShowAt(anchor);
        PresentReplyAudio(bodyText, autoDismiss);
        StartOutsideClickWatch();
    }

    public void ShowSpeakerSent(Window anchor, string message, TimeSpan autoDismiss)
    {
        StopWaitAnimation();
        _actionCallback = null;
        _mode = CaptionBubbleMode.SpeakerSent;

        IsHitTestVisible = true;
        CloseBtn.IsVisible = true;
        HintText.IsVisible = false;
        WaitingRow.IsVisible = false;
        QuoteText.IsVisible = false;
        ActionBtn.IsVisible = false;
        BodyScroll.IsVisible = true;
        var bodyText = string.IsNullOrWhiteSpace(message) ? "已发送到小爱同学" : message.Trim();
        CaptionText.Text = bodyText;
        CaptionText.TextAlignment = TextAlignment.Left;
        BadgeText.Text = "小爱同学";
        ApplyTheme("send");

        ShowAt(anchor);
        PresentReplyAudio(bodyText, autoDismiss);
        StartOutsideClickWatch();
    }

    public void ShowError(Window anchor, string message, TimeSpan autoDismiss)
    {
        StopWaitAnimation();
        _actionCallback = null;
        _mode = CaptionBubbleMode.Error;

        IsHitTestVisible = true;
        CloseBtn.IsVisible = true;
        HintText.IsVisible = false;
        WaitingRow.IsVisible = false;
        QuoteText.IsVisible = false;
        ActionBtn.IsVisible = false;
        BodyScroll.IsVisible = true;
        var bodyText = string.IsNullOrWhiteSpace(message) ? "识别失败，请重试" : message.Trim();
        CaptionText.Text = bodyText;
        CaptionText.TextAlignment = TextAlignment.Left;
        BadgeText.Text = "语音识别";
        ApplyTheme("error");

        ShowAt(anchor);
        PresentReplyAudio(bodyText, autoDismiss);
        StartOutsideClickWatch();
    }

    private bool IsReplyMode =>
        _mode is CaptionBubbleMode.AiResult or CaptionBubbleMode.SpeakerSent or CaptionBubbleMode.Error;

    private void PresentReplyAudio(string text, TimeSpan autoDismiss)
    {
        AutoSpeakBar.IsVisible = true;
        UpdateAutoSpeakVisual();
        _pendingDismiss = autoDismiss > TimeSpan.Zero ? autoDismiss : null;
        _hasPausedSpeech = false;
        if (Services.AppSettingsStore.AiFloatAutoSpeak && !string.IsNullOrWhiteSpace(text))
        {
            SpeakCurrentReply(text);
        }
        else
        {
            _isSpeaking = false;
            Services.Speech.TtsService.Stop();
            ScheduleDismiss(autoDismiss);
        }
    }

    public void Dismiss()
    {
        StopDismissTimer();
        StopWaitAnimation();
        StopOutsideClickWatch();
        Services.Speech.TtsService.Stop();
        _isSpeaking = false;
        _hasPausedSpeech = false;
        _isHovered = false;
        _pendingDismiss = null;
        _actionCallback = null;
        _anchor = null;
        _mode = CaptionBubbleMode.Listening;
        if (IsVisible) Hide();
    }

    private void ShowAt(Window anchor)
    {
        _anchor = anchor;
        if (!IsVisible) Show();
        Dispatcher.UIThread.Post(() => PositionNear(anchor), DispatcherPriority.Render);
    }

    private void ApplyTheme(string? stateClass)
    {
        foreach (var c in new[] { "ai", "send", "cancel", "error" })
        {
            Pill.Classes.Set(c, c == stateClass);
            StatusDot.Classes.Set(c, c == stateClass);
        }
    }

    private void ScheduleDismiss(TimeSpan delay)
    {
        StopDismissTimer();
        if (delay <= TimeSpan.Zero)
        {
            _pendingDismiss = null;
            return;
        }
        _pendingDismiss = delay;
        if (_isHovered) return;

        _dismissTimer = new DispatcherTimer { Interval = delay };
        _dismissTimer.Tick += (_, _) =>
        {
            StopDismissTimer();
            Dismiss();
        };
        _dismissTimer.Start();
    }

    private void StopDismissTimer()
    {
        if (_dismissTimer is null) return;
        _dismissTimer.Stop();
        _dismissTimer = null;
    }

    private void StartWaitAnimation()
    {
        StopWaitAnimation();
        _waitStep = 0;
        _waitAnimTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _waitAnimTimer.Tick += (_, _) =>
        {
            _waitStep = (_waitStep + 1) % 3;
            Dot1.Opacity = _waitStep == 0 ? 1.0 : 0.30;
            Dot2.Opacity = _waitStep == 1 ? 1.0 : 0.30;
            Dot3.Opacity = _waitStep == 2 ? 1.0 : 0.30;
        };
        Dot1.Opacity = 1.0;
        Dot2.Opacity = 0.30;
        Dot3.Opacity = 0.30;
        _waitAnimTimer.Start();
    }

    private void StopWaitAnimation()
    {
        if (_waitAnimTimer is null) return;
        _waitAnimTimer.Stop();
        _waitAnimTimer = null;
    }

    private void StartOutsideClickWatch()
    {
        if (!OperatingSystem.IsWindows()) return;
        _outsideWatchStartMs = Environment.TickCount64;
        _wasPointerDown = IsAnyMouseButtonDown();
        if (_outsideClickTimer is not null)
        {
            if (!_outsideClickTimer.IsEnabled) _outsideClickTimer.Start();
            return;
        }
        _outsideClickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
        _outsideClickTimer.Tick += OnOutsideClickTick;
        _outsideClickTimer.Start();
    }

    private void StopOutsideClickWatch()
    {
        if (_outsideClickTimer is null) return;
        _outsideClickTimer.Stop();
        _outsideClickTimer.Tick -= OnOutsideClickTick;
        _outsideClickTimer = null;
        _wasPointerDown = false;
    }

    private static bool IsAnyMouseButtonDown() =>
        (Services.Windows.Win32.GetAsyncKeyState(0x01) & 0x8000) != 0
        || (Services.Windows.Win32.GetAsyncKeyState(0x02) & 0x8000) != 0;

    private void OnOutsideClickTick(object? sender, EventArgs e)
    {
        if (!IsVisible)
        {
            StopOutsideClickWatch();
            return;
        }
        var down = IsAnyMouseButtonDown();
        var rising = down && !_wasPointerDown;
        _wasPointerDown = down;
        if (!rising) return;
        if (Environment.TickCount64 - _outsideWatchStartMs < 200) return;

        var cursor = TrayMenuWindow.CursorPosition();
        if (IsPointInWindow(cursor, this)) return;
        if (_anchor is { IsVisible: true } anchor && IsPointInWindow(cursor, anchor)) return;

        Dismiss();
    }

    private static bool IsPointInWindow(PixelPoint pt, Window win)
    {
        var scale = win.RenderScaling > 0 ? win.RenderScaling : 1.0;
        var wDip = win.Bounds.Width > 1 ? win.Bounds.Width : win.Width;
        var hDip = win.Bounds.Height > 1 ? win.Bounds.Height : win.Height;
        var wPx = (int)Math.Ceiling(Math.Max(1, wDip) * scale);
        var hPx = (int)Math.Ceiling(Math.Max(1, hDip) * scale);
        var pos = win.Position;
        return pt.X >= pos.X && pt.X <= pos.X + wPx && pt.Y >= pos.Y && pt.Y <= pos.Y + hPx;
    }

    private void OnPillPointerEntered(object? sender, PointerEventArgs e)
    {
        _isHovered = true;
        StopDismissTimer();
    }

    private void OnPillPointerExited(object? sender, PointerEventArgs e)
    {
        _isHovered = false;
        if (!_isSpeaking && _pendingDismiss is { } delay && IsVisible
            && _mode is CaptionBubbleMode.AiResult or CaptionBubbleMode.SpeakerSent or CaptionBubbleMode.Error)
        {
            ScheduleDismiss(delay);
        }
    }

    private void UpdateAutoSpeakVisual()
    {
        var on = Services.AppSettingsStore.AiFloatAutoSpeak;
        var vol = Services.AppSettingsStore.AiFloatAutoSpeakVolume;
        _pendingVolume = vol;
        _syncingAutoSpeakSlider = true;
        AutoSpeakSlider.Value = vol;
        _syncingAutoSpeakSlider = false;
        AutoSpeakSlider.Opacity = on ? 1.0 : 0.45;
        AutoSpeakSlider.SetValue(ToolTip.TipProperty, $"播报音量：{vol}%");
        AutoSpeakSlash.IsVisible = !on;
        var mutedBrush = Application.Current?.TryFindResource("Text3Brush", ActualThemeVariant, out var mr) == true && mr is IBrush mb
            ? mb : Brushes.Gray;
        var activeIconBrush = Application.Current?.TryFindResource("Accent2Brush", ActualThemeVariant, out var ar) == true && ar is IBrush ab
            ? ab : Brushes.MediumPurple;
        var activeTrackBrush = Application.Current?.TryFindResource("AccentBrush", ActualThemeVariant, out var tr) == true && tr is IBrush tb
            ? tb : activeIconBrush;
        AutoSpeakIcon.Stroke = on ? activeIconBrush : mutedBrush;
        AutoSpeakSlider.Foreground = on ? activeTrackBrush : mutedBrush;
        AutoSpeakBtn.SetValue(ToolTip.TipProperty, on
            ? $"自动播报回复：已开启 · 音量 {vol}%（点击关闭，滚轮调音量）"
            : $"自动播报回复：已关闭 · 音量 {vol}%（点击开启，滚轮调音量）");
    }

    private void OnAutoSpeakSliderChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_syncingAutoSpeakSlider) return;
        var nextVol = Math.Clamp((int)Math.Round(e.NewValue), 0, 100);
        if (nextVol == _pendingVolume) return;
        _pendingVolume = nextVol;
        _volumeDirty = true;
        // 拖动期间只做节流与后台 COM 更新，避免每像素同步写 settings.json / 阻塞 UI 线程
        AutoSpeakSlider.SetValue(ToolTip.TipProperty, $"播报音量：{nextVol}%");
        ScheduleVolumeCommit();
    }

    private void ScheduleVolumeCommit()
    {
        if (_volSaveTimer is null)
        {
            _volSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            _volSaveTimer.Tick += (_, _) => FlushPendingVolume();
        }
        _volSaveTimer.Stop();
        _volSaveTimer.Start();
    }

    private void FlushPendingVolume()
    {
        if (_volSaveTimer is not null) _volSaveTimer.Stop();
        if (!_volumeDirty) return;
        _volumeDirty = false;
        var vol = _pendingVolume;
        _ = System.Threading.Tasks.Task.Run(() =>
        {
            Services.AppSettingsStore.SetAiFloatAutoSpeakVolume(vol);
            Services.Speech.TtsService.SetVolume(vol);
        });
    }

    private void OnAutoSpeakWheel(object? sender, PointerWheelEventArgs e)
    {
        var delta = e.Delta.Y > 0 ? 10 : e.Delta.Y < 0 ? -10 : 0;
        if (delta == 0) return;
        var nextVol = Math.Clamp(Services.AppSettingsStore.AiFloatAutoSpeakVolume + delta, 0, 100);
        Services.AppSettingsStore.SetAiFloatAutoSpeakVolume(nextVol);
        Services.Speech.TtsService.SetVolume(nextVol);
        UpdateAutoSpeakVisual();
        e.Handled = true;
    }

    private void SpeakCurrentReply(string text)
    {
        StopDismissTimer();
        _isSpeaking = true;
        _hasPausedSpeech = false;
        Services.Speech.TtsService.Speak(text, () => Dispatcher.UIThread.Post(() =>
        {
            _isSpeaking = false;
            _hasPausedSpeech = false;
            if (!_isHovered && _pendingDismiss is { } delay && IsVisible && IsReplyMode)
                ScheduleDismiss(delay);
        }));
    }

    private void OnReplayClick(object? sender, RoutedEventArgs e)
    {
        if (!IsReplyMode || string.IsNullOrWhiteSpace(CaptionText.Text)) return;
        StartReplaySpin();
        if (!Services.AppSettingsStore.AiFloatAutoSpeak)
        {
            Services.AppSettingsStore.SetAiFloatAutoSpeak(true);
            UpdateAutoSpeakVisual();
        }
        SpeakCurrentReply(CaptionText.Text);
    }

    private void StartReplaySpin()
    {
        _replaySpinStartMs = Environment.TickCount64;
        if (ReplayIcon.RenderTransform is not RotateTransform rot)
        {
            rot = new RotateTransform(0);
            ReplayIcon.RenderTransform = rot;
        }
        rot.Angle = 0;
        if (_replaySpinTimer is null)
        {
            _replaySpinTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _replaySpinTimer.Tick += (_, _) =>
            {
                const double durationMs = 420.0;
                var t = Math.Clamp((Environment.TickCount64 - _replaySpinStartMs) / durationMs, 0.0, 1.0);
                var eased = 1.0 - Math.Pow(1.0 - t, 3.0);
                if (ReplayIcon.RenderTransform is RotateTransform r)
                    r.Angle = 360.0 * eased;
                if (t >= 1.0)
                {
                    _replaySpinTimer?.Stop();
                    if (ReplayIcon.RenderTransform is RotateTransform doneRot)
                        doneRot.Angle = 0;
                }
            };
        }
        _replaySpinTimer.Start();
    }

    private void OnAutoSpeakClick(object? sender, RoutedEventArgs e)
    {
        var next = !Services.AppSettingsStore.AiFloatAutoSpeak;
        Services.AppSettingsStore.SetAiFloatAutoSpeak(next);
        UpdateAutoSpeakVisual();
        if (!next)
        {
            if (_isSpeaking)
            {
                _hasPausedSpeech = true;
                _isSpeaking = false;
                Services.Speech.TtsService.Pause();
            }
            if (!_isHovered && _pendingDismiss is { } delay && IsVisible && IsReplyMode)
                ScheduleDismiss(delay);
        }
        else if (IsReplyMode)
        {
            if (_hasPausedSpeech)
            {
                StopDismissTimer();
                _hasPausedSpeech = false;
                _isSpeaking = true;
                Services.Speech.TtsService.Resume();
            }
            else if (!string.IsNullOrWhiteSpace(CaptionText.Text))
            {
                SpeakCurrentReply(CaptionText.Text);
            }
        }
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Dismiss();

    private void OnActionClick(object? sender, RoutedEventArgs e)
    {
        var cb = _actionCallback;
        Dismiss();
        cb?.Invoke();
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
        var ringPad = (int)Math.Round(14 * scale);
        var capPad = (int)Math.Round(10 * scale);

        var ringLeft = anchor.Position.X + ringPad;
        var ringRight = anchor.Position.X + aw - ringPad;
        var ringTop = anchor.Position.Y + ringPad;
        var ringBottom = anchor.Position.Y + ah - ringPad;
        var ringCenterX = anchor.Position.X + aw / 2;
        var ringCenterY = anchor.Position.Y + ah / 2;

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
            x = ringLeft - gap - cw + capPad;
            y = ringCenterY - ch / 2;
        }
        else if (nearLeftEdge && spaceRight >= visibleCw + gap)
        {
            x = ringRight + gap - capPad;
            y = ringCenterY - ch / 2;
        }
        else if (spaceBelow >= visibleCh + gap || spaceBelow >= spaceAbove)
        {
            x = ringCenterX - cw / 2;
            y = ringBottom + gap - capPad;
        }
        else
        {
            x = ringCenterX - cw / 2;
            y = ringTop - gap - ch + capPad;
        }

        x = Math.Clamp(x, wa.X, Math.Max(wa.X, wa.Right - cw));
        y = Math.Clamp(y, wa.Y, Math.Max(wa.Y, wa.Bottom - ch));
        Position = new PixelPoint(x, y);
    }
}
