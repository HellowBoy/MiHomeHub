// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NAudio.Wave;
using SherpaOnnx;

namespace MiHomeHub.Services.Speech;

/// <summary>
/// Kokoro-82M 多音色离线 TTS 播放器（复用项目已有 sherpa-onnx + NAudio）：
/// - Apache-2.0 可商用权重，完全离线推理，无外网依赖；
/// - 支援 8 个中文 + 2 个英文预设音色（speaker id 映射）；
/// - 支持毫秒级 Pause（含合成期间静音）、Resume、Stop 与实时音量调节。
/// </summary>
public static class KokoroTtsPlayer
{
    private static readonly object ModelGate = new();
    private static OfflineTts? _tts;

    private static readonly object PlayGate = new();
    private static CancellationTokenSource? _cts;
    private static WaveOutEvent? _waveOut;
    private static MemoryStream? _pcmStream;
    private static RawSourceWaveStream? _waveReader;
    private static int _generation;
    private static bool _isPaused;
    private static float _volume = 1f;

    public static void ReleaseCachedModel()
    {
        lock (ModelGate)
        {
            _tts?.Dispose();
            _tts = null;
        }
    }

    /// <summary>后台静默预热 Kokoro 模型，消除首次播报 1～3 秒加载延迟。</summary>
    public static void WarmUpAsync()
    {
        if (!OperatingSystem.IsWindows() || !LocalTtsModelManager.IsKokoroInstalled()) return;
        _ = Task.Run(() =>
        {
            try { _ = EnsureModel(); }
            catch (Exception ex) { DesktopLog.Write($"[KokoroTTS] 预热失败：{ex.Message}"); }
        });
    }

    public static void Speak(
        string text,
        int speakerId,
        Action? onCompleted,
        Action? onFallback)
    {
        var clean = LocalTtsPlayer.CleanForSpeech(text);
        if (clean.Length == 0 || !OperatingSystem.IsWindows())
        {
            onCompleted?.Invoke();
            return;
        }

        if (!LocalTtsModelManager.IsKokoroInstalled())
        {
            onFallback?.Invoke();
            return;
        }

        int myGen;
        CancellationTokenSource cts;
        CancellationToken ct;
        lock (PlayGate)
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
                var tts = EnsureModel();
                if (ct.IsCancellationRequested) return;

            // 按句流水线推理与播放：第 1 句生成完立即出声，同时在播放期间预合成下一句，彻底消除句间等待
            var nextGenTask = Task.Run(() =>
            {
                if (ct.IsCancellationRequested) return (Samples: (float[]?)null, Rate: 0);
                var a = tts.Generate(sentences[0], 1.0f, speakerId);
                return (Samples: a.Samples, Rate: a.SampleRate);
            }, ct);

            for (var i = 0; i < sentences.Count; i++)
            {
                var (samples, rate) = await nextGenTask.ConfigureAwait(false);
                if (ct.IsCancellationRequested) return;
                if (samples is null || samples.Length == 0 || rate <= 0)
                {
                    if (i == 0) onFallback?.Invoke();
                    else onCompleted?.Invoke();
                    return;
                }

                // 播放当前句期间提前合成下一句（串行复用单一 OfflineTts，不争抢 CPU）
                Task<(float[]? Samples, int Rate)>? prefetch = (i + 1 < sentences.Count)
                    ? Task.Run(() =>
                    {
                        if (ct.IsCancellationRequested) return (Samples: (float[]?)null, Rate: 0);
                        var nextText = sentences[i + 1];
                        var a = tts.Generate(nextText, 1.0f, speakerId);
                        return (Samples: a.Samples, Rate: a.SampleRate);
                    }, ct)
                    : null;

                var doneTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                PlayFloatPcm(samples, rate, myGen, ct, () => doneTcs.TrySetResult());
                await doneTcs.Task.ConfigureAwait(false);
                if (ct.IsCancellationRequested) return;

                if (prefetch is null)
                {
                    onCompleted?.Invoke();
                    return;
                }
                nextGenTask = prefetch;
            }
            }
            catch (OperationCanceledException)
            {
                // 主动打断，不回退
            }
            catch (Exception ex)
            {
                DesktopLog.Write($"[KokoroTTS] 离线合成失败，回退系统默认语音：{ex.Message}");
                bool stillCurrent;
                lock (PlayGate) stillCurrent = myGen == _generation;
                if (stillCurrent) onFallback?.Invoke();
            }
        });
    }

    public static void Pause()
    {
        lock (PlayGate)
        {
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
        lock (PlayGate)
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
        lock (PlayGate)
        {
            _generation++;
            StopLocked();
        }
    }

    public static void SetVolume(int volume)
    {
        var v = Math.Clamp(volume, 0, 100) / 100f;
        lock (PlayGate)
        {
            _volume = v;
            if (_waveOut is not null && !_isPaused)
            {
                try { _waveOut.Volume = v; } catch { }
            }
        }
    }

    private static OfflineTts EnsureModel()
    {
        lock (ModelGate)
        {
            if (_tts is not null) return _tts;
            var dir = LocalTtsModelManager.KokoroDir;
            var lexicons = new List<string>(2);
            var enLex = Path.Combine(dir, "lexicon-us-en.txt");
            var zhLex = Path.Combine(dir, "lexicon-zh.txt");
            if (File.Exists(enLex)) lexicons.Add(enLex);
            if (File.Exists(zhLex)) lexicons.Add(zhLex);
            var espeakDir = Path.Combine(dir, "espeak-ng-data");

            var cfg = new OfflineTtsConfig();
            cfg.Model.Kokoro.Model = Path.Combine(dir, "model.int8.onnx");
            cfg.Model.Kokoro.Voices = Path.Combine(dir, "voices.bin");
            cfg.Model.Kokoro.Tokens = Path.Combine(dir, "tokens.txt");
            cfg.Model.Kokoro.DataDir = Directory.Exists(espeakDir) ? espeakDir : "";
            cfg.Model.Kokoro.Lexicon = string.Join(",", lexicons);
            cfg.Model.NumThreads = Math.Clamp(Environment.ProcessorCount - 1, 2, 8);
            cfg.Model.Provider = "cpu";
            cfg.Model.Debug = 0;
            cfg.MaxNumSentences = 1;

            _tts = new OfflineTts(cfg);
            return _tts;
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

        var reader = _waveReader;
        _waveReader = null;
        if (reader is not null)
        {
            try { reader.Dispose(); } catch { }
        }

        var ms = _pcmStream;
        _pcmStream = null;
        if (ms is not null)
        {
            try { ms.Dispose(); } catch { }
        }
    }

    private static void PlayFloatPcm(float[] samples, int sampleRate, int myGen, CancellationToken ct, Action? onCompleted)
    {
        if (ct.IsCancellationRequested) return;
        var bytes = MemoryMarshal.AsBytes(samples.AsSpan()).ToArray();
        lock (PlayGate)
        {
            if (myGen != _generation || ct.IsCancellationRequested) return;
            StopWaveLocked();
            var ms = new MemoryStream(bytes, writable: false);
            var format = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);
            var reader = new RawSourceWaveStream(ms, format);
            var waveOut = new WaveOutEvent { DesiredLatency = 80 };
            waveOut.Volume = _isPaused ? 0f : _volume;
            waveOut.Init(reader);

            _pcmStream = ms;
            _waveReader = reader;
            _waveOut = waveOut;

            waveOut.PlaybackStopped += (_, _) =>
            {
                bool completedNormally;
                lock (PlayGate)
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
}
