// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using NAudio.Wave;
using SherpaOnnx;

namespace MiHomeHub.Services.Speech;

/// <summary>
/// 本地离线 Sherpa-ONNX 语音识别会话：
/// - Paraformer 流式：边说边出字（实时推送 <see cref="PartialText"/>）；
/// - SenseVoice 高精度：收音期间缓冲 PCM，松手后 CPU 极速一次性解码。
/// 识别器按引擎缓存复用，首次加载后后续按住说话几乎零延迟。
/// </summary>
public sealed class SherpaOnnxSpeechSession : ISpeechSession
{
    private const int SampleRate = 16000;
    private static int _active;

    private static readonly object CacheLock = new();
    private static readonly object OfflineDecodeLock = new();
    private static OnlineRecognizer? _cachedOnline;
    private static string _cachedOnlineDir = "";
    private static OfflineRecognizer? _cachedOffline;
    private static string _cachedOfflineDir = "";

    private readonly SpeechConfig _config;
    private readonly LocalAsrModelSpec _spec;
    private WaveInEvent? _mic;
    private Channel<float[]>? _audio;
    private Task? _worker;
    private readonly List<float> _offlineSamples = new();
    private readonly object _offlineLock = new();
    private readonly object _onlineStreamLock = new();
    private CancellationTokenSource? _offlinePreviewCts;
    private Task? _offlinePreviewTask;
    private OnlineStream? _onlineStream;
    private string _lastPartial = "";
    private bool _stopping;
    private bool _aborted;
    private bool _disposed;
    private int _completionRaised;

    public event Action<string>? PartialText;
    public event Action<string?>? Completed;
    public event Action<string>? Failed;
    public event Action<float>? Level;

    public bool IsRunning { get; private set; }

    public SherpaOnnxSpeechSession(SpeechConfig config)
    {
        _config = config;
        _spec = LocalAsrModelManager.Find(config.Engine)
                ?? throw new SpeechException($"未知的本地语音引擎：{config.Engine}");
    }

    public static void ReleaseCachedRecognizer(string engineKey)
    {
        var spec = LocalAsrModelManager.Find(engineKey);
        if (spec is null) return;
        lock (CacheLock)
        {
            if (spec.IsStreaming)
            {
                _cachedOnline?.Dispose();
                _cachedOnline = null;
                _cachedOnlineDir = "";
            }
            else
            {
                _cachedOffline?.Dispose();
                _cachedOffline = null;
                _cachedOfflineDir = "";
            }
        }
    }

    public async Task StartAsync()
    {
        if (IsRunning) return;
        if (!OperatingSystem.IsWindows())
            throw new SpeechException("当前平台暂不支持 NAudio 麦克风采集");
        if (!LocalAsrModelManager.IsInstalled(_spec.EngineKey))
            throw new SpeechException("本地语音模型尚未下载，请先到 设置 → AI → 语音识别 中一键下载");
        if (Interlocked.CompareExchange(ref _active, 1, 0) != 0)
            throw new SpeechException("麦克风正在被另一处使用，先结束上一段");

        IsRunning = true;
        _stopping = false;
        _aborted = false;
        _lastPartial = "";

        try
        {
            var modelDir = LocalAsrModelManager.GetModelDir(_spec);
            if (_spec.IsStreaming)
            {
                _audio = Channel.CreateUnbounded<float[]>(new UnboundedChannelOptions { SingleReader = true });
                // 先开麦预缓冲，再加载 ONNX 模型：首次冷启动也不丢开头几个字
                await Task.Run(StartMicrophone).ConfigureAwait(false);
                var recognizer = await Task.Run(() => EnsureOnlineRecognizer(modelDir)).ConfigureAwait(false);
                _onlineStream = recognizer.CreateStream();
                _worker = Task.Run(() => StreamingDecodeLoopAsync(recognizer, _onlineStream));
            }
            else
            {
                lock (_offlineLock) _offlineSamples.Clear();
                // 先开麦预缓冲，再加载 ONNX 模型：首次冷启动也不丢开头几个字
                await Task.Run(StartMicrophone).ConfigureAwait(false);
                await Task.Run(() => EnsureOfflineRecognizer(modelDir)).ConfigureAwait(false);
                _offlinePreviewCts = new CancellationTokenSource();
                _offlinePreviewTask = Task.Run(() => OfflinePreviewLoopAsync(modelDir, _offlinePreviewCts.Token));
            }
        }
        catch (Exception ex)
        {
            Release();
            throw ex is SpeechException ? ex : new SpeechException($"本地语音识别启动失败：{ex.Message}");
        }
    }

    public async Task StopAsync()
    {
        if (!IsRunning || _stopping) return;
        _stopping = true;

        await Task.Run(StopMicrophone).ConfigureAwait(false);

        try
        {
            if (_spec.IsStreaming)
            {
                _audio?.Writer.TryComplete();
                if (_worker is not null) await _worker.ConfigureAwait(false);
                var text = _lastPartial.Trim();
                // 麦克风已停止且流式工作线程已退出，先释放 _active 再触发 Completed，防止连续按住误报占麦
                Release();
                Complete(text);
            }
            else
            {
                StopOfflinePreview();
                float[] samples;
                lock (_offlineLock)
                {
                    samples = _offlineSamples.ToArray();
                    _offlineSamples.Clear();
                }

                if (samples.Length < SampleRate / 10)
                {
                    Release();
                    Complete(null);
                    return;
                }

                var modelDir = LocalAsrModelManager.GetModelDir(_spec);
                var text = await Task.Run(() => DecodeOffline(modelDir, samples)).ConfigureAwait(false);
                Release();
                Complete(text);
            }
        }
        catch (Exception ex)
        {
            if (!_aborted) Failed?.Invoke($"本地识别失败：{ex.Message}");
            Complete(null);
        }
        finally
        {
            Release();
        }
    }

    public void Abort()
    {
        if (_disposed) return;
        _aborted = true;
        _audio?.Writer.TryComplete();
        Release();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        Abort();
    }

    private static OnlineRecognizer EnsureOnlineRecognizer(string modelDir)
    {
        lock (CacheLock)
        {
            if (_cachedOnline is not null && string.Equals(_cachedOnlineDir, modelDir, StringComparison.OrdinalIgnoreCase))
                return _cachedOnline;

            _cachedOnline?.Dispose();
            var config = new OnlineRecognizerConfig();
            config.FeatConfig.SampleRate = SampleRate;
            config.FeatConfig.FeatureDim = 80;
            config.ModelConfig.Paraformer.Encoder = Path.Combine(modelDir, "encoder.int8.onnx");
            config.ModelConfig.Paraformer.Decoder = Path.Combine(modelDir, "decoder.int8.onnx");
            config.ModelConfig.Tokens = Path.Combine(modelDir, "tokens.txt");
            config.ModelConfig.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 2, 8);
            config.ModelConfig.Provider = "cpu";
            config.ModelConfig.Debug = 0;
            config.DecodingMethod = "greedy_search";
            config.EnableEndpoint = 0;

            _cachedOnline = new OnlineRecognizer(config);
            _cachedOnlineDir = modelDir;
            return _cachedOnline;
        }
    }

    private static OfflineRecognizer EnsureOfflineRecognizer(string modelDir)
    {
        lock (CacheLock)
        {
            if (_cachedOffline is not null && string.Equals(_cachedOfflineDir, modelDir, StringComparison.OrdinalIgnoreCase))
                return _cachedOffline;

            _cachedOffline?.Dispose();
            var config = new OfflineRecognizerConfig();
            config.FeatConfig.SampleRate = SampleRate;
            config.FeatConfig.FeatureDim = 80;
            config.ModelConfig.SenseVoice.Model = Path.Combine(modelDir, "model.int8.onnx");
            config.ModelConfig.SenseVoice.Language = "zh";
            config.ModelConfig.SenseVoice.UseInverseTextNormalization = 1;
            config.ModelConfig.Tokens = Path.Combine(modelDir, "tokens.txt");
            config.ModelConfig.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 2, 8);
            config.ModelConfig.Provider = "cpu";
            config.ModelConfig.Debug = 0;
            config.DecodingMethod = "greedy_search";

            _cachedOffline = new OfflineRecognizer(config);
            _cachedOfflineDir = modelDir;
            return _cachedOffline;
        }
    }

    private static string DecodeOffline(string modelDir, float[] samples)
    {
        lock (OfflineDecodeLock)
        {
            var recognizer = EnsureOfflineRecognizer(modelDir);
            using var stream = recognizer.CreateStream();
            stream.AcceptWaveform(SampleRate, samples);
            recognizer.Decode(stream);
            return (stream.Result?.Text ?? "").Trim();
        }
    }

    private static string? TryDecodeOfflinePreview(string modelDir, float[] samples)
    {
        if (!Monitor.TryEnter(OfflineDecodeLock)) return null;
        try
        {
            var recognizer = EnsureOfflineRecognizer(modelDir);
            using var stream = recognizer.CreateStream();
            stream.AcceptWaveform(SampleRate, samples);
            recognizer.Decode(stream);
            return (stream.Result?.Text ?? "").Trim();
        }
        finally
        {
            Monitor.Exit(OfflineDecodeLock);
        }
    }

    private async Task OfflinePreviewLoopAsync(string modelDir, CancellationToken ct)
    {
        // 首字快出：第一拍仅等 350ms，出字后再降频到 700ms（超过 8 秒停止预览，避免长句反复重解拖慢松手出字）
        const int maxPreviewSamples = SampleRate * 8;
        var lastCount = 0;
        var hasPreviewText = false;
        while (!ct.IsCancellationRequested && !_stopping && !_aborted && !_disposed)
        {
            try
            {
                await Task.Delay(hasPreviewText ? 700 : 350, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            float[] snapshot;
            lock (_offlineLock)
            {
                if (_offlineSamples.Count > maxPreviewSamples)
                    break;
                // 至少有 0.3s 音频且有新数据才解码
                if (_offlineSamples.Count < SampleRate * 30 / 100 || _offlineSamples.Count == lastCount)
                    continue;
                // 新增片段几乎全静音时跳过重解，减少 CPU 占用与松手锁竞争
                double energy = 0;
                var delta = _offlineSamples.Count - lastCount;
                for (var i = lastCount; i < _offlineSamples.Count; i++)
                {
                    var s = _offlineSamples[i];
                    energy += s * s;
                }
                var rms = Math.Sqrt(energy / Math.Max(1, delta));
                if (hasPreviewText && rms < 0.006)
                {
                    lastCount = _offlineSamples.Count;
                    continue;
                }
                lastCount = _offlineSamples.Count;
                snapshot = _offlineSamples.ToArray();
            }

            if (ct.IsCancellationRequested || _stopping || _aborted || _disposed) break;
            try
            {
                var text = TryDecodeOfflinePreview(modelDir, snapshot);
                if (text is null) continue;
                if (!ct.IsCancellationRequested && !_stopping && !_aborted && !_disposed
                    && text.Length > 0 && !string.Equals(text, _lastPartial, StringComparison.Ordinal))
                {
                    hasPreviewText = true;
                    _lastPartial = text;
                    PartialText?.Invoke(text);
                }
            }
            catch
            {
                // 预览解码失败不中断录音，等松手后正式解码
            }
        }
    }

    private void StopOfflinePreview()
    {
        var cts = _offlinePreviewCts;
        _offlinePreviewCts = null;
        if (cts is not null)
        {
            try { cts.Cancel(); } catch { }
            try { cts.Dispose(); } catch { }
        }
        _offlinePreviewTask = null;
    }

    private async Task StreamingDecodeLoopAsync(OnlineRecognizer recognizer, OnlineStream stream)
    {
        if (_audio is null) return;
        try
        {
            await foreach (var chunk in _audio.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                if (_aborted) return;
                string text;
                lock (_onlineStreamLock)
                {
                    if (_aborted || !ReferenceEquals(_onlineStream, stream)) return;
                    stream.AcceptWaveform(SampleRate, chunk);
                    while (recognizer.IsReady(stream))
                        recognizer.Decode(stream);
                    text = recognizer.GetResult(stream).Text?.Trim() ?? "";
                }

                if (text.Length > 0 && !string.Equals(text, _lastPartial, StringComparison.Ordinal))
                {
                    _lastPartial = text;
                    PartialText?.Invoke(text);
                }
            }

            if (_aborted) return;
            string finalText;
            lock (_onlineStreamLock)
            {
                if (_aborted || !ReferenceEquals(_onlineStream, stream)) return;
                stream.InputFinished();
                while (recognizer.IsReady(stream))
                    recognizer.Decode(stream);
                finalText = recognizer.GetResult(stream).Text?.Trim() ?? "";
            }

            if (finalText.Length > 0)
            {
                _lastPartial = finalText;
                PartialText?.Invoke(finalText);
            }
        }
        catch (Exception ex)
        {
            if (!_aborted) Failed?.Invoke($"本地流式识别异常：{ex.Message}");
        }
    }

    private void StartMicrophone()
    {
        try
        {
            _mic = new WaveInEvent
            {
                WaveFormat = new WaveFormat(SampleRate, 16, 1),
                BufferMilliseconds = 50,
                NumberOfBuffers = 6,
            };
            _mic.DataAvailable += OnMicData;
            _mic.StartRecording();
        }
        catch (Exception ex)
        {
            StopMicrophone();
            throw new SpeechException($"打不开麦克风：{ex.Message}");
        }
    }

    private void StopMicrophone()
    {
        var mic = _mic;
        _mic = null;
        if (mic is null) return;
        mic.DataAvailable -= OnMicData;
        try { mic.StopRecording(); } catch { }
        try { mic.Dispose(); } catch { }
    }

    private void OnMicData(object? sender, WaveInEventArgs e)
    {
        if (e.BytesRecorded <= 1 || _aborted) return;
        var count = e.BytesRecorded / 2;
        var samples = new float[count];
        double sum = 0;
        for (var i = 0; i < count; i++)
        {
            var s = (short)((e.Buffer[i * 2] & 0xFF) | (e.Buffer[i * 2 + 1] << 8));
            var f = s / 32768f;
            samples[i] = f;
            sum += f * f;
        }

        var rms = Math.Sqrt(sum / Math.Max(1, count));
        Level?.Invoke((float)Math.Clamp(rms * 3.5, 0, 1));

        if (_spec.IsStreaming)
        {
            _audio?.Writer.TryWrite(samples);
        }
        else
        {
            lock (_offlineLock) _offlineSamples.AddRange(samples);
        }
    }

    private void Complete(string? text)
    {
        if (_aborted) return;
        if (Interlocked.Exchange(ref _completionRaised, 1) != 0) return;
        Completed?.Invoke(string.IsNullOrWhiteSpace(text) ? null : text);
    }

    private void Release()
    {
        IsRunning = false;
        StopOfflinePreview();
        lock (_onlineStreamLock)
        {
            var stream = _onlineStream;
            _onlineStream = null;
            if (stream is not null)
            {
                try { stream.Dispose(); } catch { }
            }
        }

        var mic = _mic;
        _mic = null;
        if (mic is not null)
        {
            mic.DataAvailable -= OnMicData;
            _ = Task.Run(() =>
            {
                try { mic.StopRecording(); } catch { }
                try { mic.Dispose(); } catch { }
                finally { Interlocked.Exchange(ref _active, 0); }
            });
        }
        else
        {
            Interlocked.Exchange(ref _active, 0);
        }
    }
}
