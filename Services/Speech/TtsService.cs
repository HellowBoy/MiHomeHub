// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;

namespace MiHomeHub.Services.Speech;

/// <summary>
/// 统一播报入口：根据 <see cref="AppSettingsStore.AiFloatAutoSpeakVoice"/> 自动分派给
/// Kokoro 离线多音色（Apache-2.0）、Edge 在线神经语音，或 Windows 本机 SAPI / OneCore 语音。
/// </summary>
public static class TtsService
{
    private enum ActiveEngine { Local, Edge, Kokoro }

    private static readonly object Gate = new();
    private static ActiveEngine _activeEngine = ActiveEngine.Local;
    private static int _generation;

    /// <summary>最近一次在线/Kokoro 音色回退到本机默认离线语音的原因（成功播放时清空）。</summary>
    public static string? LastFallbackReason { get; private set; }

    /// <summary>当所选音色不可用并自动回退到本机默认离线音色时触发。</summary>
    public static event Action<string>? FallbackOccurred;

    public static void Speak(string? text, Action? onCompleted = null)
    {
        var key = AppSettingsStore.AiFloatAutoSpeakVoice;
        lock (Gate)
        {
            var myGen = ++_generation;
            KokoroTtsPlayer.Stop();
            EdgeTtsPlayer.Stop();
            LocalTtsPlayer.Stop();
            LastFallbackReason = null;

            if (TtsVoiceCatalog.IsKokoroVoice(key))
            {
                _activeEngine = ActiveEngine.Kokoro;
                var sid = TtsVoiceCatalog.ExtractKokoroSpeakerId(key);
                KokoroTtsPlayer.Speak(
                    text ?? "",
                    sid,
                    onCompleted,
                    onFallback: () =>
                    {
                        var reason = LocalTtsModelManager.IsKokoroInstalled()
                            ? "Kokoro 离线音色合成失败，已自动回退本机默认离线语音"
                            : "尚未下载 Kokoro 离线多音色模型，已临时回退本机默认离线语音";
                        TriggerFallback(myGen, text, onCompleted, reason);
                    });
            }
            else if (TtsVoiceCatalog.IsEdgeVoice(key))
            {
                _activeEngine = ActiveEngine.Edge;
                var shortName = TtsVoiceCatalog.ExtractEdgeShortName(key);
                EdgeTtsPlayer.Speak(
                    text ?? "",
                    shortName,
                    onCompleted,
                    onFallback: () =>
                    {
                        var reason = $"在线音色（{shortName}）合成失败，已自动回退本机默认离线语音";
                        TriggerFallback(myGen, text, onCompleted, reason);
                    });
            }
            else
            {
                _activeEngine = ActiveEngine.Local;
                var tokenId = key == TtsVoiceCatalog.LocalDefaultKey ? null : TtsVoiceCatalog.ExtractLocalTokenId(key);
                LocalTtsPlayer.Speak(text, onCompleted, tokenId);
            }
        }
    }

    private static void TriggerFallback(int myGen, string? text, Action? onCompleted, string reason)
    {
        lock (Gate)
        {
            if (myGen != _generation) return;
            _activeEngine = ActiveEngine.Local;
            LastFallbackReason = reason;
        }
        DesktopLog.Write($"[TTS] {reason}");
        FallbackOccurred?.Invoke(reason);
        LocalTtsPlayer.Speak(text, onCompleted, localTokenId: null);
    }

    public static void Pause()
    {
        ActiveEngine engine;
        lock (Gate) engine = _activeEngine;
        switch (engine)
        {
            case ActiveEngine.Kokoro: KokoroTtsPlayer.Pause(); break;
            case ActiveEngine.Edge: EdgeTtsPlayer.Pause(); break;
            default: LocalTtsPlayer.Pause(); break;
        }
    }

    public static void Resume()
    {
        ActiveEngine engine;
        lock (Gate) engine = _activeEngine;
        switch (engine)
        {
            case ActiveEngine.Kokoro: KokoroTtsPlayer.Resume(); break;
            case ActiveEngine.Edge: EdgeTtsPlayer.Resume(); break;
            default: LocalTtsPlayer.Resume(); break;
        }
    }

    public static void Stop()
    {
        lock (Gate) _generation++;
        KokoroTtsPlayer.Stop();
        EdgeTtsPlayer.Stop();
        LocalTtsPlayer.Stop();
    }

    public static void SetVolume(int volume)
    {
        KokoroTtsPlayer.SetVolume(volume);
        EdgeTtsPlayer.SetVolume(volume);
        LocalTtsPlayer.SetVolume(volume);
    }
}
