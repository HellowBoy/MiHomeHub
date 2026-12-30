// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Text.RegularExpressions;
using System.Threading;

namespace MiHomeHub.Services.Speech;

/// <summary>
/// 零依赖本地语音播报（Windows SAPI.SpVoice COM）：
/// - 不新增 NuGet 包、不增加安装包体积；
/// - 异步后台线程播放，新回复 / 关闭气泡 / 关闭开关均可即时打断；
/// - 朗读前自动清理常见 Markdown 标记，播报完成后回调通知调用方恢复倒计时。
/// </summary>
public static partial class LocalTtsPlayer
{
    private const int SvsfDefault = 0;
    private const int SvsfPurgeBeforeSpeak = 2;

    private static readonly object Gate = new();
    private static object? _voice;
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

    /// <summary>立即中断当前正在播报的语音。</summary>
    public static void Stop()
    {
        object? voice;
        lock (Gate)
        {
            _generation++;
            voice = _voice;
        }
        if (voice is null || !OperatingSystem.IsWindows()) return;
        try
        {
            dynamic com = voice;
            com.Speak("", SvsfPurgeBeforeSpeak);
        }
        catch
        {
            // 已释放或系统语音服务异常时静默忽略
        }
    }

    /// <summary>实时更新已创建语音实例的音量（0～100）。</summary>
    public static void SetVolume(int volume)
    {
        var clamped = Math.Clamp(volume, 0, 100);
        object? voice;
        lock (Gate) voice = _voice;
        if (voice is null || !OperatingSystem.IsWindows()) return;
        try
        {
            dynamic com = voice;
            com.Volume = clamped;
        }
        catch
        {
            // 忽略 COM 实例异常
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

        int myGen;
        lock (Gate)
        {
            myGen = ++_generation;
            if (_voice is not null)
            {
                try
                {
                    dynamic existing = _voice;
                    existing.Speak("", SvsfPurgeBeforeSpeak);
                }
                catch { }
            }
        }

        var thread = new Thread(() =>
        {
            try
            {
                object? voice;
                lock (Gate)
                {
                    if (myGen != _generation) return;
                    if (_voice is null)
                    {
                        var progType = Type.GetTypeFromProgID("SAPI.SpVoice");
                        if (progType is null)
                        {
                            onCompleted?.Invoke();
                            return;
                        }
                        _voice = Activator.CreateInstance(progType);
                    }
                    voice = _voice;
                }
                if (voice is null)
                {
                    onCompleted?.Invoke();
                    return;
                }

                dynamic com = voice;
                com.Volume = Math.Clamp(AppSettingsStore.AiFloatAutoSpeakVolume, 0, 100);
                com.Speak(clean, SvsfDefault);
            }
            catch (Exception ex)
            {
                DesktopLog.Write($"[TTS] 本地播报失败：{ex.Message}");
            }
            finally
            {
                bool completedNormally;
                lock (Gate) completedNormally = myGen == _generation;
                if (completedNormally) onCompleted?.Invoke();
            }
        })
        {
            IsBackground = true,
            Name = "MiHomeHub-LocalTts",
        };

        if (OperatingSystem.IsWindows())
            thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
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
