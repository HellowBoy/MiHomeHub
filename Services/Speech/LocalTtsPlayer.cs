// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;

namespace MiHomeHub.Services.Speech;

/// <summary>
/// 零依赖本地语音播报（Windows SAPI.SpVoice COM，单 STA 线程 + 异步标志）：
/// - 所有 COM 创建与调用（Speak / Stop / SetVolume / WaitUntilDone）严格限制在同一个常驻 STA 线程；
/// - 彻底杜绝跨线程调用、已退出 STA 公寓指针失效与 UI 线程阻塞/崩溃；
/// - 使用 SVSFlagsAsync | SVSFPurgeBeforeSpeak 实现毫秒级打断与无缝重播；
/// - 朗读前自动清理常见 Markdown 标记，播报完成后回调通知调用方恢复倒计时。
/// </summary>
public static partial class LocalTtsPlayer
{
    private const int SvsFlagsAsync = 1;
    private const int SvsfPurgeBeforeSpeak = 2;
    private const int PollIntervalMs = 120;

    private enum CmdKind { Speak, Stop, SetVolume }
    private readonly record struct TtsCommand(CmdKind Kind, string Text, int Volume, int Generation, Action? OnCompleted);

    private static readonly object Gate = new();
    private static readonly Queue<TtsCommand> Queue = new();
    private static Thread? _worker;
    private static int _generation;

    /// <summary>清洗 Markdown、多余空白与链接标记，返回适合朗读的纯文本。</summary>
    public static string CleanForSpeech(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var s = CodeBlockRegex().Replace(text, " ");
        s = InlineCodeRegex().Replace(s, "$1");
        s = MarkdownLinkRegex().Replace(s, "$1");
        s = MarkdownSymbolRegex().Replace(s, "");
        s = MultiSpaceRegex().Replace(s, " ").Trim();
        return s;
    }

    /// <summary>立即中断当前正在播报的语音（非阻塞入队到 STA 线程）。</summary>
    public static void Stop()
    {
        if (!OperatingSystem.IsWindows()) return;
        lock (Gate)
        {
            var gen = ++_generation;
            // 未启动过工作线程时直接返回，避免为一次 Stop 白起线程
            if (_worker is null) return;
            Queue.Enqueue(new TtsCommand(CmdKind.Stop, "", 0, gen, null));
            Monitor.Pulse(Gate);
        }
    }

    /// <summary>实时更新音量（0～100，非阻塞入队到 STA 线程）。</summary>
    public static void SetVolume(int volume)
    {
        if (!OperatingSystem.IsWindows()) return;
        var clamped = Math.Clamp(volume, 0, 100);
        lock (Gate)
        {
            if (_worker is null) return;
            Queue.Enqueue(new TtsCommand(CmdKind.SetVolume, "", clamped, _generation, null));
            Monitor.Pulse(Gate);
        }
    }

    /// <summary>
    /// 异步朗读文本；先中断上一段正在播报的内容。
    /// <paramref name="onCompleted"/> 会在本段自然播完（未被新语音或 Stop 打断）时在后台线程触发。
    /// </summary>
    public static void Speak(string? text, Action? onCompleted = null)
    {
        var clean = CleanForSpeech(text);
        if (clean.Length == 0 || !OperatingSystem.IsWindows())
        {
            onCompleted?.Invoke();
            return;
        }

        lock (Gate)
        {
            var gen = ++_generation;
            EnsureWorkerLocked();
            Queue.Enqueue(new TtsCommand(CmdKind.Speak, clean, Math.Clamp(AppSettingsStore.AiFloatAutoSpeakVolume, 0, 100), gen, onCompleted));
            Monitor.Pulse(Gate);
        }
    }

    private static void EnsureWorkerLocked()
    {
        if (_worker is { IsAlive: true }) return;
        _worker = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "MiHomeHub-LocalTts",
        };
        if (OperatingSystem.IsWindows())
            _worker.SetApartmentState(ApartmentState.STA);
        _worker.Start();
    }

    private static void WorkerLoop()
    {
        object? voice = null;
        int activeGen = 0;
        Action? activeCompleted = null;

        try
        {
            var progType = Type.GetTypeFromProgID("SAPI.SpVoice");
            if (progType is null) return;
            voice = Activator.CreateInstance(progType);
            if (voice is null) return;

            while (true)
            {
                TtsCommand? next = null;
                lock (Gate)
                {
                    if (Queue.Count == 0)
                    {
                        if (activeCompleted is not null)
                            Monitor.Wait(Gate, PollIntervalMs);
                        else
                            Monitor.Wait(Gate);
                    }
                    if (Queue.Count > 0)
                        next = Queue.Dequeue();
                }

                if (next is { } cmd)
                {
                    try
                    {
                        dynamic com = voice;
                        switch (cmd.Kind)
                        {
                            case CmdKind.Stop:
                                activeGen = cmd.Generation;
                                activeCompleted = null;
                                com.Speak("", SvsFlagsAsync | SvsfPurgeBeforeSpeak);
                                break;

                            case CmdKind.SetVolume:
                                com.Volume = cmd.Volume;
                                break;

                            case CmdKind.Speak:
                                // 队列里若已积压了更新的 Speak/Stop，直接跳过过期指令
                                int latestGen;
                                lock (Gate) latestGen = _generation;
                                if (cmd.Generation != latestGen) break;

                                activeGen = cmd.Generation;
                                activeCompleted = cmd.OnCompleted;
                                com.Volume = cmd.Volume;
                                com.Speak(cmd.Text, SvsFlagsAsync | SvsfPurgeBeforeSpeak);
                                break;
                        }
                    }
                    catch (Exception ex)
                    {
                        DesktopLog.Write($"[TTS] 指令执行失败 ({cmd.Kind})：{ex.Message}");
                        if (cmd.Kind == CmdKind.Speak)
                        {
                            var cb = activeCompleted;
                            activeCompleted = null;
                            cb?.Invoke();
                        }
                    }
                }

                if (activeCompleted is not null)
                {
                    bool done = false;
                    try
                    {
                        dynamic com = voice;
                        done = (bool)com.WaitUntilDone(0);
                    }
                    catch
                    {
                        done = true;
                    }

                    if (done)
                    {
                        var cb = activeCompleted;
                        var completedGen = activeGen;
                        activeCompleted = null;
                        int latestGen;
                        lock (Gate) latestGen = _generation;
                        if (completedGen == latestGen)
                            cb?.Invoke();
                    }
                }
            }
        }
        catch (Exception ex)
        {
            DesktopLog.Write($"[TTS] STA 工作线程异常退出：{ex.Message}");
            activeCompleted?.Invoke();
        }
        finally
        {
            lock (Gate)
            {
                _worker = null;
                while (Queue.Count > 0)
                {
                    var dropped = Queue.Dequeue();
                    if (dropped.Kind == CmdKind.Speak)
                        dropped.OnCompleted?.Invoke();
                }
            }
        }
    }

    [GeneratedRegex(@"```[\s\S]*?```")]
    private static partial Regex CodeBlockRegex();

    [GeneratedRegex(@"`([^`]+)`")]
    private static partial Regex InlineCodeRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\([^\)]+\)")]
    private static partial Regex MarkdownLinkRegex();

    [GeneratedRegex(@"[*_~#>|]+")]
    private static partial Regex MarkdownSymbolRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiSpaceRegex();
}
