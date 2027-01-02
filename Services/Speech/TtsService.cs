// Copyright (C) 2026 Feiyu
// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;

namespace MiHomeHub.Services.Speech;

/// <summary>
/// 统一播报入口：根据 <see cref="AppSettingsStore.AiFloatAutoSpeakVoice"/> 自动分派给
/// Edge 在线神经语音（断网/失败自动回退本机离线 TTS）或 Windows 本机 SAPI / OneCore 语音。
/// </summary>
public static class TtsService
{
    private static readonly object Gate = new();
    private static bool _activeIsEdge;
    private static int _generation;

    /// <summary>最近一次在线音色回退到离线语音的原因（成功播放时清空）。</summary>
    public static string? LastFallbackReason { get; private set; }

    /// <summary>当在线 Edge 音色不可用并自动回退到本机离线音色时触发。</summary>
    public static event Action<string>? FallbackOccurred;

    public static void Speak(string? text, Action? onCompleted = null)
    {
        var key = AppSettingsStore.AiFloatAutoSpeakVoice;
        lock (Gate)
        {
            var myGen = ++_generation;
            EdgeTtsPlayer.Stop();
            LocalTtsPlayer.Stop();
            _activeIsEdge = TtsVoiceCatalog.IsEdgeVoice(key);
            LastFallbackReason = null;

            if (_activeIsEdge)
            {
                var shortName = TtsVoiceCatalog.ExtractEdgeShortName(key);
                EdgeTtsPlayer.Speak(
                    text ?? "",
                    shortName,
                    onCompleted,
                    onFallback: () =>
                    {
                        var reason = $"在线音色（{shortName}）合成失败，已自动回退本机默认离线语音";
                        lock (Gate)
                        {
                            if (myGen != _generation) return;
                            _activeIsEdge = false;
                            LastFallbackReason = reason;
                        }
                        DesktopLog.Write($"[TTS] {reason}");
                        FallbackOccurred?.Invoke(reason);
                        LocalTtsPlayer.Speak(text, onCompleted, localTokenId: null);
                    });
            }
            else
            {
                var tokenId = key == TtsVoiceCatalog.LocalDefaultKey ? null : TtsVoiceCatalog.ExtractLocalTokenId(key);
                LocalTtsPlayer.Speak(text, onCompleted, tokenId);
            }
        }
    }

    public static void Pause()
    {
        bool edge;
        lock (Gate) edge = _activeIsEdge;
        if (edge) EdgeTtsPlayer.Pause();
        else LocalTtsPlayer.Pause();
    }

    public static void Resume()
    {
        bool edge;
        lock (Gate) edge = _activeIsEdge;
        if (edge) EdgeTtsPlayer.Resume();
        else LocalTtsPlayer.Resume();
    }

    public static void Stop()
    {
        lock (Gate) _generation++;
        EdgeTtsPlayer.Stop();
        LocalTtsPlayer.Stop();
    }

    public static void SetVolume(int volume)
    {
        EdgeTtsPlayer.SetVolume(volume);
        LocalTtsPlayer.SetVolume(volume);
    }
}
