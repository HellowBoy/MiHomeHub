// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using MiHomeHub.ViewModels;
using Xunit;

namespace MiHomeHub.Tests;

public class OnboardingTests
{
    [Fact]
    public void OnboardingSteps_AreCompleteAndWellFormed()
    {
        var steps = MainViewModel.OnboardingSteps;
        Assert.True(steps.Count >= 5);
        foreach (var step in steps)
        {
            Assert.False(string.IsNullOrWhiteSpace(step.Title));
            Assert.False(string.IsNullOrWhiteSpace(step.Subtitle));
            Assert.False(string.IsNullOrWhiteSpace(step.IconKey));
            Assert.False(string.IsNullOrWhiteSpace(step.BadgeBrushKey));
            Assert.False(string.IsNullOrWhiteSpace(step.AccentBrushKey));
            Assert.False(string.IsNullOrWhiteSpace(step.TargetName));
            Assert.NotEmpty(step.Tips);
            foreach (var tip in step.Tips)
            {
                Assert.False(string.IsNullOrWhiteSpace(tip.Title));
                Assert.False(string.IsNullOrWhiteSpace(tip.Detail));
            }
        }
    }
}
