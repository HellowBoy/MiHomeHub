// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using MiHomeHub.Models;

namespace MiHomeHub.Services;

/// <summary>峰谷电价配置。</summary>
public sealed class EnergyTariffConfig
{
    public bool Enabled { get; init; } = true;
    public double PeakPrice { get; init; } = 0.65;
    public double ValleyPrice { get; init; } = 0.32;
    public int PeakStartHour { get; init; } = 8;
    public int PeakEndHour { get; init; } = 22;

    /// <summary>判断给定小时（0..23）是否属于峰时电价区间。</summary>
    public bool IsPeakHour(int hour)
    {
        if (!Enabled) return false;
        var h = ((hour % 24) + 24) % 24;
        var start = Math.Clamp(PeakStartHour, 0, 23);
        var end = Math.Clamp(PeakEndHour, 0, 24);
        if (start == end) return false;
        if (start < end) return h >= start && h < end;
        // 跨午夜区间
        return h >= start || h < end;
    }

    public double RateAt(int hour) =>
        !Enabled ? PeakPrice : (IsPeakHour(hour) ? PeakPrice : ValleyPrice);

    /// <summary>按全天 24 小时峰谷占比加权的平均电价（元/kWh）。</summary>
    public double WeightedDailyAverageRate()
    {
        if (!Enabled) return PeakPrice;
        var peakHours = 0;
        for (var h = 0; h < 24; h++)
        {
            if (IsPeakHour(h)) peakHours++;
        }
        var valleyHours = 24 - peakHours;
        return (peakHours * PeakPrice + valleyHours * ValleyPrice) / 24.0;
    }

    public int PeakDurationHours
    {
        get
        {
            if (!Enabled) return 24;
            var count = 0;
            for (var h = 0; h < 24; h++)
                if (IsPeakHour(h)) count++;
            return count;
        }
    }
}

/// <summary>高耗电排行中的一条设备记录。</summary>
public sealed class PowerRankItem
{
    public required int Rank { get; init; }
    public required string Did { get; init; }
    public required string Name { get; init; }
    public required string RoomName { get; init; }
    public required double PowerWatts { get; init; }
    public required double? EnergyKwh { get; init; }
    public required double SharePercent { get; init; }
    public required double EstHourlyCost { get; init; }
    public required double EstDailyCost { get; init; }

    public string RankText => $"#{Rank}";
    public string PowerText => PowerWatts > 0 ? $"{PowerWatts:0.#} W" : "0 W";
    public string EnergyText => EnergyKwh is { } kwh && kwh > 0 ? $"累计 {kwh:0.##} kWh" : "";
    public string RoomDisplay => string.IsNullOrWhiteSpace(RoomName) ? "未分房" : RoomName;
    public string ShareText => $"{SharePercent:0.#}%";
    public string CostText => PowerWatts > 0 ? $"约 ¥{EstDailyCost:0.00}/天" : "待机";
    public double BarFraction => Math.Clamp(SharePercent / 100.0, 0.02, 1.0);
}

/// <summary>实时功率排行与电费估算报告。</summary>
public sealed class PowerRankingReport
{
    public required double TotalWatts { get; init; }
    public required double CurrentRate { get; init; }
    public required string CurrentPeriodLabel { get; init; }
    public required double EstHourlyCostTotal { get; init; }
    public required double EstDailyCostTotal { get; init; }
    public required int PeakDurationHours { get; init; }
    public required IReadOnlyList<PowerRankItem> Items { get; init; }

    public string TotalWattsText => TotalWatts >= 1000
        ? $"{TotalWatts / 1000.0:0.00} kW"
        : $"{TotalWatts:0.#} W";
    public string CurrentPeriodText => $"{CurrentPeriodLabel} ¥{CurrentRate:0.00}/度";
    public string EstDailyCostText => $"预计 ¥{EstDailyCostTotal:0.00}/天";
}

/// <summary>峰谷电价与高耗电排行分析器（纯函数，无 UI 依赖）。</summary>
public static class EnergyTariffAnalyzer
{
    public static PowerRankingReport BuildRanking(
        IReadOnlyList<MijiaDevice> devices,
        EnergyTariffConfig config,
        int currentHour)
    {
        var rate = config.RateAt(currentHour);
        var avgRate = config.WeightedDailyAverageRate();
        var periodLabel = !config.Enabled ? "平价" : (config.IsPeakHour(currentHour) ? "峰时" : "谷时");

        var metered = devices
            .Where(d => (d.PowerWatts is > 0) || (d.EnergyKwh is > 0))
            .OrderByDescending(d => d.PowerWatts ?? 0)
            .ThenByDescending(d => d.EnergyKwh ?? 0)
            .ToList();

        var totalWatts = metered.Sum(d => Math.Max(0, d.PowerWatts ?? 0));
        var items = new List<PowerRankItem>(metered.Count);

        for (var i = 0; i < metered.Count; i++)
        {
            var d = metered[i];
            var watts = Math.Max(0, d.PowerWatts ?? 0);
            var kw = watts / 1000.0;
            var share = totalWatts > 0 ? watts * 100.0 / totalWatts : 0;

            items.Add(new PowerRankItem
            {
                Rank = i + 1,
                Did = d.Did,
                Name = string.IsNullOrWhiteSpace(d.Name) ? d.Did : d.Name,
                RoomName = d.RoomName ?? "",
                PowerWatts = watts,
                EnergyKwh = d.EnergyKwh,
                SharePercent = share,
                EstHourlyCost = kw * rate,
                EstDailyCost = kw * 24.0 * avgRate
            });
        }

        var totalKw = totalWatts / 1000.0;
        return new PowerRankingReport
        {
            TotalWatts = totalWatts,
            CurrentRate = rate,
            CurrentPeriodLabel = periodLabel,
            EstHourlyCostTotal = totalKw * rate,
            EstDailyCostTotal = totalKw * 24.0 * avgRate,
            PeakDurationHours = config.PeakDurationHours,
            Items = items
        };
    }
}
