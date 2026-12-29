// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using MiHomeHub.Services;
using Xunit;

namespace MiHomeHub.Tests;

public class DeveloperModePasswordTests
{
    [Fact]
    public void DefaultPassword_MatchesExpected()
    {
        Assert.Equal("admin", AppSettingsStore.DefaultDeveloperModePassword);
        Assert.True(AppSettingsStore.VerifyDeveloperModePassword("admin"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("123456")]
    [InlineData("13778296851")]
    [InlineData(" admin ")]
    [InlineData("ADMIN")]
    public void WrongPassword_IsRejected(string? input)
    {
        Assert.False(AppSettingsStore.VerifyDeveloperModePassword(input));
    }
}
