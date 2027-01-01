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
}
