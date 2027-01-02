// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy (modifications)
// SPDX-License-Identifier: GPL-3.0-only

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using MiHomeHub.Services;
using MiHomeHub.ViewModels;

namespace MiHomeHub.Views;

/// <summary>
/// 桌面「小爱同学」悬浮圆环：
/// - 拖动复用 Windows 原生 <see cref="Window.BeginMoveDrag"/> 与 <see cref="WindowDragSurface.NotifyIfMoved"/>，
///   与消息通知弹窗一致，彻底避免手动改 Position 与 PointerCapture 引起的抖动和锁死；
/// - 停靠到屏幕任意边缘（≤ 48 逻辑 dp）自动缩小为半透明圆环；离开边缘或按下聆听时恢复正常尺寸；
/// - 按住不动 120ms 进入语音聆听，松开自动发送；若按下后拖动，自动取消误触发的监听。
/// </summary>
public partial class XiaoAiFloatWindow : Window
{
    private const double EdgeDockThresholdDip = 48.0;
    private const int HoldDelayMs = 100;
    // 中心圆（声纹图标区域）半径：按住内圈说话，按住外圈圆环边缘直接拖动（贴边缩小时按 0.68 同步缩放）
    private const double CenterVoiceRadiusDip = 15.0;
    private const double DockedScale = 0.68;

    private DispatcherTimer? _holdTimer;
    private PointerPressedEventArgs? _pressArgs;
    private Point _pressPoint;
    private bool _pointerDown;
    private bool _dragging;
    private bool _holdTriggered;
    private bool _holdStartedListening;
    private FloatVoiceGesture _gesture;
    private XiaoAiFloatCaptionWindow? _captionWindow;
    private MainViewModel? _observedVm;

    public XiaoAiFloatWindow()
    {
        InitializeComponent();
        // 悬浮窗就绪时若当前选用 Kokoro 离线音色，后台静默预热模型以消除首条回复 1~3 秒冷加载延迟
        if (Services.AppSettingsStore.AiFloatAutoSpeak &&
            Services.Speech.TtsVoiceCatalog.IsKokoroVoice(Services.AppSettingsStore.AiFloatAutoSpeakVoice))
        {
            Services.Speech.KokoroTtsPlayer.WarmUpAsync();
        }

        AddHandler(PointerPressedEvent, (_, _) => AuxiliaryWindowFocus.NoteInteraction(),
            Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerPressedEvent, OnRingPointerPressed, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, OnRingPointerMoved, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, OnRingPointerReleased, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        AddHandler(PointerCaptureLostEvent, OnRingCaptureLost, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        PointerEntered += (_, _) => RingHost.Classes.Set("docked", false);
        PointerExited += (_, _) =>
        {
            if (!_pointerDown && !_dragging && _observedVm is not { IsVoiceListening: true })
                UpdateDockedState();
        };

        Opened += (_, _) =>
        {
            RestorePositionOrDefault();
            UpdateDockedState();
            AttachViewModel();
            EnsureTopmost();
        };
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && !IsVisible)
            {
                CancelHoldTimer();
                _captionWindow?.Dismiss();
            }
        };
        DataContextChanged += (_, _) => AttachViewModel();
        Closed += (_, _) =>
        {
            CancelHoldTimer();
            DetachViewModel();
            CloseCaption();
        };
    }

    private void AttachViewModel()
    {
        if (ReferenceEquals(_observedVm, DataContext)) return;
        DetachViewModel();
        if (DataContext is MainViewModel vm)
        {
            _observedVm = vm;
            vm.PropertyChanged += OnVmPropertyChanged;
            vm.FloatingCaptionUpdated += OnFloatingCaptionUpdated;
        }
    }

    private void DetachViewModel()
    {
        if (_observedVm is null) return;
        _observedVm.PropertyChanged -= OnVmPropertyChanged;
        _observedVm.FloatingCaptionUpdated -= OnFloatingCaptionUpdated;
        _observedVm = null;
    }

    private void OnVmPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is not (nameof(MainViewModel.IsVoiceListening) or nameof(MainViewModel.VoiceText))) return;
        if (Dispatcher.UIThread.CheckAccess()) SyncCaption();
        else Dispatcher.UIThread.Post(SyncCaption);
    }

    private void OnFloatingCaptionUpdated(FloatingCaptionEvent ev)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!IsVisible) return;
            _captionWindow ??= new XiaoAiFloatCaptionWindow();
            switch (ev.Kind)
            {
                case FloatingCaptionKind.AiWaiting:
                    _captionWindow.ShowAiWaiting(this, ev.TitleOrQuery);
                    break;
                case FloatingCaptionKind.AiResult:
                    var aiSec = AppSettingsStore.EffectiveVoiceToastDismissSeconds;
                    var aiDismiss = aiSec <= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(aiSec);
                    _captionWindow.ShowAiResult(
                        this,
                        ev.TitleOrQuery,
                        ev.Message,
                        aiDismiss,
                        ev.HasOpenAiAction ? "在管家窗口中继续" : null,
                        ev.HasOpenAiAction ? () => (_observedVm?.OpenAiChatCommand)?.Execute(null) : null);
                    break;
                case FloatingCaptionKind.SpeakerSent:
                    var spkSec = AppSettingsStore.EffectiveVoiceToastDismissSeconds;
                    var spkDismiss = spkSec <= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(spkSec);
                    _captionWindow.ShowSpeakerSent(this, ev.Message, spkDismiss);
                    break;
                case FloatingCaptionKind.Error:
                    var errSec = AppSettingsStore.EffectiveVoiceToastDismissSeconds;
                    var errDismiss = errSec <= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds(errSec);
                    _captionWindow.ShowError(this, ev.Message, errDismiss);
                    break;
                case FloatingCaptionKind.Dismiss:
                    _captionWindow.Dismiss();
                    break;
            }
        });
    }

    /// <summary>重新向 Windows 声明 HWND_TOPMOST（不抢焦点、不闪烁），防止主窗激活或切换主题后被压到下面。</summary>
    internal void EnsureTopmost()
    {
        if (!IsVisible) return;
        if (!Topmost) Topmost = true;
        if (!OperatingSystem.IsWindows()) return;
        if (TryGetPlatformHandle()?.Handle is { } hwnd && hwnd != nint.Zero)
        {
            Services.Windows.DesktopNative.SetWindowPos(
                hwnd,
                Services.Windows.DesktopNative.HWND_TOPMOST,
                0, 0, 0, 0,
                Services.Windows.DesktopNative.SWP_NOMOVE
                | Services.Windows.DesktopNative.SWP_NOSIZE
                | Services.Windows.DesktopNative.SWP_NOACTIVATE);
        }
    }

    private void SyncCaption()
    {
        if (_observedVm is not { IsVoiceListening: true } vm || !IsVisible)
        {
            // 只在聆听/手势预览态下随 IsVoiceListening=false 收起；AI 等待/结果/小爱已发送/错误卡片需保留展示
            if (_captionWindow is { CurrentMode: CaptionBubbleMode.Listening
                    or CaptionBubbleMode.PreviewAi
                    or CaptionBubbleMode.PreviewSpeaker
                    or CaptionBubbleMode.PreviewCancel })
            {
                _captionWindow.Dismiss();
            }
            return;
        }
        _captionWindow ??= new XiaoAiFloatCaptionWindow();
        var mode = _gesture switch
        {
            FloatVoiceGesture.SendToAi => CaptionBubbleMode.PreviewAi,
            FloatVoiceGesture.SendToSpeaker => CaptionBubbleMode.PreviewSpeaker,
            FloatVoiceGesture.Cancel => CaptionBubbleMode.PreviewCancel,
            _ => CaptionBubbleMode.Listening,
        };
        _captionWindow.ShowListening(this, vm.VoiceText, mode);
    }

    private void CloseCaption()
    {
        if (_captionWindow is null) return;
        var win = _captionWindow;
        _captionWindow = null;
        try { win.Close(); } catch { }
    }

    private void RestorePositionOrDefault()
    {
        var savedLeft = AppSettingsStore.FloatingXiaoAiLeft;
        var savedTop = AppSettingsStore.FloatingXiaoAiTop;
        var screen = Screens.Primary ?? Screens.All[0];
        if (screen is null) return;

        var work = screen.WorkingArea;
        var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
        var w = Math.Max(80, (int)Math.Ceiling(Width * scale));
        var h = Math.Max(80, (int)Math.Ceiling(Height * scale));

        int x, y;
        if (!double.IsNaN(savedLeft) && !double.IsNaN(savedTop))
        {
            var savedX = (int)Math.Round(savedLeft);
            var savedY = (int)Math.Round(savedTop);
            var savedScreen = Screens.ScreenFromPoint(new PixelPoint(savedX, savedY));
            var savedScale = savedScreen is { Scaling: > 0 } ? savedScreen.Scaling : scale;
            var sw = Math.Max(80, (int)Math.Ceiling(Width * savedScale));
            var sh = Math.Max(80, (int)Math.Ceiling(Height * savedScale));
            if (IsOnAnyScreen(savedX, savedY, sw, sh))
            {
                x = savedX;
                y = savedY;
                w = sw;
                h = sh;
                scale = savedScale;
            }
            else
            {
                var margin = (int)Math.Round(12 * scale);
                x = work.Right - w - margin;
                y = work.Bottom - h - margin;
            }
        }
        else
        {
            var margin = (int)Math.Round(12 * scale);
            x = work.Right - w - margin;
            y = work.Bottom - h - margin;
        }

        Position = ClampCenterToWorkArea(x, y, w, h, scale);
    }

    private PixelPoint ClampCenterToWorkArea(int x, int y, int w, int h, double scale)
    {
        var cx = x + w / 2;
        var cy = y + h / 2;
        var screen = Screens.ScreenFromPoint(new PixelPoint(cx, cy))
                     ?? Screens.ScreenFromWindow(this)
                     ?? Screens.Primary;
        if (screen is null) return new PixelPoint(x, y);
        var wa = screen.WorkingArea;
        // 支持半隐藏到屏幕四边：允许圆环中心贴到工作区边缘（最多半颗圆环藏出屏幕），既清爽又始终保留一半可悬停/拖动拉回
        var clampedCx = Math.Clamp(cx, wa.X, wa.Right);
        var clampedCy = Math.Clamp(cy, wa.Y, wa.Bottom);
        return new PixelPoint(clampedCx - w / 2, clampedCy - h / 2);
    }

    private void UpdateDockedState()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
        {
            RingHost.Classes.Set("docked", false);
            return;
        }

        var scale = screen.Scaling <= 0 ? 1.0 : screen.Scaling;
        var work = screen.WorkingArea;
        var w = (int)Math.Ceiling(Width * scale);
        var h = (int)Math.Ceiling(Height * scale);
        var threshold = (int)Math.Round(EdgeDockThresholdDip * scale);

        var distLeft = Position.X - work.X;
        var distRight = work.Right - (Position.X + w);
        var distTop = Position.Y - work.Y;
        var distBottom = work.Bottom - (Position.Y + h);

        var nearEdge = distLeft <= threshold || distRight <= threshold
                       || distTop <= threshold || distBottom <= threshold;
        RingHost.Classes.Set("docked", nearEdge);
    }

    private bool IsOnAnyScreen(int x, int y, int w, int h)
    {
        var rect = new PixelRect(x, y, w, h);
        foreach (var s in Screens.All)
        {
            if (s.WorkingArea.Intersects(rect))
                return true;
        }
        return false;
    }

    private void OnRingPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;

        CancelHoldTimer();
        _pressArgs = e;
        _pressPoint = e.GetPosition(this);
        _pointerDown = true;
        // 每次新的左键按下都重置 _dragging，防止上次 BeginMoveDrag 未移动位置导致状态永远卡死在 _dragging=true
        _dragging = false;
        _holdTriggered = false;
        _holdStartedListening = false;
        SetGesture(FloatVoiceGesture.None);

        var wasDocked = RingHost.Classes.Contains("docked");
        var cx = Width / 2.0;
        var cy = Height / 2.0;
        var dxCenter = _pressPoint.X - cx;
        var dyCenter = _pressPoint.Y - cy;
        var voiceRadius = wasDocked ? CenterVoiceRadiusDip * DockedScale : CenterVoiceRadiusDip;
        var pressedOuterRing = dxCenter * dxCenter + dyCenter * dyCenter > voiceRadius * voiceRadius;

        // 按下即展开到正常尺寸，方便操作与看清声波
        RingHost.Classes.Set("docked", false);

        // 单击按住悬浮窗边缘圆环部分：直接进入位置拖动模式（无需双击）
        if (pressedOuterRing)
        {
            _pointerDown = false;
            _pressArgs = null;
            _dragging = true;
            var start = Position;
            try
            {
                BeginMoveDrag(e);
            }
            catch (Exception ex)
            {
                DesktopLog.Write($"悬浮按钮拖动失败：{ex.Message}");
                _dragging = false;
                UpdateDockedState();
                return;
            }
            WindowDragSurface.NotifyIfMoved(this, start, win =>
            {
                var screen = win.Screens.ScreenFromWindow(win) ?? win.Screens.Primary;
                var scale = screen is null || screen.Scaling <= 0 ? 1.0 : screen.Scaling;
                var w = Math.Max(80, (int)Math.Ceiling(win.Width * scale));
                var h = Math.Max(80, (int)Math.Ceiling(win.Height * scale));
                var clamped = ClampCenterToWorkArea(win.Position.X, win.Position.Y, w, h, scale);
                if (clamped != win.Position) win.Position = clamped;

                AppSettingsStore.SetFloatingXiaoAiPosition(win.Position.X, win.Position.Y);
                _dragging = false;
                UpdateDockedState();
                EnsureTopmost();
            });
            e.Handled = true;
            return;
        }

        e.Pointer.Capture(this);

        _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(HoldDelayMs) };
        _holdTimer.Tick += (_, _) =>
        {
            CancelHoldTimer();
            if (!_pointerDown || _dragging) return;
            _holdTriggered = true;
            if (DataContext is MainViewModel vm)
                _holdStartedListening = vm.BeginFloatingVoiceHold();
        };
        _holdTimer.Start();
    }

    private void OnRingPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_pointerDown || _dragging || _pressArgs is not { } press) return;

        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed)
        {
            ResetPointerState();
            UpdateDockedState();
            return;
        }

        // 单次按住：以按下点为圆心，用斜十字（|dx| = |dy|）分为上下左右四区，上下区分别对应上滑 AI / 下滑小爱，左右区取消
        if (!_holdTriggered) return;

        var dx = point.Position.X - _pressPoint.X;
        var dy = point.Position.Y - _pressPoint.Y;
        var next = FloatingVoiceGestureClassifier.Classify(dx, dy);
        SetGesture(next);
    }

    private void OnRingPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_pointerDown) return;

        CancelHoldTimer();
        var wasHold = _holdTriggered;
        var started = _holdStartedListening;
        var gesture = _gesture;
        ResetPointerState();

        if (e.Pointer.Captured == this)
            e.Pointer.Capture(null);

        if (wasHold && started && DataContext is MainViewModel vm)
        {
            if (gesture == FloatVoiceGesture.SendToAi)
                vm.EndFloatingVoiceToAi();
            else if (gesture == FloatVoiceGesture.SendToSpeaker)
                vm.EndFloatingVoiceHold(send: true);
            else
                vm.CancelFloatingVoiceHold();
            e.Handled = true;
        }

        UpdateDockedState();
    }

    private void OnRingCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (!_pointerDown || _dragging) return;
        // 字幕窗弹出或系统瞬时抖动可能触发 CaptureLost，只要左键仍未松开就不中止聆听
        // （真正松开或取消时由 PointerReleased 收尾）
        if (_holdTriggered) return;

        CancelHoldTimer();
        var started = _holdStartedListening;
        ResetPointerState();

        if (started && DataContext is MainViewModel vm)
            vm.CancelFloatingVoiceHold();

        UpdateDockedState();
    }

    private void SetGesture(FloatVoiceGesture gesture)
    {
        if (_gesture == gesture) return;
        _gesture = gesture;
        RingHost.Classes.Set("gesture-send", gesture == FloatVoiceGesture.SendToSpeaker);
        RingHost.Classes.Set("gesture-ai", gesture == FloatVoiceGesture.SendToAi);
        if (_observedVm is { IsVoiceListening: true }) SyncCaption();
    }

    private void ResetPointerState()
    {
        _pointerDown = false;
        _pressArgs = null;
        _holdTriggered = false;
        _holdStartedListening = false;
        SetGesture(FloatVoiceGesture.None);
    }

    private void CancelHoldTimer()
    {
        if (_holdTimer is null) return;
        _holdTimer.Stop();
        _holdTimer = null;
    }
}
