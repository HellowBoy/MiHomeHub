// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using MiHomeHub.Models;
using MiHomeHub.ViewModels;
using Xunit;

namespace MiHomeHub.Tests;

public sealed class DeviceTypeRankTests
{
    [Fact]
    public void MatchesRequestedGlobalOrder()
    {
        var gateway = new MijiaDevice { Did = "1", Name = "网关", Model = "xiaomi.gateway.hub1" };
        var speaker = new MijiaDevice { Did = "2", Name = "音箱", Model = "xiaomi.wifispeaker.lx06" };
        var camera = new MijiaDevice { Did = "3", Name = "摄像头", Model = "isa.camera.hlc7" };
        var ac = new MijiaDevice { Did = "4", Name = "空调", Model = "xiaomi.aircondition.c1" };
        var other = new MijiaDevice { Did = "6", Name = "香薰机", Model = "xiaomi.diffuser.v1" };
        var curtain = new MijiaDevice { Did = "7", Name = "窗帘", Model = "lumi.curtain.v1" };
        var sensor = new MijiaDevice { Did = "8", Name = "人体传感器", Model = "lumi.sensor_motion.v2" };
        var waterGuard = new MijiaDevice { Did = "8b", Name = "小米水浸卫士2", Model = "xiaomi.flood.bmgl01" };
        var smokeGuard = new MijiaDevice { Did = "8c", Name = "烟感卫士", Model = "xiaomi.smoke.jtyj" };
        var gasGuard = new MijiaDevice { Did = "8d", Name = "天然气卫士", Model = "xiaomi.gas.jt01" };
        var light = new MijiaDevice { Did = "9", Name = "吸顶灯", Model = "yeelink.light.ceiling1" };
        var markedLightSwitch = new MijiaDevice { Did = "10", Name = "多键灯控", Model = "lumi.switch.b2lc04" };
        markedLightSwitch.Channels.Add(new SwitchChannelState { IsMarkedLight = true });
        var sw = new MijiaDevice { Did = "11", Name = "开关", Model = "lumi.switch.b2lc04" };
        var socket = new MijiaDevice { Did = "12", Name = "插座", Model = "chuangmi.plug.m3" };

        Assert.Equal(0, MainViewModel.DeviceTypeRank(gateway));
        Assert.Equal(1, MainViewModel.DeviceTypeRank(speaker));
        Assert.Equal(2, MainViewModel.DeviceTypeRank(camera));
        Assert.Equal(3, MainViewModel.DeviceTypeRank(ac));
        Assert.Equal(5, MainViewModel.DeviceTypeRank(other));
        Assert.Equal(6, MainViewModel.DeviceTypeRank(curtain));
        Assert.Equal(7, MainViewModel.DeviceTypeRank(sensor));
        Assert.Equal(7, MainViewModel.DeviceTypeRank(waterGuard));
        Assert.Equal(7, MainViewModel.DeviceTypeRank(smokeGuard));
        Assert.Equal(7, MainViewModel.DeviceTypeRank(gasGuard));
        Assert.Equal(8, MainViewModel.DeviceTypeRank(light));
        Assert.Equal(8, MainViewModel.DeviceTypeRank(markedLightSwitch));
        Assert.Equal(9, MainViewModel.DeviceTypeRank(sw));
        Assert.Equal(9, MainViewModel.DeviceTypeRank(socket));
    }
}
