// Copyright (C) 2026 Feiyu
// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.IO;
using System.Net.WebSockets;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;

namespace MiHomeHub.Services.Speech;

/// <summary>
/// Edge 免费在线神经语音播放器（复用项目已有 NAudio 播放 MP3，零新增依赖）：
/// - 支持毫秒级 Pause / Resume / Stop 与实时 Volume（无 SAPI 缓冲尾音）；
/// - 网络异常或鉴权失败时自动触发 <paramref name="onFallback"/> 回退本机离线 TTS。
/// </summary>
public static class EdgeTtsPlayer
{
    private static readonly object Gate = new();
    private static CancellationTokenSource? _cts;
    private static WaveOutEvent? _waveOut;
    private static MemoryStream? _mp3Stream;
    private static Mp3FileReader? _mp3Reader;
    private static int _generation;
    private static bool _isPaused;
    private static float _volume = 1f;

    public static void Speak(
        string text,
        string voiceShortName,
        Action? onCompleted,
        Action? onFallback)
    {
        var clean = LocalTtsPlayer.CleanForSpeech(text);
        if (clean.Length == 0 || !OperatingSystem.IsWindows())
        {
            onCompleted?.Invoke();
            return;
        }

        int myGen;
        CancellationTokenSource cts;
        CancellationToken ct;
        lock (Gate)
        {
            StopLocked();
            myGen = ++_generation;
            _volume = Math.Clamp(AppSettingsStore.AiFloatAutoSpeakVolume, 0, 100) / 100f;
            _isPaused = false;
            cts = new CancellationTokenSource();
            _cts = cts;
            ct = cts.Token;
        }

        var sentences = LocalTtsPlayer.SplitForStreaming(clean);
        if (sentences.Count == 0)
        {
            onCompleted?.Invoke();
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                // 首句抢跑 + 下一句后台并行预合成：大幅缩短首字出声延迟
                var nextTask = SynthesizeAsync(sentences[0], voiceShortName, ct);
                for (var i = 0; i < sentences.Count; i++)
                {
                    var mp3 = await nextTask.ConfigureAwait(false);
                    if (ct.IsCancellationRequested) return;
                    if (mp3.Length == 0)
                    {
                        if (i == 0) onFallback?.Invoke();
                        else onCompleted?.Invoke();
                        return;
                    }

                    // 播放当前句的同时提前发起下一句合成
                    Task<byte[]>? prefetch = (i + 1 < sentences.Count)
                        ? SynthesizeAsync(sentences[i + 1], voiceShortName, ct)
                        : null;

                    var isLast = prefetch is null;
                    var doneTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    PlayMp3(mp3, myGen, ct, () => doneTcs.TrySetResult());
                    await doneTcs.Task.ConfigureAwait(false);
                    if (ct.IsCancellationRequested) return;

                    if (isLast)
                    {
                        onCompleted?.Invoke();
                        return;
                    }
                    nextTask = prefetch!;
                }
            }
            catch (OperationCanceledException)
            {
                // 主动打断，不回退
            }
            catch (Exception ex)
            {
                DesktopLog.Write($"[EdgeTTS] 在线合成失败，回退本机离线语音：{ex.Message}");
                bool stillCurrent;
                lock (Gate) stillCurrent = myGen == _generation;
                if (stillCurrent) onFallback?.Invoke();
            }
        });
    }

    public static void Pause()
    {
        lock (Gate)
        {
            // 合成尚未完成（_waveOut 为空但 _cts 在跑）时也要标记暂停，避免下载完后直接出声
            if (_waveOut is null)
            {
                if (_cts is not null) _isPaused = true;
                return;
            }
            if (_isPaused) return;
            _isPaused = true;
            try
            {
                _waveOut.Volume = 0f;
                _waveOut.Pause();
            }
            catch { }
        }
    }

    public static void Resume()
    {
        lock (Gate)
        {
            if (_waveOut is null || !_isPaused) return;
            _isPaused = false;
            try
            {
                _waveOut.Volume = _volume;
                _waveOut.Play();
            }
            catch { }
        }
    }

    public static void Stop()
    {
        lock (Gate)
        {
            _generation++;
            StopLocked();
        }
    }

    public static void SetVolume(int volume)
    {
        var v = Math.Clamp(volume, 0, 100) / 100f;
        lock (Gate)
        {
            _volume = v;
            if (_waveOut is not null && !_isPaused)
            {
                try { _waveOut.Volume = v; } catch { }
            }
        }
    }

    private static void StopLocked()
    {
        _isPaused = false;
        var cts = _cts;
        _cts = null;
        if (cts is not null)
        {
            try { cts.Cancel(); } catch { }
            try { cts.Dispose(); } catch { }
        }
        StopWaveLocked();
    }

    private static void StopWaveLocked()
    {
        var wo = _waveOut;
        _waveOut = null;
        if (wo is not null)
        {
            try { wo.Stop(); } catch { }
            try { wo.Dispose(); } catch { }
        }

        var reader = _mp3Reader;
        _mp3Reader = null;
        if (reader is not null)
        {
            try { reader.Dispose(); } catch { }
        }

        var ms = _mp3Stream;
        _mp3Stream = null;
        if (ms is not null)
        {
            try { ms.Dispose(); } catch { }
        }
    }

    private static void PlayMp3(byte[] mp3Bytes, int myGen, CancellationToken ct, Action? onCompleted)
    {
        if (ct.IsCancellationRequested) return;
        WaveOutEvent? waveOut = null;
        lock (Gate)
        {
            if (myGen != _generation || ct.IsCancellationRequested) return;
            StopWaveLocked();
            var ms = new MemoryStream(mp3Bytes, writable: false);
            var reader = new Mp3FileReader(ms);
            waveOut = new WaveOutEvent { DesiredLatency = 80 };
            waveOut.Volume = _isPaused ? 0f : _volume;
            waveOut.Init(reader);

            _mp3Stream = ms;
            _mp3Reader = reader;
            _waveOut = waveOut;

            waveOut.PlaybackStopped += (_, _) =>
            {
                bool completedNormally;
                lock (Gate)
                {
                    completedNormally = myGen == _generation && !_isPaused && !ct.IsCancellationRequested;
                    // 单句播放完只释放音频句柄，绝不能取消整段 _cts，否则第 2 句及以后会被截断！
                    if (ReferenceEquals(_waveOut, waveOut))
                        StopWaveLocked();
                }
                if (completedNormally) onCompleted?.Invoke();
            };

            if (!_isPaused)
                waveOut.Play();
        }
    }

    private static string InferXmlLang(string? voiceShortName)
    {
        if (string.IsNullOrWhiteSpace(voiceShortName)) return "zh-CN";
        var parts = voiceShortName.Split('-');
        return parts.Length >= 2 && parts[0].Length == 2 && parts[1].Length == 2
            ? $"{parts[0]}-{parts[1]}"
            : "zh-CN";
    }

    private static async Task<byte[]> SynthesizeAsync(string text, string voiceShortName, CancellationToken ct)
    {
        var connId = Guid.NewGuid().ToString("N");
        var gec = EdgeTtsDrm.GenerateSecMsGecV2();
        var url =
            $"wss://speech.platform.bing.com/consumer/speech/synthesize/readaloud/edge/v1" +
            $"?TrustedClientToken={EdgeTtsDrm.TrustedClientToken}&ConnectionId={connId}" +
            $"&Sec-MS-GEC={gec}&Sec-MS-GEC-Version={EdgeTtsDrm.SecMsGecVersion}";

        using var ws = new ClientWebSocket();
        ws.Options.SetRequestHeader("Origin", "chrome-extension://jdiccldimpdaibmpdkjnbmckianbfold");
        ws.Options.SetRequestHeader("Pragma", "no-cache");
        ws.Options.SetRequestHeader("Cache-Control", "no-cache");
        ws.Options.SetRequestHeader("User-Agent", EdgeTtsDrm.EdgeUserAgent);
        ws.Options.SetRequestHeader("Cookie", $"muid={EdgeTtsDrm.GenerateMuid()};");

        // 拆分握手超时（2.5s 快速回退）与接收超时（6s），避免断网或代理异常时干等 8 秒
        using (var connectCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            connectCts.CancelAfter(TimeSpan.FromMilliseconds(2500));
            await ws.ConnectAsync(new Uri(url), connectCts.Token).ConfigureAwait(false);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(6));

        var timestamp = DateTime.UtcNow.ToString("ddd MMM dd yyyy HH:mm:ss 'GMT+0000 (Coordinated Universal Time)'",
            System.Globalization.CultureInfo.InvariantCulture);

        var configMsg =
            $"X-Timestamp:{timestamp}\r\n" +
            "Content-Type:application/json; charset=utf-8\r\n" +
            "Path:speech.config\r\n\r\n" +
            "{\"context\":{\"synthesis\":{\"audio\":{\"metadataoptions\":{\"sentenceBoundaryEnabled\":\"false\",\"wordBoundaryEnabled\":\"false\"},\"outputFormat\":\"audio-24khz-48kbitrate-mono-mp3\"}}}}";
        await ws.SendAsync(Encoding.UTF8.GetBytes(configMsg), WebSocketMessageType.Text, true, timeoutCts.Token).ConfigureAwait(false);

        var requestId = Guid.NewGuid().ToString("N");
        var escaped = SecurityElement.Escape(text) ?? text;
        var xmlLang = InferXmlLang(voiceShortName);
        var ssml =
            $"<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='{xmlLang}'>" +
            $"<voice name='{voiceShortName}'><prosody pitch='+0Hz' rate='+0%' volume='+0%'>{escaped}</prosody></voice></speak>";
        var ssmlMsg =
            $"X-RequestId:{requestId}\r\n" +
            "Content-Type:application/ssml+xml\r\n" +
            $"X-Timestamp:{timestamp}Z\r\n" +
            "Path:ssml\r\n\r\n" +
            ssml;
        await ws.SendAsync(Encoding.UTF8.GetBytes(ssmlMsg), WebSocketMessageType.Text, true, timeoutCts.Token).ConfigureAwait(false);

        using var audioOut = new MemoryStream();
        var buffer = new byte[16 * 1024];
        while (ws.State == WebSocketState.Open)
        {
            using var frame = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await ws.ReceiveAsync(buffer, timeoutCts.Token).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                    return audioOut.ToArray();
                frame.Write(buffer, 0, result.Count);
            } while (!result.EndOfMessage);

            if (result.MessageType == WebSocketMessageType.Binary)
            {
                var raw = frame.ToArray();
                if (raw.Length > 2)
                {
                    var headerLen = (raw[0] << 8) | raw[1];
                    var dataOffset = 2 + headerLen;
                    if (dataOffset < raw.Length)
                        audioOut.Write(raw, dataOffset, raw.Length - dataOffset);
                }
            }
            else if (result.MessageType == WebSocketMessageType.Text)
            {
                var msg = Encoding.UTF8.GetString(frame.GetBuffer(), 0, (int)frame.Length);
                if (msg.Contains("Path:turn.end", StringComparison.Ordinal))
                    break;
            }
        }

        return audioOut.ToArray();
    }
}
