// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using MiHomeHub.Controls;
using Xunit;

namespace MiHomeHub.Tests;

public sealed class DeviceVisualMathTests
{
    [Fact]
    public void AirerVisual_ClampsAndStepsSmoothly()
    {
        Assert.Equal(0.0, AirerVisual.ClampPos(-15));
        Assert.Equal(100.0, AirerVisual.ClampPos(145));
        Assert.Equal(100.0, AirerVisual.ClampPos(double.NaN));

        // 3s 满程 => 1.5s 应移动约 50%
        var mid = AirerVisual.StepPosition(0, 100, dtSeconds: 1.5, travelSeconds: 3.0);
        Assert.Equal(50.0, mid, 1);

        // 超过目标直接吸附到 target
        var end = AirerVisual.StepPosition(90, 100, dtSeconds: 1.0, travelSeconds: 3.0);
        Assert.Equal(100.0, end, 3);
    }

    [Fact]
    public void ValveVisual_AngleMapsClosedTo90AndOpenTo0()
    {
        Assert.Equal(90.0, ValveVisual.HandleAngleDegrees(0.0), 2);
        Assert.Equal(45.0, ValveVisual.HandleAngleDegrees(0.5), 2);
        Assert.Equal(0.0, ValveVisual.HandleAngleDegrees(1.0), 2);
        Assert.Equal(90.0, ValveVisual.HandleAngleDegrees(-1.0), 2);
        Assert.Equal(0.0, ValveVisual.HandleAngleDegrees(2.0), 2);
    }

    [Fact]
    public void LightGlowVisual_KelvinInterpolatesWarmToCool()
    {
        var warm = LightGlowVisual.ColorFromKelvin(2700);
        var neutral = LightGlowVisual.ColorFromKelvin(4600);
        var cool = LightGlowVisual.ColorFromKelvin(6500);

        Assert.True(warm.R > warm.B);
        Assert.True(cool.B > cool.R);
        Assert.True(neutral.G > warm.G);
    }

    [Fact]
    public void AcVisual_AirflowColorMatchesModeAndTemperature()
    {
        var heat = AcVisual.AirflowColor("制热", 22);
        var cool = AcVisual.AirflowColor("制冷", 26);
        var dry = AcVisual.AirflowColor("除湿", 24);
        var fallbackWarm = AcVisual.AirflowColor(null, 28);
        var fallbackCool = AcVisual.AirflowColor(null, 22);

        Assert.True(heat.R > heat.B);
        Assert.True(cool.B > cool.R);
        Assert.True(dry.G > dry.R);
        Assert.Equal(heat, fallbackWarm);
        Assert.Equal(cool, fallbackCool);
    }

    [Fact]
    public void SpeakerVisual_BarLevelStaysBoundedAndScalesWithVolume()
    {
        var low = SpeakerVisual.BarLevel(0, 1.0, 0);
        var high = SpeakerVisual.BarLevel(0, 1.0, 100);

        Assert.InRange(low, 0.15, 1.0);
        Assert.InRange(high, 0.15, 1.0);
        Assert.True(high >= low);
    }

    [Fact]
    public void SensorVisual_AccentMatchesCategoryAndTriggerState()
    {
        var idle = SensorVisual.AccentForKind("人体传感器", false);
        var water = SensorVisual.AccentForKind("水浸卫士", true);
        var smoke = SensorVisual.AccentForKind("烟感报警器", true);
        var door = SensorVisual.AccentForKind("门窗传感器", true);
        var motion = SensorVisual.AccentForKind("人体传感器", true);

        Assert.NotEqual(idle, motion);
        Assert.True(water.B > water.R);
        Assert.True(smoke.R > smoke.B);
        Assert.True(door.R > door.B);
        Assert.True(motion.G > motion.R);
    }

    [Fact]
    public void FanVisual_AngularVelocityClampsAndScalesWithSpeed()
    {
        Assert.Equal(0.0, FanVisual.AngularVelocityDegPerSec(-0.5), 2);
        Assert.Equal(270.0, FanVisual.AngularVelocityDegPerSec(0.5), 2);
        Assert.Equal(540.0, FanVisual.AngularVelocityDegPerSec(1.5), 2);
    }

    [Fact]
    public void LockVisual_ShackleLiftMapsLockedToZeroAndUnlockedToMax()
    {
        Assert.Equal(0.0, LockVisual.ShackleLiftPx(0.0), 2);
        Assert.Equal(7.0, LockVisual.ShackleLiftPx(0.5), 2);
        Assert.Equal(14.0, LockVisual.ShackleLiftPx(1.0), 2);
        Assert.Equal(0.0, LockVisual.ShackleLiftPx(-0.5), 2);
        Assert.Equal(14.0, LockVisual.ShackleLiftPx(2.0), 2);
    }

    [Fact]
    public void ThermostatVisual_TempFractionAndAccent()
    {
        Assert.Equal(0.0, ThermostatVisual.TempFraction(5.0), 2);
        Assert.Equal(0.5, ThermostatVisual.TempFraction(20.0), 2);
        Assert.Equal(1.0, ThermostatVisual.TempFraction(35.0), 2);

        var cold = ThermostatVisual.AccentForTemp(17.0, true);
        var comfy = ThermostatVisual.AccentForTemp(22.0, true);
        var warm = ThermostatVisual.AccentForTemp(28.0, true);
        var off = ThermostatVisual.AccentForTemp(28.0, false);

        Assert.True(cold.B > cold.R);
        Assert.True(comfy.G > comfy.R);
        Assert.True(warm.R > warm.B);
        Assert.NotEqual(warm, off);

        var dry = ThermostatVisual.AccentForMode("除湿", 17.0, true);
        var heat = ThermostatVisual.AccentForMode("制热", 17.0, true);
        Assert.True(dry.G > dry.R);
        Assert.True(heat.R > heat.B);
    }

    [Fact]
    public void SensorVisual_TempHumidityAndLightHaveDistinctColors()
    {
        var temp = SensorVisual.AccentForKind("温湿度传感器", false);
        var light = SensorVisual.AccentForKind("光照度传感器", false);
        Assert.True(temp.B > temp.R);
        Assert.True(light.R > light.B);
    }

    [Fact]
    public void PcBootVisual_BootProgressClampsCleanly()
    {
        Assert.Equal(0.0, PcBootVisual.BootProgress(-0.5), 3);
        Assert.Equal(0.5, PcBootVisual.BootProgress(0.8, 1.6), 3);
        Assert.Equal(1.0, PcBootVisual.BootProgress(3.0, 1.6), 3);
        Assert.Equal(1.0, PcBootVisual.BootProgress(double.NaN, 1.6), 3);
    }

    [Theory]
    [InlineData("电脑", "cddz.plug.pc04m", true)]
    [InlineData("主机", "yutai.plug.jdls1", true)]
    [InlineData("我的开机卡", "custom.switch.v1", true)]
    [InlineData("展柜电源", "yutai.plug.jdls1", false)]
    public void MijiaDevice_IsPcBootCard_MatchesExpectedDevices(string name, string model, bool expected)
    {
        var dev = new MiHomeHub.Models.MijiaDevice { Name = name, Model = model };
        Assert.Equal(expected, dev.IsPcBootCard);
        if (expected) Assert.False(dev.IsSmartPlugDevice);
    }
}
