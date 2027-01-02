// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeHub.Models;
using MiHomeHub.Services;
using MiHomeHub.Services.CameraMedia;
using MiHomeHub.Services.Speech;
using QRCoder;

namespace MiHomeHub.ViewModels;

public enum FloatingCaptionKind { AiWaiting, AiResult, SpeakerSent, Error, Dismiss }

public sealed record FloatingCaptionEvent(
    FloatingCaptionKind Kind,
    string TitleOrQuery,
    string Message,
    bool HasOpenAiAction = false);

public partial class MainViewModel
{
    public event Action<FloatingCaptionEvent>? FloatingCaptionUpdated;

    private bool _voiceFromFloatingRing;
    // ===== 语音输入：豆包流式识别，识别完只把文字填进输入框，发不发由用户决定 =====

    /// <summary>小爱同学浮层的语音输入按钮：语音识别在 AI 分栏里配置，开发入口不展示时一并隐藏。</summary>
    [JsonIgnore]
    public bool VoiceMicVisible => DeveloperEntriesVisible;

    /// <summary>语音输入快捷键（如 Ctrl + Alt + Shift + Q / Fn），快捷键变动时同步过来；空串表示没绑 / 已停用。</summary>
    private string _voiceDictationHotkeyHint = "";

    private void SetVoiceDictationHotkeyHint(string hint)
    {
        hint ??= "";
        if (_voiceDictationHotkeyHint == hint) return;
        _voiceDictationHotkeyHint = hint;
        OnPropertyChanged(nameof(VoiceMicTip));
        OnPropertyChanged(nameof(VoiceInputWatermark));
    }

    /// <summary>小爱同学面板麦克风的悬停气泡：当前语音输入法有快捷键时把用法一起说清。</summary>
    public string VoiceMicTip => string.IsNullOrEmpty(_voiceDictationHotkeyHint)
        ? "语音输入：点一下开始，再点一下停止；按住说话，松开结束"
        : $"语音输入：点一下开始，再点一下停止；按住说话，松开结束\n长按 {_voiceDictationHotkeyHint} 说话，短按 {_voiceDictationHotkeyHint} 开关";

    /// <summary>小爱同学面板输入框的占位文案：绑了快捷键就在气泡里顺手提示。</summary>
    public string VoiceInputWatermark => string.IsNullOrEmpty(_voiceDictationHotkeyHint)
        ? "说点什么，例如「打开客厅灯」"
        : $"说点什么，例如「打开客厅灯」 · 长按 {_voiceDictationHotkeyHint} 说话";

    [ObservableProperty] private bool _isVoiceListening;

    /// <summary>实时麦克风音量 0–1，驱动麦克风按钮里的流式声波动画。</summary>
    [ObservableProperty] private double _voiceLevel;

    /// <summary>底部常驻说明只在既没在听、也没反馈时显示。点听期间让位给流式声波。</summary>
    public bool ShowVoiceIdleHint => !HasVoiceHint && !IsVoiceListening;

    partial void OnIsVoiceListeningChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowVoiceIdleHint));
        OnPropertyChanged(nameof(IsVoiceBarsActive));
    }

    private ISpeechSession? _voiceDictation;
    private bool _voiceConnecting;
    private bool _voiceStopPending;
    private bool _autoSendVoiceOnComplete;

    private System.Threading.CancellationTokenSource? _floatTailStopCts;

    private void CancelPendingFloatTailStop()
    {
        var cts = _floatTailStopCts;
        _floatTailStopCts = null;
        if (cts is null) return;
        try { cts.Cancel(); } catch { }
        try { cts.Dispose(); } catch { }
    }

    /// <summary>悬浮圆环长按开始收音：按下阶段仅校验语音引擎就绪（不因音箱离线阻断 AI/界面指令）。</summary>
    public bool BeginFloatingVoiceHold()
    {
        CancelPendingFloatTailStop();
        if (!DeveloperEntriesVisible)
        {
            FloatingCaptionUpdated?.Invoke(new(FloatingCaptionKind.Error, "", "请先开启开发模式并配置语音识别"));
            return false;
        }
        if (!SpeechConfigStore.IsConfigured)
        {
            FloatingCaptionUpdated?.Invoke(new(FloatingCaptionKind.Error, "", "请先配置语音识别模型或 Token"));
            return false;
        }
        if (!OperatingSystem.IsWindows())
        {
            FloatingCaptionUpdated?.Invoke(new(FloatingCaptionKind.Error, "", "语音输入仅支持 Windows"));
            return false;
        }

        if (_voiceDictation is not null)
        {
            _voiceFromFloatingRing = true;
            return true;
        }
        VoiceText = "";
        _voiceFromFloatingRing = true;
        _ = StartVoiceDictationCoreAsync(autoSend: false, playBeep: false);
        return true;
    }

    private bool _routeVoiceToAi;

    /// <summary>悬浮圆环松手：send=true（下滑）识别完自动发送给小爱音箱；send=false 静默取消。</summary>
    public void EndFloatingVoiceHold(bool send)
    {
        if (!send)
        {
            CancelFloatingVoiceHold();
            return;
        }
        var session = _voiceDictation;
        if (session is null) return;
        if (VoiceSpeaker is not { IsOnline: true } spk)
        {
            AbortVoiceDictation();
            FloatingCaptionUpdated?.Invoke(new(
                FloatingCaptionKind.Error,
                "",
                VoiceSpeaker is null ? "未选择支持小爱的音箱" : $"{VoiceSpeaker.Name} 当前离线"));
            return;
        }
        _ = spk;
        ScheduleFloatTailStop(session, autoSend: true, routeToAi: false);
    }

    /// <summary>悬浮圆环上滑松手：识别完成后交由分流器执行本地界面指令或 AI 管家回复（结果直接显示在圆环旁气泡内）。</summary>
    public void EndFloatingVoiceToAi()
    {
        var session = _voiceDictation;
        if (session is null) return;
        ScheduleFloatTailStop(session, autoSend: false, routeToAi: true);
    }

    private void ScheduleFloatTailStop(ISpeechSession session, bool autoSend, bool routeToAi)
    {
        CancelPendingFloatTailStop();
        _autoSendVoiceOnComplete = autoSend;
        _routeVoiceToAi = routeToAi;
        var cts = new System.Threading.CancellationTokenSource();
        _floatTailStopCts = cts;
        var token = cts.Token;
        _ = Dispatcher.UIThread.InvokeAsync(async () =>
        {
            try
            {
                await Task.Delay(280, token);
                if (!token.IsCancellationRequested && ReferenceEquals(_voiceDictation, session))
                    await StopVoiceDictationAsync();
            }
            catch (OperationCanceledException)
            {
                // 280ms 内用户再次按下说话，已取消本次收尾
            }
            finally
            {
                if (ReferenceEquals(_floatTailStopCts, cts)) _floatTailStopCts = null;
                cts.Dispose();
            }
        });
    }

    /// <summary>悬浮圆环取消：静默中止识别，不弹右下角通知。</summary>
    public void CancelFloatingVoiceHold()
    {
        CancelPendingFloatTailStop();
        AbortVoiceDictation();
    }

    /// <summary>点麦克风：没在听就开始，在听就收尾。</summary>
    [RelayCommand]
    private async Task ToggleVoiceDictationAsync()
    {
        if (_voiceDictation is not null)
        {
            await StopVoiceDictationAsync();
            return;
        }

        await StartVoiceDictationCoreAsync(autoSend: false);
    }

    /// <summary>开始语音输入（轻点与按住共用）。连接期间就进入听的状态，界面立刻给反馈。</summary>
    [RelayCommand]
    private Task StartVoiceDictationAsync() => StartVoiceDictationCoreAsync(autoSend: false);

    /// <summary>收集当前家庭的房间名、场景名与设备名作为云识别热词，提升专有名词识别率。</summary>
    private List<string> CollectVoiceHotwords()
    {
        var words = new List<string>(VolcAsrProtocol.MaxHotwords);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? raw)
        {
            var w = (raw ?? "").Trim();
            if (w.Length is < 2 or > 16) return;
            if (seen.Add(w) && words.Count < VolcAsrProtocol.MaxHotwords)
                words.Add(w);
        }

        foreach (var r in Rooms) Add(r.Name);
        foreach (var s in _scenes) Add(s.Name);
        foreach (var d in _allDevices)
        {
            if (IsDeletedDevice(d)) continue;
            Add(d.Name);
            if (words.Count >= VolcAsrProtocol.MaxHotwords) break;
        }
        return words;
    }

    private bool _voicePlayBeep = true;

    private async Task StartVoiceDictationCoreAsync(bool autoSend, bool playBeep = true)
    {
        // 语音识别配置在 AI 分栏里，开发模式关闭时不响应任何麦克风入口
        if (!DeveloperEntriesVisible || _voiceDictation is not null) return;
        _autoSendVoiceOnComplete = autoSend;
        _routeVoiceToAi = false;
        _voicePlayBeep = playBeep;

        var config = SpeechConfigStore.Current;
        ISpeechSession session = config.IsLocal
            ? new SherpaOnnxSpeechSession(config)
            : new VolcAsrSession(config, CollectVoiceHotwords());
        session.PartialText += text => Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(_voiceDictation, session)) VoiceText = text;
        });
        session.Level += level => Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(_voiceDictation, session) && IsVoiceListening) VoiceLevel = level;
        });
        session.Completed += text => Dispatcher.UIThread.Post(() => FinishVoiceDictation(session, text));
        session.Failed += message => Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(_voiceDictation, session)) return;
            var fromFloat = _voiceFromFloatingRing;
            FinishVoiceDictation(session, null);
            SetVoiceHint(message, true);
            if (fromFloat)
                FloatingCaptionUpdated?.Invoke(new(FloatingCaptionKind.Error, "", message));
            Log($"语音输入失败：{message}");
        });

        _voiceDictation = session;
        _voiceConnecting = true;
        _voiceStopPending = false;
        IsVoiceListening = true;
        VoiceText = "";
        VoiceLevel = 0;
        SetVoiceHint("", false);

        // 先开麦预缓冲，不等云端 WebSocket 握手（~300ms），避免丢掉前几个字；
        // 按住说话（autoSend）模式改用视觉圆环/声波即时反馈，不再提前播提示音以免外放回声污染首包识别。

        try
        {
            await session.StartAsync();
        }
        catch (Exception ex)
        {
            _voiceConnecting = false;
            if (!ReferenceEquals(_voiceDictation, session)) return;   // 连接期间已被取消/关闭
            var fromFloat = _voiceFromFloatingRing;
            _voiceFromFloatingRing = false;
            _voiceDictation = null;
            ClearListeningState();
            session.Dispose();
            var message = ex is SpeechException ? ex.Message : $"语音输入起不来：{ex.Message}";
            SetVoiceHint(message, true);
            if (fromFloat)
                FloatingCaptionUpdated?.Invoke(new(FloatingCaptionKind.Error, "", message));
            if (_autoSendVoiceOnComplete)
                ShowVoiceToast(ex is SpeechException ? ex.Message : "语音输入启动失败", isError: true);
            _autoSendVoiceOnComplete = false;
            return;
        }

        _voiceConnecting = false;
        if (!ReferenceEquals(_voiceDictation, session)) return;

        // 连接期间用户已经松手/点了停止：连上后立刻收尾
        if (_voiceStopPending)
        {
            _voiceStopPending = false;
            ClearListeningState();
            SetVoiceHint("正在收尾…", false);
            if (_voicePlayBeep) VoiceBeep.PlayStop();
            await session.StopAsync();
            return;
        }

        if (!autoSend && _voicePlayBeep) VoiceBeep.PlayStart();
    }

    [RelayCommand]
    private async Task StopVoiceDictationAsync()
    {
        var session = _voiceDictation;
        if (session is null) return;

        // 还在建连：先记下，等 Start 走完立即收尾
        if (_voiceConnecting)
        {
            _voiceStopPending = true;
            return;
        }
        if (!IsVoiceListening) return;

        ClearListeningState();
        SetVoiceHint("正在收尾…", false);
        if (_voicePlayBeep) VoiceBeep.PlayStop();
        await session.StopAsync();
    }

    private void FinishVoiceDictation(ISpeechSession session, string? text)
    {
        if (!ReferenceEquals(_voiceDictation, session)) return;

        var autoSend = _autoSendVoiceOnComplete;
        var routeToAi = _routeVoiceToAi;
        var fromFloat = _voiceFromFloatingRing;
        _autoSendVoiceOnComplete = false;
        _routeVoiceToAi = false;
        _voiceFromFloatingRing = false;
        _voiceDictation = null;
        _voiceConnecting = false;
        _voiceStopPending = false;
        ClearListeningState();
        session.Dispose();

        var clean = (text ?? "").Trim()
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Replace('\t', ' ')
            .Trim('。', '！', '？', '，', '、', '；', '：', '.', '!', '?', ',', ';', ':', ' ');
        var hasContent = clean.Length > 0 && clean.Any(char.IsLetterOrDigit);
        if (hasContent)
        {
            VoiceText = clean;
            Log($"语音识别（{clean.Length} 字）：{clean}");
            if (routeToAi)
            {
                _ = RouteFloatingVoiceToAiAsync(clean);
            }
            else if (autoSend)
            {
                if (fromFloat)
                {
                    FloatingCaptionUpdated?.Invoke(new(FloatingCaptionKind.AiWaiting, clean, "正在发送给小爱音箱…"));
                    _ = SendVoiceCoreAsync(fromFloat: true);
                }
                else
                {
                    ShowVoiceToast(clean, isError: false);
                    _ = SendVoiceCoreAsync(fromFloat: false);
                }
            }
            else
            {
                SetVoiceHint("识别好了，回车发送", false);
            }
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(text))
                Log($"语音识别仅含标点或无效内容（已忽略）：{text}");
            SetVoiceHint("没听清，再说一次", true);
            if (autoSend || routeToAi)
            {
                if (fromFloat)
                    FloatingCaptionUpdated?.Invoke(new(FloatingCaptionKind.Error, "", "没听清，再说一次"));
                else
                    ShowVoiceToast("没听清，再说一次", isError: true);
            }
        }
    }

    private int _floatingAiRequestSeq;

    /// <summary>
    /// 悬浮窗上滑语音分流（不再主动弹出 AI 小爱管家窗口）：
    /// 1. 明确的本软件界面/MCP 控制指令直接静默执行，结果展示在圆环旁紫蓝气泡内；
    /// 2. 其余需要模型理解/回复的指令，立即在气泡内显示等待动画，并在完成后把回复就地显示出来；
    ///    若需要点击确认卡/多选卡，气泡提供「在管家窗口中继续」按钮。
    /// </summary>
    private async Task RouteFloatingVoiceToAiAsync(string clean)
    {
        var reqId = System.Threading.Interlocked.Increment(ref _floatingAiRequestSeq);
        bool IsStale() => reqId != System.Threading.Volatile.Read(ref _floatingAiRequestSeq);

        var direct = FloatingAiCommandRouter.TryMatch(clean);
        if (direct is not null)
        {
            try
            {
                var call = new AiToolCall($"float-{Guid.NewGuid():N}", direct.ToolName, direct.ArgumentsJson);
                var result = await AiHomeTools.ExecuteAsync(call, BuildMcpToolContext());
                if (IsStale()) return;
                var msg = ExtractToolMessage(result.Content, clean);
                FloatingCaptionUpdated?.Invoke(result.Ok
                    ? new(FloatingCaptionKind.AiResult, clean, msg)
                    : new(FloatingCaptionKind.Error, clean, msg));
            }
            catch (Exception ex)
            {
                if (!IsStale())
                    FloatingCaptionUpdated?.Invoke(new(FloatingCaptionKind.Error, clean, $"指令执行失败：{ex.Message}"));
            }
            return;
        }

        if (!DeveloperEntriesVisible || !AiConfigStore.IsConfigured)
        {
            FloatingCaptionUpdated?.Invoke(new(FloatingCaptionKind.Error, clean, "请先在设置 → AI 中配置对话模型"));
            return;
        }

        FloatingCaptionUpdated?.Invoke(new(FloatingCaptionKind.AiWaiting, clean, ""));
        AttachAiChatOnly();
        var startIndex = AiChat.Messages.Count;

        try
        {
            await AiChat.AskTextAsync(clean, interruptIfBusy: true);
        }
        catch (Exception ex)
        {
            if (!IsStale())
                FloatingCaptionUpdated?.Invoke(new(FloatingCaptionKind.Error, clean, $"AI 回复失败：{ex.Message}"));
            return;
        }

        if (IsStale()) return;

        // 若本轮触发了会话重置导致 Count < startIndex，从 0 开始向后回溯以免漏掉回复
        if (startIndex > AiChat.Messages.Count) startIndex = 0;

        // 从本轮新增消息里提取最终助手回复、错误或交互卡片提示
        string? reply = null;
        var needsWindow = false;
        var isError = false;
        for (var i = AiChat.Messages.Count - 1; i >= startIndex; i--)
        {
            var entry = AiChat.Messages[i];
            if (entry.Kind is "confirm" or "pick" or "imgpick")
            {
                needsWindow = true;
                if (string.IsNullOrWhiteSpace(reply) && !string.IsNullOrWhiteSpace(entry.Text))
                    reply = entry.Text;
            }
            else if (entry.Kind == "assistant" && !string.IsNullOrWhiteSpace(entry.Text))
            {
                reply = entry.Text;
                break;
            }
            else if (entry.Kind == "error" && !string.IsNullOrWhiteSpace(entry.Text))
            {
                reply = entry.Text;
                isError = true;
                break;
            }
        }

        if (isError)
        {
            FloatingCaptionUpdated?.Invoke(new(FloatingCaptionKind.Error, clean, reply!));
            return;
        }

        FloatingCaptionUpdated?.Invoke(new(
            FloatingCaptionKind.AiResult,
            clean,
            string.IsNullOrWhiteSpace(reply) ? (needsWindow ? "需要你确认后继续操作" : "已完成") : reply,
            HasOpenAiAction: needsWindow));
    }

    private static string ExtractToolMessage(string? content, string fallback)
    {
        if (string.IsNullOrWhiteSpace(content)) return fallback;
        try
        {
            var node = System.Text.Json.Nodes.JsonNode.Parse(content);
            var msg = node?["message"]?.GetValue<string>();
            return string.IsNullOrWhiteSpace(msg) ? fallback : msg;
        }
        catch
        {
            return content.Length > 40 ? content[..40] : content;
        }
    }

    private void AbortVoiceDictation()
    {
        var session = _voiceDictation;
        if (session is null) return;

        _autoSendVoiceOnComplete = false;
        _routeVoiceToAi = false;
        _voiceFromFloatingRing = false;

        _voiceDictation = null;
        _voiceConnecting = false;
        _voiceStopPending = false;
        ClearListeningState();
        session.Abort();
        session.Dispose();
    }

    private void ClearListeningState()
    {
        IsVoiceListening = false;
        IsVoiceHoldOverlayOpen = false;
        VoiceLevel = 0;
    }

    /// <summary>
    /// 出声下发：静默标志按规格声明的类型先试（bool 传 false、uint8 传 1），
    /// 被云端判「值错误」再依次换兼容写法；全都不收返回 false，由调用方退回静默。
    /// 只有「参数值非法」才换写法——其它错误（离线、超时、没执行）换写法只会在设备上重复执行。
    /// </summary>
    private async Task<bool> TrySendSpeakingAsync(MijiaClient client, MijiaDevice d, string text)
    {
        var flags = d.TextDirectiveSilentFlags(silent: false);
        for (var i = 0; i < flags.Count; i++)
        {
            try
            {
                await client.SendTextDirectiveWithFlagAsync(
                    d.TargetDid, d.TextDirectiveSiid, d.TextDirectiveAiid, text, flags[i]);
                if (i > 0) Log($"{d.Name} 出声下发改用 {FlagText(flags[i])} 通过");
                return true;
            }
            catch (DeviceActionRejectedException ex) when (ex.IsParamValueRejected)
            {
                if (i == flags.Count - 1) return false;
                Log($"{d.Name} 不收静默标志 {FlagText(flags[i])}（{ex.Code}），换一种写法再试");
            }
        }
        return false;
    }

    /// <summary>日志里的标志写法：布尔按 true/false，其余按原值。</summary>
    private static string FlagText(object flag) => flag switch
    {
        bool b => b ? "true" : "false",
        _ => flag.ToString() ?? ""
    };

    private void SetVoiceHint(string text, bool isError)
    {
        _voiceWakeHintToken++;
        _voiceWakeHintDid = "";
        VoiceHint = text;
        VoiceHintIsError = isError;
    }

    /// <summary>抽屉里的播放/暂停：与音乐浮层、桌面媒体卡走同一条链路，按下后状态与按钮保持一致。</summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task ToggleSpeakerPlayAsync()
    {
        if (DrawerDevice is not { IsSpeaker: true } d) return;
        await ToggleSpeakerPlaybackAsync(d);
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task PreviousTrackAsync() => RunTrackStepAsync(false);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task NextTrackAsync() => RunTrackStepAsync(true);

}
