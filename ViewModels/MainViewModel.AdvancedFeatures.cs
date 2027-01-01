// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeHub.Services;

namespace MiHomeHub.ViewModels;

public partial class MainViewModel
{
    // ===== P1-5: 局域网本地控制优先 =====
    [ObservableProperty] private string _lanProbeStatus = "";
    [ObservableProperty] private bool _lanProbeBusy;

    public bool LanControlEnabled
    {
        get => AppSettingsStore.LanControlEnabled;
        set
        {
            if (AppSettingsStore.LanControlEnabled == value) return;
            AppSettingsStore.SetLanControl(value, AppSettingsStore.LanControlTimeoutMs);
            OnPropertyChanged();
        }
    }

    public string LanControlTimeoutText
    {
        get => AppSettingsStore.LanControlTimeoutMs.ToString();
        set
        {
            if (!int.TryParse((value ?? "").Trim(), out var ms)) return;
            ms = Math.Clamp(ms, 200, 5000);
            if (AppSettingsStore.LanControlTimeoutMs == ms) return;
            AppSettingsStore.SetLanControl(AppSettingsStore.LanControlEnabled, ms);
            OnPropertyChanged();
        }
    }

    [RelayCommand]
    private async Task ProbeLanDevicesAsync()
    {
        if (LanProbeBusy) return;
        LanProbeBusy = true;
        try
        {
            var candidates = _allDevices
                .Where(d => !string.IsNullOrWhiteSpace(d.LocalIp) && LegacyMiioPower.IsUsableToken(d.MiiToken))
                .Take(24)
                .ToList();

            if (candidates.Count == 0)
            {
                LanProbeStatus = "当前家庭没有带 IP 与有效 token 的局域网设备";
                return;
            }

            LanProbeStatus = $"正在探测 {candidates.Count} 台设备…";
            var timeout = TimeSpan.FromMilliseconds(AppSettingsStore.LanControlTimeoutMs);
            var tasks = candidates.Select(d => LanMiotClient.ProbeAsync(d.LocalIp!, d.MiiToken!, timeout)).ToArray();
            var results = await Task.WhenAll(tasks);

            var reachable = results.Where(r => r.HasValue).Select(r => r!.Value).ToList();
            if (reachable.Count == 0)
            {
                LanProbeStatus = $"探测 {candidates.Count} 台，均未响应（可能不在同一网段或已关闭 LAN）";
                return;
            }

            var avgMs = reachable.Average();
            LanProbeStatus = $"可达 {reachable.Count} / {candidates.Count} 台，平均延迟 {avgMs:0} ms";
        }
        catch (Exception ex)
        {
            LanProbeStatus = $"探测失败：{ex.Message}";
        }
        finally
        {
            LanProbeBusy = false;
        }
    }

    // ===== P2-9: 主题与仪表盘预设 =====
    public IReadOnlyList<UiPreset> UiPresets => UiPresetCatalog.All;

    [ObservableProperty] private string _presetApplyStatus = "";

    [RelayCommand]
    private void ApplyUiPreset(UiPreset? preset)
    {
        if (preset == null) return;

        ThemeMode = preset.Theme;
        Accent.Hex = preset.AccentHex;

        var visibleSet = new HashSet<string>(preset.VisibleTrendKeys, StringComparer.Ordinal);
        foreach (var key in UiPresetCatalog.AllTrendKeys)
            AppSettingsStore.SetTrendCardShown(key, visibleSet.Contains(key));

        var ordered = preset.VisibleTrendKeys
            .Concat(UiPresetCatalog.AllTrendKeys.Where(k => !visibleSet.Contains(k)))
            .ToList();
        AppSettingsStore.SetTrendCardOrder(ordered);

        ApplyTrendCardOrderToOptions(AppSettingsStore.GetTrendCardOrder());
        SplitTrendCardOptions();
        ReapplyTrendCardChoices();

        PresetApplyStatus = $"已应用「{preset.Title}」预设";
        Log($"已应用主题与仪表盘预设：{preset.Title}");
    }

    // ===== P2-10: Webhook / MQTT HTTP 事件桥接 =====
    [ObservableProperty] private string _bridgeTestStatus = "";
    [ObservableProperty] private bool _bridgeTestBusy;

    public bool BridgeEnabled
    {
        get => AppSettingsStore.BridgeEnabled;
        set
        {
            if (AppSettingsStore.BridgeEnabled == value) return;
            AppSettingsStore.SetBridgeConfig(value, AppSettingsStore.BridgeWebhookUrl,
                AppSettingsStore.BridgeAuthHeader, AppSettingsStore.BridgeEventFilter);
            OnPropertyChanged();
        }
    }

    public string BridgeWebhookUrl
    {
        get => AppSettingsStore.BridgeWebhookUrl;
        set
        {
            if (string.Equals(AppSettingsStore.BridgeWebhookUrl, value ?? "", StringComparison.Ordinal)) return;
            AppSettingsStore.SetBridgeConfig(AppSettingsStore.BridgeEnabled, value,
                AppSettingsStore.BridgeAuthHeader, AppSettingsStore.BridgeEventFilter);
            OnPropertyChanged();
        }
    }

    public string BridgeAuthHeader
    {
        get => AppSettingsStore.BridgeAuthHeader;
        set
        {
            if (string.Equals(AppSettingsStore.BridgeAuthHeader, value ?? "", StringComparison.Ordinal)) return;
            AppSettingsStore.SetBridgeConfig(AppSettingsStore.BridgeEnabled, AppSettingsStore.BridgeWebhookUrl,
                value, AppSettingsStore.BridgeEventFilter);
            OnPropertyChanged();
        }
    }

    public int BridgeEventFilterIndex
    {
        get => AppSettingsStore.BridgeEventFilter switch
        {
            "alerts" => 1,
            "device" => 2,
            "scene" => 3,
            _ => 0
        };
        set
        {
            var filter = value switch
            {
                1 => "alerts",
                2 => "device",
                3 => "scene",
                _ => "all"
            };
            if (string.Equals(AppSettingsStore.BridgeEventFilter, filter, StringComparison.Ordinal)) return;
            AppSettingsStore.SetBridgeConfig(AppSettingsStore.BridgeEnabled, AppSettingsStore.BridgeWebhookUrl,
                AppSettingsStore.BridgeAuthHeader, filter);
            OnPropertyChanged();
        }
    }

    [RelayCommand]
    private async Task SendBridgeTestAsync()
    {
        if (BridgeTestBusy) return;
        BridgeTestBusy = true;
        BridgeTestStatus = "正在发送测试事件…";
        try
        {
            var (ok, detail) = await EventBridgeService.SendAsync(
                AppSettingsStore.BridgeWebhookUrl,
                AppSettingsStore.BridgeAuthHeader,
                "test",
                "MiHomeHub 连接测试",
                "Webhook / 事件桥接已连通。",
                new { home = HomeName, devices = _allDevices.Count });
            BridgeTestStatus = ok ? $"成功：{detail}" : $"失败：{detail}";
        }
        finally
        {
            BridgeTestBusy = false;
        }
    }
}
