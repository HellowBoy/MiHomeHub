// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using MiHomeHub.Controls;
using MiHomeHub.Models;
using MiHomeHub.Services;
using Xunit;

namespace MiHomeHub.Tests;

public class CurtainStyleTests
{
    [Theory]
    [InlineData(CurtainStyle.DoubleOpen, "double")]
    [InlineData(CurtainStyle.SingleLeft, "single-left")]
    [InlineData(CurtainStyle.SingleRight, "single-right")]
    [InlineData(CurtainStyle.Roller, "roller")]
    [InlineData(CurtainStyle.Venetian, "venetian")]
    [InlineData(CurtainStyle.Dream, "dream")]
    public void StyleKeys_RoundTrip(CurtainStyle style, string expectedKey)
    {
        Assert.Equal(expectedKey, CurtainStyleKeys.ToKey(style));
        Assert.Equal(style, CurtainStyleKeys.Parse(expectedKey));
        Assert.Equal(style, CurtainStyleKeys.Parse(expectedKey.ToUpperInvariant()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    [InlineData("   ")]
    public void Parse_InvalidOrEmpty_DefaultsToDoubleOpen(string? raw)
    {
        Assert.Equal(CurtainStyle.DoubleOpen, CurtainStyleKeys.Parse(raw));
    }

    [Fact]
    public void Device_CurtainStyleFlags_ReflectStyleKey()
    {
        var d = new MijiaDevice { Did = "test-curtain-flags" };
        Assert.Equal(CurtainStyle.DoubleOpen, d.CurtainStyle);
        Assert.True(d.IsCurtainDoubleOpen);
        Assert.False(d.IsCurtainRoller);

        d.CurtainStyleKey = CurtainStyleKeys.Roller;
        Assert.Equal(CurtainStyle.Roller, d.CurtainStyle);
        Assert.False(d.IsCurtainDoubleOpen);
        Assert.True(d.IsCurtainRoller);

        d.CurtainStyleKey = CurtainStyleKeys.Dream;
        Assert.Equal(CurtainStyle.Dream, d.CurtainStyle);
        Assert.True(d.IsCurtainDream);
        Assert.False(d.IsCurtainRoller);
    }

    [Fact]
    public void AppSettingsStore_GetSetCurtainStyle_PersistsAndResetsDefault()
    {
        var did = "unit-test-curtain-style-" + Guid.NewGuid().ToString("N");
        try
        {
            Assert.Equal(CurtainStyleKeys.DoubleOpen, AppSettingsStore.GetCurtainStyle(did));

            AppSettingsStore.SetCurtainStyle(did, CurtainStyleKeys.Venetian);
            Assert.Equal(CurtainStyleKeys.Venetian, AppSettingsStore.GetCurtainStyle(did));

            AppSettingsStore.SetCurtainStyle(did, "INVALID");
            Assert.Equal(CurtainStyleKeys.DoubleOpen, AppSettingsStore.GetCurtainStyle(did));
        }
        finally
        {
            AppSettingsStore.SetCurtainStyle(did, CurtainStyleKeys.DoubleOpen);
        }
    }
}
