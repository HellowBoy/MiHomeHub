// Copyright (C) 2026 Feiyu
// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using NAudio.Wave;

namespace MiHomeHub.Services.Speech;

/// <summary>
/// 麦克风设备枚举、轻度自动增益（AGC）与诊断信息辅助：
/// 仅在明显偏小的语音帧（0.008 &lt;= RMS &lt; 0.08）上温和拉升（上限 4x、限幅 ±0.95），
/// 不放大底噪、不削顶爆音，同时方便本地与云端引擎共享一致的输入质量。
/// </summary>
public static class MicInputHelper
{
    public const int SystemDefaultDevice = -1;
    private const double AgcFloorRms = 0.008;
    private const double AgcTargetRms = 0.095;
    private const double AgcMaxGain = 4.0;
    private const double ClipLimit = 0.95;

    public static IReadOnlyList<(int DeviceNumber, string Name)> ListInputDevices()
    {
        var list = new List<(int, string)> { (SystemDefaultDevice, "跟随系统默认") };
        if (!OperatingSystem.IsWindows()) return list;
        try
        {
            var count = WaveInEvent.DeviceCount;
            for (var i = 0; i < count; i++)
            {
                var caps = WaveInEvent.GetCapabilities(i);
                var name = string.IsNullOrWhiteSpace(caps.ProductName) ? $"输入设备 #{i + 1}" : caps.ProductName.Trim();
                list.Add((i, name));
            }
        }
        catch
        {
            // 枚举失败保留「跟随系统默认」
        }
        return list;
    }

    public static int ClampDeviceNumber(int configured)
    {
        if (configured < 0 || !OperatingSystem.IsWindows()) return SystemDefaultDevice;
        try
        {
            return configured < WaveInEvent.DeviceCount ? configured : SystemDefaultDevice;
        }
        catch
        {
            return SystemDefaultDevice;
        }
    }

    public static string DescribeDevice(int deviceNumber)
    {
        if (!OperatingSystem.IsWindows()) return "默认输入设备";
        try
        {
            var idx = ClampDeviceNumber(deviceNumber);
            if (idx < 0)
            {
                return WaveInEvent.DeviceCount > 0
                    ? $"系统默认 ({WaveInEvent.GetCapabilities(0).ProductName.Trim()})"
                    : "系统默认 (无可用设备)";
            }
            return $"#{idx} {WaveInEvent.GetCapabilities(idx).ProductName.Trim()}";
        }
        catch
        {
            return deviceNumber < 0 ? "系统默认" : $"#{deviceNumber}";
        }
    }

    /// <summary>对浮点采样帧执行软 AGC 并返回 RMS（-1..1 域）。</summary>
    public static double ApplySoftAgc(float[] samples)
    {
        if (samples.Length == 0) return 0;
        double sum = 0;
        for (var i = 0; i < samples.Length; i++)
        {
            var s = samples[i];
            sum += s * s;
        }
        var rms = Math.Sqrt(sum / samples.Length);
        if (rms >= AgcFloorRms && rms < AgcTargetRms)
        {
            var gain = (float)Math.Min(AgcMaxGain, AgcTargetRms / rms);
            for (var i = 0; i < samples.Length; i++)
            {
                samples[i] = Math.Clamp(samples[i] * gain, -(float)ClipLimit, (float)ClipLimit);
            }
            return Math.Min(ClipLimit, rms * gain);
        }
        return rms;
    }

    /// <summary>对 16-bit LE PCM 字节缓冲区执行原地软 AGC 并返回 RMS（0..1 域）。</summary>
    public static double ApplySoftAgc(byte[] pcm16, int byteCount)
    {
        var sampleCount = byteCount / 2;
        if (sampleCount <= 0) return 0;

        double sum = 0;
        for (var i = 0; i < sampleCount; i++)
        {
            var s = (short)((pcm16[i * 2] & 0xFF) | (pcm16[i * 2 + 1] << 8));
            var norm = s / 32768.0;
            sum += norm * norm;
        }

        var rms = Math.Sqrt(sum / sampleCount);
        if (rms >= AgcFloorRms && rms < AgcTargetRms)
        {
            var gain = Math.Min(AgcMaxGain, AgcTargetRms / rms);
            var maxShort = (int)(short.MaxValue * ClipLimit);
            for (var i = 0; i < sampleCount; i++)
            {
                var s = (short)((pcm16[i * 2] & 0xFF) | (pcm16[i * 2 + 1] << 8));
                var boosted = Math.Clamp((int)Math.Round(s * gain), -maxShort, maxShort);
                pcm16[i * 2] = (byte)(boosted & 0xFF);
                pcm16[i * 2 + 1] = (byte)((boosted >> 8) & 0xFF);
            }
            return Math.Min(ClipLimit, rms * gain);
        }

        return rms;
    }
}
