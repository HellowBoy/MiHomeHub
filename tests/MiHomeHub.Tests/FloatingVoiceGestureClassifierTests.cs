// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using MiHomeHub.Services;
using Xunit;

namespace MiHomeHub.Tests;

public class FloatingVoiceGestureClassifierTests
{
    [Theory]
    [InlineData(0, 0, FloatVoiceGesture.None)]
    [InlineData(5, -5, FloatVoiceGesture.None)]
    [InlineData(-10, 10, FloatVoiceGesture.None)]
    [InlineData(0, -15.9, FloatVoiceGesture.None)]
    public void InsideDeadZone_ReturnsNone(double dx, double dy, FloatVoiceGesture expected)
    {
        Assert.Equal(expected, FloatingVoiceGestureClassifier.Classify(dx, dy));
    }

    [Theory]
    [InlineData(0, -24, FloatVoiceGesture.SendToAi)]
    [InlineData(10, -20, FloatVoiceGesture.SendToAi)]
    [InlineData(-15, -20, FloatVoiceGesture.SendToAi)]
    [InlineData(20, -20, FloatVoiceGesture.SendToAi)] // 45° 对角边界归上下扇区
    public void UpperQuadrant_ReturnsSendToAi(double dx, double dy, FloatVoiceGesture expected)
    {
        Assert.Equal(expected, FloatingVoiceGestureClassifier.Classify(dx, dy));
    }

    [Theory]
    [InlineData(0, 24, FloatVoiceGesture.SendToSpeaker)]
    [InlineData(10, 20, FloatVoiceGesture.SendToSpeaker)]
    [InlineData(-15, 20, FloatVoiceGesture.SendToSpeaker)]
    [InlineData(-20, 20, FloatVoiceGesture.SendToSpeaker)] // 45° 对角边界归上下扇区
    public void LowerQuadrant_ReturnsSendToSpeaker(double dx, double dy, FloatVoiceGesture expected)
    {
        Assert.Equal(expected, FloatingVoiceGestureClassifier.Classify(dx, dy));
    }

    [Theory]
    [InlineData(24, 0, FloatVoiceGesture.Cancel)]
    [InlineData(-24, 0, FloatVoiceGesture.Cancel)]
    [InlineData(25, -10, FloatVoiceGesture.Cancel)]
    [InlineData(-25, 10, FloatVoiceGesture.Cancel)]
    public void LeftRightQuadrants_ReturnCancel(double dx, double dy, FloatVoiceGesture expected)
    {
        Assert.Equal(expected, FloatingVoiceGestureClassifier.Classify(dx, dy));
    }
}
