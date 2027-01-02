// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeHub.Services.Speech;

/// <summary>
/// Kokoro 多音色离线 TTS 模型管理器（Apache-2.0 可商用）：
/// 按需下载 INT8 量化包到用户数据目录 `%APPDATA%/Feiyu/MiHomeHub/models/tts/`，不增大主安装包。
/// </summary>
public static class LocalTtsModelManager
{
    public const string KokoroFolderName = "kokoro-int8-multi-lang-v1_0";
    public const string KokoroDisplayName = "Kokoro-82M 多音色（中英离线 · Apache-2.0）";
    public const string KokoroApproxSizeText = "约 125 MB";
    public const string KokoroDownloadUrl =
        "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/kokoro-int8-multi-lang-v1_0.tar.bz2";

    private static readonly string[] RequiredFiles = ["model.int8.onnx", "voices.bin", "tokens.txt"];
    private static readonly HttpClient Http = new() { Timeout = Timeout.InfiniteTimeSpan };

    public static string ModelsRootDir
    {
        get
        {
            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(baseDir, "Feiyu", "MiHomeHub", "models", "tts");
        }
    }

    public static string KokoroDir => Path.Combine(ModelsRootDir, KokoroFolderName);

    public static bool IsKokoroInstalled()
    {
        var dir = KokoroDir;
        if (!Directory.Exists(dir)) return false;
        return RequiredFiles.All(f => File.Exists(Path.Combine(dir, f)));
    }

    public static long GetKokoroInstalledBytes()
    {
        var dir = KokoroDir;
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

    public static string GetKokoroInstalledSizeText()
    {
        var bytes = GetKokoroInstalledBytes();
        return bytes <= 0 ? "" : $"{bytes / (1024.0 * 1024.0):F1} MB";
    }

    public static void DeleteKokoro()
    {
        KokoroTtsPlayer.ReleaseCachedModel();
        var dir = KokoroDir;
        if (Directory.Exists(dir))
            Directory.Delete(dir, recursive: true);
    }

    public static async Task DownloadAndInstallKokoroAsync(
        IProgress<(double Percent, string Status)>? progress = null,
        CancellationToken ct = default)
    {
        Directory.CreateDirectory(ModelsRootDir);
        var tempArchive = Path.Combine(ModelsRootDir, $"{KokoroFolderName}.{Guid.NewGuid():N}.tar.bz2");
        try
        {
            progress?.Report((0, "正在连接 Kokoro 模型源…"));
            using var resp = await Http.GetAsync(KokoroDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);
            resp.EnsureSuccessStatusCode();

            var total = resp.Content.Headers.ContentLength ?? -1L;
            await using (var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var dst = File.Create(tempArchive))
            {
                var buffer = new byte[64 * 1024];
                long readTotal = 0;
                var lastReported = -1;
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
                            progress?.Report((pct,
                                $"正在下载… {readTotal / (1024.0 * 1024.0):F1} / {total / (1024.0 * 1024.0):F1} MB"));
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

            var targetDir = KokoroDir;
            if (Directory.Exists(targetDir))
                Directory.Delete(targetDir, recursive: true);

            await ExtractTarBz2Async(tempArchive, ModelsRootDir, ct).ConfigureAwait(false);

            if (!IsKokoroInstalled())
                throw new InvalidOperationException("解压完成但缺少必需的模型文件，请重试下载");

            progress?.Report((100, $"已安装（{GetKokoroInstalledSizeText()}）"));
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
        var outTask = proc.StandardOutput.ReadToEndAsync(ct);
        var errTask = proc.StandardError.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        await outTask.ConfigureAwait(false);
        var err = await errTask.ConfigureAwait(false);
        if (proc.ExitCode != 0)
            throw new InvalidOperationException($"模型解压失败（exit {proc.ExitCode}）：{err.Trim()}");
    }
}
