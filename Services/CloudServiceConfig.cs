// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.IO;
using System.Text.Json;

namespace MiHomeHub.Services;

/// <summary>
/// 云端服务地址配置（设置 → AI → 云端服务）：
/// 覆盖作者自有后台（更新检查 / 匿名统计）与 GitHub / jsDelivr 分发及插件市场地址。
/// 持久化在 data/cloud-services.json；环境变量优先级仍高于本配置。
/// </summary>
public sealed class CloudServiceConfig
{
    public const string DefaultUpdateRepoBase = "https://github.com/HellowBoy/MiHomeHub";
    public const string DefaultUpdateMirrorUrl = "https://cdn.jsdelivr.net/gh/HellowBoy/MiHomeHub@main/update.json";
    public const string DefaultPluginIndexRawUrl = "https://raw.githubusercontent.com/Feiyudevs/MiHomeHub-Plugins/main/index.json";
    public const string DefaultPluginIndexMirrorUrl = "https://cdn.jsdelivr.net/gh/Feiyudevs/MiHomeHub-Plugins@main/index.json";

    public string BackendEndpoint { get; set; } = "";
    public int BackendAppId { get; set; }
    public string UpdateRepoBase { get; set; } = "";
    public string UpdateMirrorUrl { get; set; } = "";
    public string PluginIndexRawUrl { get; set; } = "";
    public string PluginIndexMirrorUrl { get; set; } = "";

    public CloudServiceConfig Clone() => new()
    {
        BackendEndpoint = BackendEndpoint,
        BackendAppId = BackendAppId,
        UpdateRepoBase = UpdateRepoBase,
        UpdateMirrorUrl = UpdateMirrorUrl,
        PluginIndexRawUrl = PluginIndexRawUrl,
        PluginIndexMirrorUrl = PluginIndexMirrorUrl,
    };
}

public static class CloudServiceConfigStore
{
    private static readonly string FilePath = Path.Combine(AppPaths.DataDir, "cloud-services.json");
    private static readonly object Gate = new();
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    private static CloudServiceConfig? _current;

    public static event Action? Changed;

    public static CloudServiceConfig Current
    {
        get
        {
            lock (Gate)
            {
                _current ??= LoadFromDisk();
                return _current.Clone();
            }
        }
    }

    public static CloudServiceConfig CreateDefaults()
    {
        var baseSettings = AppSettings.BaseCurrent;
        return new CloudServiceConfig
        {
            BackendEndpoint = baseSettings.Endpoint ?? "",
            BackendAppId = baseSettings.AppId,
            UpdateRepoBase = CloudServiceConfig.DefaultUpdateRepoBase,
            UpdateMirrorUrl = CloudServiceConfig.DefaultUpdateMirrorUrl,
            PluginIndexRawUrl = CloudServiceConfig.DefaultPluginIndexRawUrl,
            PluginIndexMirrorUrl = CloudServiceConfig.DefaultPluginIndexMirrorUrl,
        };
    }

    public static void Save(CloudServiceConfig config)
    {
        var clean = new CloudServiceConfig
        {
            BackendEndpoint = (config.BackendEndpoint ?? "").Trim().TrimEnd('/'),
            BackendAppId = Math.Max(0, config.BackendAppId),
            UpdateRepoBase = (config.UpdateRepoBase ?? "").Trim().TrimEnd('/'),
            UpdateMirrorUrl = (config.UpdateMirrorUrl ?? "").Trim(),
            PluginIndexRawUrl = (config.PluginIndexRawUrl ?? "").Trim(),
            PluginIndexMirrorUrl = (config.PluginIndexMirrorUrl ?? "").Trim(),
        };

        lock (Gate)
        {
            _current = clean;
            Directory.CreateDirectory(AppPaths.DataDir);
            JsonFile.WriteAllText(FilePath, JsonSerializer.Serialize(clean, Json));
        }
        Changed?.Invoke();
    }

    public static void ResetToDefaults()
    {
        lock (Gate)
        {
            _current = CreateDefaults();
            try
            {
                if (File.Exists(FilePath)) File.Delete(FilePath);
            }
            catch
            {
                // 删不掉时内存已恢复默认值
            }
        }
        Changed?.Invoke();
    }

    private static CloudServiceConfig LoadFromDisk()
    {
        var defaults = CreateDefaults();
        try
        {
            if (!File.Exists(FilePath)) return defaults;
            var saved = JsonSerializer.Deserialize<CloudServiceConfig>(File.ReadAllText(FilePath), Json);
            if (saved is null) return defaults;

            // 允许用户显式清空后台地址来禁用自有后台，但未保存过文件时仍用默认
            return new CloudServiceConfig
            {
                BackendEndpoint = saved.BackendEndpoint?.Trim() ?? "",
                BackendAppId = Math.Max(0, saved.BackendAppId),
                UpdateRepoBase = string.IsNullOrWhiteSpace(saved.UpdateRepoBase)
                    ? defaults.UpdateRepoBase
                    : saved.UpdateRepoBase.Trim().TrimEnd('/'),
                UpdateMirrorUrl = string.IsNullOrWhiteSpace(saved.UpdateMirrorUrl)
                    ? defaults.UpdateMirrorUrl
                    : saved.UpdateMirrorUrl.Trim(),
                PluginIndexRawUrl = string.IsNullOrWhiteSpace(saved.PluginIndexRawUrl)
                    ? defaults.PluginIndexRawUrl
                    : saved.PluginIndexRawUrl.Trim(),
                PluginIndexMirrorUrl = string.IsNullOrWhiteSpace(saved.PluginIndexMirrorUrl)
                    ? defaults.PluginIndexMirrorUrl
                    : saved.PluginIndexMirrorUrl.Trim(),
            };
        }
        catch
        {
            return defaults;
        }
    }
}
