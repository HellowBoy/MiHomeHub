// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using MiHomeHub.Models;
using MiHomeHub.Services;
using Xunit;

namespace MiHomeHub.Tests;

public sealed class EnergyTariffAnalyzerTests
{
    private static MijiaDevice Meter(string did, string name, double? watts, double? kwh = null, string room = "客厅") => new()
    {
        Did = did,
        Name = name,
        RoomName = room,
        PowerWatts = watts,
        EnergyKwh = kwh
    };

    [Fact]
    public void TariffConfig_PeakValleyAndFlatRates_ComputedCorrectly()
    {
        var cfg = new EnergyTariffConfig
        {
            Enabled = true,
            PeakPrice = 0.65,
            ValleyPrice = 0.30,
            PeakStartHour = 8,
            PeakEndHour = 22
        };

        Assert.True(cfg.IsPeakHour(8));
        Assert.True(cfg.IsPeakHour(21));
        Assert.False(cfg.IsPeakHour(22));
        Assert.False(cfg.IsPeakHour(7));
        Assert.Equal(0.65, cfg.RateAt(12));
        Assert.Equal(0.30, cfg.RateAt(2));
        Assert.Equal(14, cfg.PeakDurationHours);

        var expectedAvg = (14 * 0.65 + 10 * 0.30) / 24.0;
        Assert.Equal(expectedAvg, cfg.WeightedDailyAverageRate(), 4);
    }

    [Fact]
    public void TariffConfig_CrossMidnightAndDisabled()
    {
        var overnight = new EnergyTariffConfig
        {
            Enabled = true,
            PeakPrice = 0.80,
            ValleyPrice = 0.40,
            PeakStartHour = 22,
            PeakEndHour = 6
        };
        Assert.True(overnight.IsPeakHour(23));
        Assert.True(overnight.IsPeakHour(2));
        Assert.False(overnight.IsPeakHour(12));
        Assert.Equal(8, overnight.PeakDurationHours);

        var flat = new EnergyTariffConfig
        {
            Enabled = false,
            PeakPrice = 0.55,
            ValleyPrice = 0.20
        };
        Assert.False(flat.IsPeakHour(12));
        Assert.Equal(0.55, flat.RateAt(3));
        Assert.Equal(0.55, flat.WeightedDailyAverageRate(), 4);
    }

    [Fact]
    public void BuildRanking_SortsDescendingAndComputesSharesAndCosts()
    {
        var cfg = new EnergyTariffConfig
        {
            Enabled = true,
            PeakPrice = 0.60,
            ValleyPrice = 0.30,
            PeakStartHour = 8,
            PeakEndHour = 20 // 12h peak, 12h valley => avg = 0.45
        };

        var devices = new[]
        {
            Meter("d1", "台灯", 50),
            Meter("d2", "空调", 950, kwh: 12.5, room: "卧室"),
            Meter("d3", "空闲插座", 0, kwh: 3.2),
            Meter("d4", "无计量灯", null, null)
        };

        var report = EnergyTariffAnalyzer.BuildRanking(devices, cfg, currentHour: 10);

        Assert.Equal(1000, report.TotalWatts, 2);
        Assert.Equal("峰时", report.CurrentPeriodLabel);
        Assert.Equal(0.60, report.CurrentRate, 4);
        Assert.Equal(0.60, report.EstHourlyCostTotal, 4);
        Assert.Equal(10.80, report.EstDailyCostTotal, 2); // 1kW * 24h * 0.45
        Assert.Equal(3, report.Items.Count);
        Assert.Equal("d2", report.Items[0].Did);
        Assert.Equal(95, report.Items[0].SharePercent, 1);
        Assert.Equal("d1", report.Items[1].Did);
        Assert.Equal(5, report.Items[1].SharePercent, 1);
        Assert.Equal("d3", report.Items[2].Did);
        Assert.Equal("待机", report.Items[2].CostText);
    }
}
