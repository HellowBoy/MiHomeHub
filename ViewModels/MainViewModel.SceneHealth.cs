// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeHub.Services;

namespace MiHomeHub.ViewModels;

public partial class MainViewModel
{
    private SceneHealthReport? _lastHealthReport;

    [ObservableProperty] private bool _isSceneHealthOpen;
    [ObservableProperty] private string _sceneHealthFilter = "all";
    [ObservableProperty] private string _sceneHealthSummary = "";
    [ObservableProperty] private int _sceneHealthHealthyCount;
    [ObservableProperty] private int _sceneHealthErrorCount;
    [ObservableProperty] private int _sceneHealthWarningCount;
    [ObservableProperty] private int _sceneHealthInfoCount;
    [ObservableProperty] private int _sceneHealthTotalIssues;
    [ObservableProperty] private bool _sceneHealthIsEmpty;
    [ObservableProperty] private string _sceneHealthEmptyTitle = "一切正常";
    [ObservableProperty] private string _sceneHealthEmptyDesc = "未发现失效设备、离线引用或配置隐患";
    [ObservableProperty] private string _sceneHealthCopyStatus = "";

    public ObservableCollection<SceneHealthIssue> SceneHealthItems { get; } = new();

    public bool IsHealthFilterAll => SceneHealthFilter == "all";
    public bool IsHealthFilterError => SceneHealthFilter == "error";
    public bool IsHealthFilterWarning => SceneHealthFilter == "warning";
    public bool IsHealthFilterInfo => SceneHealthFilter == "info";

    partial void OnSceneHealthFilterChanged(string value)
    {
        OnPropertyChanged(nameof(IsHealthFilterAll));
        OnPropertyChanged(nameof(IsHealthFilterError));
        OnPropertyChanged(nameof(IsHealthFilterWarning));
        OnPropertyChanged(nameof(IsHealthFilterInfo));
        ApplySceneHealthFilter();
    }

    [RelayCommand]
    private void OpenSceneHealth()
    {
        SceneHealthCopyStatus = "";
        SceneHealthFilter = "all";
        RunSceneHealthScan();
        IsSceneHealthOpen = true;
    }

    [RelayCommand]
    private void CloseSceneHealth()
    {
        IsSceneHealthOpen = false;
    }

    [RelayCommand]
    private void RescanSceneHealth()
    {
        SceneHealthCopyStatus = "";
        RunSceneHealthScan();
    }

    [RelayCommand]
    private void SelectHealthFilter(string? filter)
    {
        if (string.IsNullOrWhiteSpace(filter)) return;
        SceneHealthFilter = filter;
    }

    private void RunSceneHealthScan()
    {
        var report = SceneHealthAnalyzer.Analyze(_scenes, _allDevices);
        _lastHealthReport = report;

        SceneHealthHealthyCount = report.HealthyCount;
        SceneHealthErrorCount = report.ErrorCount;
        SceneHealthWarningCount = report.WarningCount;
        SceneHealthInfoCount = report.InfoCount;
        SceneHealthTotalIssues = report.Issues.Count;
        SceneHealthSummary =
            $"共检查 {report.TotalScenes} 个场景、{report.TotalAutomations} 条自动化 · 健康 {report.HealthyCount} 项";

        ApplySceneHealthFilter();
    }

    private void ApplySceneHealthFilter()
    {
        SceneHealthItems.Clear();
        var issues = _lastHealthReport?.Issues;
        if (issues == null || issues.Count == 0)
        {
            SceneHealthIsEmpty = true;
            SceneHealthEmptyTitle = "一切正常";
            SceneHealthEmptyDesc = "未发现失效设备、离线引用或配置隐患";
            return;
        }

        var filtered = SceneHealthFilter switch
        {
            "error" => issues.Where(i => i.Severity == SceneHealthSeverity.Error),
            "warning" => issues.Where(i => i.Severity == SceneHealthSeverity.Warning),
            "info" => issues.Where(i => i.Severity == SceneHealthSeverity.Info),
            _ => issues
        };

        foreach (var item in filtered)
            SceneHealthItems.Add(item);

        SceneHealthIsEmpty = SceneHealthItems.Count == 0;
        if (SceneHealthIsEmpty)
        {
            SceneHealthEmptyTitle = "当前筛选下无问题";
            SceneHealthEmptyDesc = "可以切换到「全部」查看其它级别的体检结果";
        }
    }

    [RelayCommand]
    private async Task CopySceneHealthReportAsync()
    {
        if (_lastHealthReport == null) RunSceneHealthScan();
        var text = _lastHealthReport?.BuildTextReport() ?? "";
        if (text.Length == 0) return;

        try
        {
            var top = (Application.Current?.ApplicationLifetime
                as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
            if (top?.Clipboard is { } cb)
            {
                await cb.SetTextAsync(text);
                SceneHealthCopyStatus = "已复制报告";
                Log("已复制场景与自动化健康体检报告");
            }
        }
        catch (Exception ex)
        {
            SceneHealthCopyStatus = "复制失败";
            Log($"复制健康体检报告失败：{ex.Message}");
        }
    }

    [RelayCommand]
    private async Task EditHealthSceneAsync(SceneHealthIssue? issue)
    {
        if (issue?.Scene == null) return;
        var scene = issue.Scene;
        if (_client == null)
        {
            Log("当前未连接米家账号，无法编辑场景");
            return;
        }
        if (scene.Raw == null)
        {
            Log("这条场景缺少原始报文，先点「刷新」再编辑");
            return;
        }

        IsSceneHealthOpen = false;
        IsSceneEditorInline = !IsDevicePanelOpen;
        if (!IsSceneEditorInline) SceneEditorHost.Open(this);

        try
        {
            await OpenSceneEditorCoreAsync(scene, isNew: false);
        }
        catch (Exception ex)
        {
            Log($"打开场景编辑失败：{ex.Message}");
            CloseSceneEditor();
        }
    }
}
