// Copyright (C) 2026 Feiyu
// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Threading;

namespace MiHomeHub.Services.Speech;

/// <summary>
/// 零依赖本地语音播报（Windows SAPI.SpVoice COM，单 STA 线程 + 异步标志）：
/// - 所有 COM 创建与调用（Speak / Pause / Resume / Stop / SetVolume / WaitUntilDone）严格限制在同一个常驻 STA 线程；
/// - 彻底杜绝跨线程调用、已退出 STA 公寓指针失效与 UI 线程阻塞/崩溃；
/// - 使用 SVSFlagsAsync | SVSFPurgeBeforeSpeak 实现毫秒级打断、暂停续播与无缝重播；
/// - 朗读前自动清理常见 Markdown 标记，播报完成后回调通知调用方恢复倒计时。
/// </summary>
public static partial class LocalTtsPlayer
{
    private const int SvsFlagsAsync = 1;
    private const int SvsfPurgeBeforeSpeak = 2;
    private const int PollIntervalMs = 120;

    private enum CmdKind { Speak, Pause, Resume, Stop, SetVolume }
    private readonly record struct TtsCommand(CmdKind Kind, string Text, int Volume, int Generation, Action? OnCompleted, string? LocalTokenId);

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

    /// <summary>按句切分文本以便首句抢跑播放，并合并过短片段减少握手/调用次数。</summary>
    public static List<string> SplitForStreaming(string? cleanedText)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(cleanedText)) return result;

        var raw = new List<string>();
        var start = 0;
        for (var i = 0; i < cleanedText.Length; i++)
        {
            var ch = cleanedText[i];
            if (ch is '。' or '！' or '？' or '；' or '!' or '?' or ';' or '\n')
            {
                var part = cleanedText.Substring(start, i - start + 1).Trim();
                if (part.Length > 0) raw.Add(part);
                start = i + 1;
            }
        }
        if (start < cleanedText.Length)
        {
            var tail = cleanedText[start..].Trim();
            if (tail.Length > 0) raw.Add(tail);
        }

        // 合并过短片段（首句保持尽量快出声，后续短句并入前句减少请求数）
        foreach (var seg in raw)
        {
            if (result.Count > 0 && seg.Length < 6 && result[^1].Length + seg.Length <= 60)
                result[^1] += " " + seg;
            else
                result.Add(seg);
        }

        // 首句抢跑优化：若第一句超过 16 字且含逗号/冒号，切出前一小节（>=6 字）优先合成播放
        if (result.Count > 0 && result[0].Length > 16)
        {
            var first = result[0];
            for (var i = 5; i < Math.Min(first.Length - 4, 24); i++)
            {
                if (first[i] is '，' or ',' or '：' or ':')
                {
                    var head = first[..(i + 1)].Trim();
                    var tail = first[(i + 1)..].Trim();
                    if (head.Length >= 6 && tail.Length >= 4)
                    {
                        result[0] = head;
                        result.Insert(1, tail);
                    }
                    break;
                }
            }
        }
        return result;
    }

    /// <summary>暂停当前正在播报的语音（保留进度，可通过 <see cref="Resume"/> 续播）。</summary>
    public static void Pause()
    {
        if (!OperatingSystem.IsWindows()) return;
        lock (Gate)
        {
            if (_worker is null) return;
            Queue.Enqueue(new TtsCommand(CmdKind.Pause, "", 0, _generation, null, null));
            Monitor.Pulse(Gate);
        }
    }

    /// <summary>从上次暂停位置继续播报。</summary>
    public static void Resume()
    {
        if (!OperatingSystem.IsWindows()) return;
        lock (Gate)
        {
            if (_worker is null) return;
            Queue.Enqueue(new TtsCommand(CmdKind.Resume, "", 0, _generation, null, null));
            Monitor.Pulse(Gate);
        }
    }

    /// <summary>立即中断当前正在播报的语音并清空进度（非阻塞入队到 STA 线程）。</summary>
    public static void Stop()
    {
        if (!OperatingSystem.IsWindows()) return;
        lock (Gate)
        {
            var gen = ++_generation;
            if (_worker is null) return;
            Queue.Enqueue(new TtsCommand(CmdKind.Stop, "", 0, gen, null, null));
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
            Queue.Enqueue(new TtsCommand(CmdKind.SetVolume, "", clamped, _generation, null, null));
            Monitor.Pulse(Gate);
        }
    }

    /// <summary>
    /// 异步从头朗读文本；先中断上一段正在播报或暂停的内容。
    /// <paramref name="onCompleted"/> 会在本段自然播完（未被新语音或 Stop 打断）时在后台线程触发。
    /// </summary>
    public static void Speak(string? text, Action? onCompleted = null, string? localTokenId = null)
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
            Queue.Enqueue(new TtsCommand(CmdKind.Speak, clean, Math.Clamp(AppSettingsStore.AiFloatAutoSpeakVolume, 0, 100), gen, onCompleted, localTokenId));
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
        bool isPaused = false;
        int savedVolume = Math.Clamp(AppSettingsStore.AiFloatAutoSpeakVolume, 0, 100);
        string? appliedTokenId = null;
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
                        if (activeCompleted is not null && !isPaused)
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
                            case CmdKind.Pause:
                                if (!isPaused && activeCompleted is not null)
                                {
                                    // 先将音量置 0 立即消除 ~1s 已缓冲尾音，再 Pause 冻结朗读进度
                                    try { savedVolume = Math.Clamp((int)com.Volume, 0, 100); } catch { }
                                    com.Volume = 0;
                                    com.Pause();
                                    isPaused = true;
                                }
                                break;

                            case CmdKind.Resume:
                                if (isPaused)
                                {
                                    com.Volume = savedVolume;
                                    com.Resume();
                                    isPaused = false;
                                }
                                break;

                            case CmdKind.Stop:
                                activeGen = cmd.Generation;
                                activeCompleted = null;
                                if (isPaused)
                                {
                                    com.Volume = savedVolume;
                                    com.Resume();
                                    isPaused = false;
                                }
                                com.Speak("", SvsFlagsAsync | SvsfPurgeBeforeSpeak);
                                break;

                            case CmdKind.SetVolume:
                                savedVolume = cmd.Volume;
                                if (!isPaused)
                                    com.Volume = cmd.Volume;
                                break;

                            case CmdKind.Speak:
                                int latestGen;
                                lock (Gate) latestGen = _generation;
                                if (cmd.Generation != latestGen) break;

                                if (isPaused)
                                {
                                    com.Resume();
                                    isPaused = false;
                                }
                                savedVolume = cmd.Volume;
                                activeGen = cmd.Generation;
                                activeCompleted = cmd.OnCompleted;
                                TryApplyLocalVoice(com, cmd.LocalTokenId, ref appliedTokenId);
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
                            isPaused = false;
                            cb?.Invoke();
                        }
                    }
                }

                if (activeCompleted is not null && !isPaused)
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

    private static void TryApplyLocalVoice(dynamic com, string? targetTokenId, ref string? appliedTokenId)
    {
        var desired = string.IsNullOrWhiteSpace(targetTokenId) ? null : targetTokenId.Trim();
        if (string.Equals(desired, appliedTokenId, StringComparison.OrdinalIgnoreCase)) return;
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            if (desired is null)
            {
                com.Voice = null;
                appliedTokenId = null;
                return;
            }
            var catType = Type.GetTypeFromProgID("SAPI.SpObjectTokenCategory");
            if (catType is null) return;
            var regPath = desired.Contains("Speech_OneCore", StringComparison.OrdinalIgnoreCase)
                ? @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech_OneCore\Voices"
                : @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech\Voices";
            dynamic cat = Activator.CreateInstance(catType)!;
            cat.SetId(regPath, false);
            dynamic tokens = cat.EnumerateTokens();
            int count = (int)tokens.Count;
            for (var i = 0; i < count; i++)
            {
                dynamic tok = tokens.Item(i);
                var id = (string)tok.Id;
                if (string.Equals(id, desired, StringComparison.OrdinalIgnoreCase))
                {
                    com.Voice = tok;
                    appliedTokenId = desired;
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            DesktopLog.Write($"[TTS] 切换离线音色失败，回退系统默认音色：{ex.Message}");
            try
            {
                com.Voice = null;
                appliedTokenId = null;
            }
            catch { }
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
