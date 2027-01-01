// Copyright (C) 2026 Feiyu
// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using MiHomeHub.Models;
using MiHomeHub.Services;

namespace MiHomeHub.ViewModels;

public partial class MainViewModel
{
    private bool _pcStartupFired;
    private long _lastPcEventAtMs;
    private PcEventKind? _lastPcEventKind;

    [ObservableProperty] private bool _pcLinkageEnabled = AppSettingsStore.PcLinkageEnabled;
    [ObservableProperty] private string _pcLockSceneId = AppSettingsStore.PcLockSceneId;
    [ObservableProperty] private string _pcUnlockSceneId = AppSettingsStore.PcUnlockSceneId;
    [ObservableProperty] private string _pcSuspendSceneId = AppSettingsStore.PcSuspendSceneId;
    [ObservableProperty] private string _pcResumeSceneId = AppSettingsStore.PcResumeSceneId;
    [ObservableProperty] private string _pcStartupSceneId = AppSettingsStore.PcStartupSceneId;
    [ObservableProperty] private IReadOnlyList<OptionItem> _pcLinkageSceneOptions = new[]
    {
        new OptionItem { Label = "无（不执行）", Value = "" },
    };

    partial void OnPcLinkageEnabledChanged(bool value) => AppSettingsStore.SetPcLinkageEnabled(value);
    partial void OnPcLockSceneIdChanged(string value) => AppSettingsStore.SetPcLinkageScene(PcEventKind.Lock, value);
    partial void OnPcUnlockSceneIdChanged(string value) => AppSettingsStore.SetPcLinkageScene(PcEventKind.Unlock, value);
    partial void OnPcSuspendSceneIdChanged(string value) => AppSettingsStore.SetPcLinkageScene(PcEventKind.Suspend, value);
    partial void OnPcResumeSceneIdChanged(string value) => AppSettingsStore.SetPcLinkageScene(PcEventKind.Resume, value);
    partial void OnPcStartupSceneIdChanged(string value) => AppSettingsStore.SetPcLinkageScene(PcEventKind.Startup, value);

    private void RefreshPcLinkageSceneOptions()
    {
        var list = new List<OptionItem>(SceneItems.Count + 1)
        {
            new() { Label = "无（不执行）", Value = "" },
        };
        foreach (var card in SceneItems)
        {
            var id = card.Scene?.SceneId;
            if (string.IsNullOrWhiteSpace(id)) continue;
            list.Add(new OptionItem { Label = card.Name, Value = id });
        }
        PcLinkageSceneOptions = list;
    }

    public void NotifyPcLinkageStartupReady()
    {
        if (_pcStartupFired) return;
        _pcStartupFired = true;
        HandlePcEvent(PcEventKind.Startup);
    }

    public void HandlePcEvent(PcEventKind kind)
    {
        if (!PcLinkageEnabled || !IsLoggedIn || _client is null) return;

        var sceneId = kind switch
        {
            PcEventKind.Lock => PcLockSceneId,
            PcEventKind.Unlock => PcUnlockSceneId,
            PcEventKind.Suspend => PcSuspendSceneId,
            PcEventKind.Resume => PcResumeSceneId,
            PcEventKind.Startup => PcStartupSceneId,
            _ => "",
        };
        if (string.IsNullOrWhiteSpace(sceneId)) return;

        // 防止短时间系统重复广播同一事件（例如唤醒时连续发两次消息）
        var now = Environment.TickCount64;
        if (_lastPcEventKind == kind && now - _lastPcEventAtMs < 2000) return;
        _lastPcEventKind = kind;
        _lastPcEventAtMs = now;

        var card = SceneItems.FirstOrDefault(c => string.Equals(c.Scene?.SceneId, sceneId, StringComparison.Ordinal));
        if (card is null) return;

        var label = kind switch
        {
            PcEventKind.Lock => "锁屏",
            PcEventKind.Unlock => "解锁",
            PcEventKind.Suspend => "休眠",
            PcEventKind.Resume => "唤醒",
            PcEventKind.Startup => "启动",
            _ => "事件",
        };
        _ = ExecutePcLinkageSceneAsync(label, card);
    }

    private async Task ExecutePcLinkageSceneAsync(string eventLabel, SceneCardItem card)
    {
        if (_client is null) return;
        try
        {
            await _client.RunSceneAsync(card.Scene);
            Log($"电脑{eventLabel}联动：已执行场景「{card.Name}」");
            HotkeyToast.Show($"电脑{eventLabel}联动", $"已执行「{card.Name}」",
                HotkeyToastKind.Done, HotkeyToastGlyph.Bolt);
        }
        catch (Exception ex)
        {
            Log($"电脑{eventLabel}联动失败（{card.Name}）：{ex.Message}");
        }
    }
}
