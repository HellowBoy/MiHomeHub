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

    public static void Speak(string? text, Action? onCompleted = null)
    {
        var key = AppSettingsStore.AiFloatAutoSpeakVoice;
        lock (Gate)
        {
            var myGen = ++_generation;
            EdgeTtsPlayer.Stop();
            LocalTtsPlayer.Stop();
            _activeIsEdge = TtsVoiceCatalog.IsEdgeVoice(key);

            if (_activeIsEdge)
            {
                var shortName = TtsVoiceCatalog.ExtractEdgeShortName(key);
                EdgeTtsPlayer.Speak(
                    text ?? "",
                    shortName,
                    onCompleted,
                    onFallback: () =>
                    {
                        lock (Gate)
                        {
                            if (myGen != _generation) return;
                            _activeIsEdge = false;
                            LocalTtsPlayer.Speak(text, onCompleted, localTokenId: null);
                        }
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
