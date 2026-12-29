// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeHub.Services;

namespace MiHomeHub.ViewModels;

/// <summary>
/// 设置 → AI → 云端服务：管理作者自有后台及 GitHub / jsDelivr 开源分发与插件市场地址。
/// </summary>
public partial class CloudServiceSettingsVm : ObservableObject
{
    [ObservableProperty] private string _backendEndpoint = "";
    [ObservableProperty] private string _backendAppIdText = "";
    [ObservableProperty] private string _updateRepoBase = "";
    [ObservableProperty] private string _updateMirrorUrl = "";
    [ObservableProperty] private string _pluginIndexRawUrl = "";
    [ObservableProperty] private string _pluginIndexMirrorUrl = "";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _statusIsOk;
    [ObservableProperty] private bool _statusIsError;

    public CloudServiceSettingsVm() => Reload();

    public void Reload()
    {
        var cfg = CloudServiceConfigStore.Current;
        BackendEndpoint = cfg.BackendEndpoint;
        BackendAppIdText = cfg.BackendAppId > 0 ? cfg.BackendAppId.ToString() : "";
        UpdateRepoBase = cfg.UpdateRepoBase;
        UpdateMirrorUrl = cfg.UpdateMirrorUrl;
        PluginIndexRawUrl = cfg.PluginIndexRawUrl;
        PluginIndexMirrorUrl = cfg.PluginIndexMirrorUrl;
        ClearStatus();
    }

    [RelayCommand]
    private void Save()
    {
        var endpoint = (BackendEndpoint ?? "").Trim();
        if (endpoint.Length > 0 && !IsValidHttpUrl(endpoint))
        {
            SetStatus("自有后台地址需以 http:// 或 https:// 开头", isError: true);
            return;
        }

        var appId = 0;
        var appRaw = (BackendAppIdText ?? "").Trim();
        if (appRaw.Length > 0 && (!int.TryParse(appRaw, out appId) || appId <= 0))
        {
            SetStatus("App ID 需为正整数（留空表示不使用自有后台）", isError: true);
            return;
        }

        var repo = (UpdateRepoBase ?? "").Trim();
        var mirror = (UpdateMirrorUrl ?? "").Trim();
        var pluginRaw = (PluginIndexRawUrl ?? "").Trim();
        var pluginMirror = (PluginIndexMirrorUrl ?? "").Trim();

        if (!IsValidHttpUrl(repo))
        {
            SetStatus("更新仓库地址需以 http:// 或 https:// 开头", isError: true);
            return;
        }
        if (mirror.Length > 0 && !IsValidHttpUrl(mirror))
        {
            SetStatus("更新镜像地址需以 http:// 或 https:// 开头", isError: true);
            return;
        }
        if (pluginRaw.Length > 0 && !IsValidHttpUrl(pluginRaw))
        {
            SetStatus("插件市场主地址需以 http:// 或 https:// 开头", isError: true);
            return;
        }
        if (pluginMirror.Length > 0 && !IsValidHttpUrl(pluginMirror))
        {
            SetStatus("插件市场镜像地址需以 http:// 或 https:// 开头", isError: true);
            return;
        }

        try
        {
            CloudServiceConfigStore.Save(new CloudServiceConfig
            {
                BackendEndpoint = endpoint,
                BackendAppId = appId,
                UpdateRepoBase = repo,
                UpdateMirrorUrl = mirror,
                PluginIndexRawUrl = pluginRaw,
                PluginIndexMirrorUrl = pluginMirror,
            });
            SetStatus("已保存，后续更新检查与插件拉取将使用新地址", isError: false);
        }
        catch (Exception ex)
        {
            SetStatus($"保存失败：{ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private void ResetDefaults()
    {
        CloudServiceConfigStore.ResetToDefaults();
        Reload();
        SetStatus("已恢复默认云端服务地址", isError: false);
    }

    private void SetStatus(string text, bool isError)
    {
        StatusText = text;
        StatusIsError = isError;
        StatusIsOk = !isError;
    }

    private void ClearStatus()
    {
        StatusText = "";
        StatusIsOk = false;
        StatusIsError = false;
    }

    internal static bool IsValidHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
