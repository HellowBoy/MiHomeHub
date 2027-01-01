// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeHub.Services;

namespace MiHomeHub.ViewModels;

public partial class MainViewModel
{
    [ObservableProperty] private bool _isEnergyInsightsOpen;
    [ObservableProperty] private bool _tariffEnabled = true;
    [ObservableProperty] private string _tariffPeakPriceText = "0.65";
    [ObservableProperty] private string _tariffValleyPriceText = "0.32";
    [ObservableProperty] private string _tariffPeakStartText = "8";
    [ObservableProperty] private string _tariffPeakEndText = "22";
    [ObservableProperty] private string _tariffSaveStatus = "";

    [ObservableProperty] private string _energyTotalWattsText = "0 W";
    [ObservableProperty] private string _energyCurrentPeriodText = "峰时 ¥0.65/度";
    [ObservableProperty] private string _energyEstDailyCostText = "预计 ¥0.00/天";
    [ObservableProperty] private string _energySummarySubtext = "";
    [ObservableProperty] private bool _energyHasDevices;

    public ObservableCollection<PowerRankItem> EnergyRankingItems { get; } = new();

    [RelayCommand]
    private void OpenEnergyInsights()
    {
        var cfg = AppSettingsStore.GetTariffConfig();
        TariffEnabled = cfg.Enabled;
        TariffPeakPriceText = cfg.PeakPrice.ToString("0.##", CultureInfo.InvariantCulture);
        TariffValleyPriceText = cfg.ValleyPrice.ToString("0.##", CultureInfo.InvariantCulture);
        TariffPeakStartText = cfg.PeakStartHour.ToString(CultureInfo.InvariantCulture);
        TariffPeakEndText = cfg.PeakEndHour.ToString(CultureInfo.InvariantCulture);
        TariffSaveStatus = "";
        RefreshEnergyInsights();
        IsEnergyInsightsOpen = true;
    }

    [RelayCommand]
    private void CloseEnergyInsights()
    {
        IsEnergyInsightsOpen = false;
    }

    [RelayCommand]
    private void SaveTariffConfig()
    {
        if (!double.TryParse(TariffPeakPriceText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var peak)
            || peak < 0 || peak > 20)
        {
            TariffSaveStatus = "峰时电价格式无效";
            return;
        }
        if (!double.TryParse(TariffValleyPriceText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var valley)
            || valley < 0 || valley > 20)
        {
            TariffSaveStatus = "谷时电价格式无效";
            return;
        }
        if (!int.TryParse(TariffPeakStartText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var startHour)
            || startHour is < 0 or > 23)
        {
            TariffSaveStatus = "开始小时需为 0~23";
            return;
        }
        if (!int.TryParse(TariffPeakEndText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var endHour)
            || endHour is < 0 or > 24)
        {
            TariffSaveStatus = "结束小时需为 0~24";
            return;
        }

        AppSettingsStore.SetTariffConfig(TariffEnabled, peak, valley, startHour, endHour);
        TariffSaveStatus = "已保存电价设置";
        RefreshEnergyInsights();
    }

    [RelayCommand]
    private void RefreshEnergyInsights()
    {
        var cfg = AppSettingsStore.GetTariffConfig();
        var report = EnergyTariffAnalyzer.BuildRanking(_allDevices, cfg, DateTime.Now.Hour);

        EnergyTotalWattsText = report.TotalWattsText;
        EnergyCurrentPeriodText = report.CurrentPeriodText;
        EnergyEstDailyCostText = report.EstDailyCostText;
        EnergySummarySubtext = cfg.Enabled
            ? $"峰时 {cfg.PeakStartHour:00}:00–{cfg.PeakEndHour:00}:00（{report.PeakDurationHours} 小时/天）· 共 {report.Items.Count} 台计量设备"
            : $"固定平价计费 · 共 {report.Items.Count} 台计量设备";

        EnergyRankingItems.Clear();
        foreach (var item in report.Items)
            EnergyRankingItems.Add(item);

        EnergyHasDevices = EnergyRankingItems.Count > 0;
    }
}
