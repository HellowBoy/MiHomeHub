// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeHub.Services.Speech;

public sealed record LocalAsrModelSpec(
    string EngineKey,
    string FolderName,
    string DisplayName,
    string ApproxSizeText,
    string DownloadUrl,
    bool IsStreaming,
    string[] RequiredFiles);

/// <summary>
/// 本地 Sherpa-ONNX 语音模型管理器：按需下载到用户数据目录，不膨胀安装包。
/// 支持下载进度汇报、取消、原子解压与一键卸载。
/// </summary>
public static class LocalAsrModelManager
{
    public const string ParaformerStreamingKey = "local.paraformer";
    public const string SenseVoiceKey = "local.sensevoice";

    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static IReadOnlyList<LocalAsrModelSpec> Models { get; } =
    [
        new(
            ParaformerStreamingKey,
            "sherpa-onnx-streaming-paraformer-bilingual-zh-en",
            "Paraformer 中英流式（边说边出字）",
            "约 200 MB",
            "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-streaming-paraformer-bilingual-zh-en.tar.bz2",
            IsStreaming: true,
            RequiredFiles: ["encoder.int8.onnx", "decoder.int8.onnx", "tokens.txt"]),
        new(
            SenseVoiceKey,
            "sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17",
            "SenseVoice 多语高精度（松手极速解码）",
            "约 155 MB",
            "https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/sherpa-onnx-sense-voice-zh-en-ja-ko-yue-2024-07-17.tar.bz2",
            IsStreaming: false,
            RequiredFiles: ["model.int8.onnx", "tokens.txt"]),
    ];

    public static string ModelsRootDir
    {
        get
        {
            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(baseDir, "Feiyu", "MiHomeHub", "models", "asr");
        }
    }

    public static LocalAsrModelSpec? Find(string? engineKey) =>
        Models.FirstOrDefault(m => string.Equals(m.EngineKey, engineKey?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static bool IsLocalEngine(string? engineKey) => Find(engineKey) is not null;

    public static string GetModelDir(LocalAsrModelSpec spec) =>
        Path.Combine(ModelsRootDir, spec.FolderName);

    public static bool IsInstalled(string? engineKey)
    {
        var spec = Find(engineKey);
        if (spec is null) return false;
        var dir = GetModelDir(spec);
        if (!Directory.Exists(dir)) return false;
        return spec.RequiredFiles.All(f => File.Exists(Path.Combine(dir, f)));
    }

    public static long GetInstalledBytes(string? engineKey)
    {
        var spec = Find(engineKey);
        if (spec is null) return 0;
        var dir = GetModelDir(spec);
        if (!Directory.Exists(dir)) return 0;
        try
        {
            return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Sum(f => new FileInfo(f).Length);
        }
        catch
        {
            return 0;
        }
    }

    public static string GetInstalledSizeText(string? engineKey)
    {
        var bytes = GetInstalledBytes(engineKey);
        if (bytes <= 0) return "";
        return $"{bytes / (1024.0 * 1024.0):F1} MB";
    }

    public static void Delete(string? engineKey)
    {
        var spec = Find(engineKey);
        if (spec is null) return;
        SherpaOnnxSpeechSession.ReleaseCachedRecognizer(spec.EngineKey);
        var dir = GetModelDir(spec);
        if (Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);
    }

    public static async Task DownloadAndInstallAsync(
        string engineKey,
        IProgress<(double Percent, string Status)>? progress = null,
        CancellationToken ct = default)
    {
        var spec = Find(engineKey) ?? throw new InvalidOperationException($"未知的本地模型：{engineKey}");
        Directory.CreateDirectory(ModelsRootDir);

        var tempArchive = Path.Combine(ModelsRootDir, $"{spec.FolderName}.{Guid.NewGuid():N}.tar.bz2");
        try
        {
            progress?.Report((0, "正在连接模型源…"));
            using var resp = await Http.GetAsync(spec.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            var total = resp.Content.Headers.ContentLength ?? -1L;
            await using (var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var dst = File.Create(tempArchive))
            {
                var buffer = new byte[64 * 1024];
                long readTotal = 0;
                int lastReported = -1;
                while (true)
                {
                    var n = await src.ReadAsync(buffer, ct).ConfigureAwait(false);
                    if (n == 0) break;
                    await dst.WriteAsync(buffer.AsMemory(0, n), ct).ConfigureAwait(false);
                    readTotal += n;

                    if (total > 0)
                    {
                        var pct = Math.Clamp(readTotal * 100.0 / total, 0, 100);
                        var rounded = (int)pct;
                        if (rounded != lastReported)
                        {
                            lastReported = rounded;
                            progress?.Report((pct, $"正在下载… {readTotal / (1024.0 * 1024.0):F1} / {total / (1024.0 * 1024.0):F1} MB"));
                        }
                    }
                    else
                    {
                        progress?.Report((0, $"正在下载… {readTotal / (1024.0 * 1024.0):F1} MB"));
                    }
                }
            }

            ct.ThrowIfCancellationRequested();
            progress?.Report((100, "正在解压模型…"));

            var targetDir = GetModelDir(spec);
            if (Directory.Exists(targetDir))
                Directory.Delete(targetDir, recursive: true);

            await ExtractTarBz2Async(tempArchive, ModelsRootDir, ct).ConfigureAwait(false);

            if (!IsInstalled(engineKey))
                throw new InvalidOperationException("解压完成但缺少必需的模型文件，请重试下载");

            progress?.Report((100, $"已安装（{GetInstalledSizeText(engineKey)}）"));
        }
        finally
        {
            try { if (File.Exists(tempArchive)) File.Delete(tempArchive); } catch { }
        }
    }

    private static async Task ExtractTarBz2Async(string archivePath, string destDir, CancellationToken ct)
    {
        var tarExe = OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "tar.exe")
            : "tar";
        if (OperatingSystem.IsWindows() && !File.Exists(tarExe))
            tarExe = "tar";

        var psi = new ProcessStartInfo(tarExe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        psi.ArgumentList.Add("-xf");
        psi.ArgumentList.Add(archivePath);
        psi.ArgumentList.Add("-C");
        psi.ArgumentList.Add(destDir);

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("无法启动系统 tar 解压工具");
        // 并行排空 stdout/stderr，防止输出超过管道缓冲导致子进程死锁
        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        await outTask.ConfigureAwait(false);
        var err = await errTask.ConfigureAwait(false);
        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException($"模型解压失败（exit {proc.ExitCode}）：{err.Trim()}");
        }
    }
}
