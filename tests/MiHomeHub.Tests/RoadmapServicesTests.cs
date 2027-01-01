// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Text;
using System.Text.Json;
using MiHomeHub.Services;
using Xunit;

namespace MiHomeHub.Tests;

public sealed class RoadmapServicesTests
{
    [Fact]
    public void LanMiotClient_HelloPacketAndEncryptionRoundTrip()
    {
        var hello = LanMiotClient.BuildHelloPacket();
        Assert.Equal(32, hello.Length);
        Assert.Equal(0x21, hello[0]);
        Assert.Equal(0x31, hello[1]);

        var tokenHex = "0123456789abcdef0123456789abcdef";
        Assert.True(LanMiotClient.TryValidate("192.168.1.50", tokenHex, out _, out var token));
        Assert.False(LanMiotClient.TryValidate("not-an-ip", tokenHex, out _, out _));
        Assert.False(LanMiotClient.TryValidate("192.168.1.50", "00000000000000000000000000000000", out _, out _));

        var json = "{\"id\":1,\"result\":[{\"code\":0}]}";
        var packet = LanMiotClient.BuildEncryptedPacket(token, 0x12345678, 0x00000064, Encoding.UTF8.GetBytes(json));
        Assert.True(LanMiotClient.TryReadHeader(packet, out var devId, out var devTs));
        Assert.Equal(0x12345678u, devId);
        Assert.Equal(0x00000064u, devTs);

        var decrypted = LanMiotClient.DecryptPacketPayload(packet, token);
        Assert.Equal(json, decrypted);
    }

    [Fact]
    public void UiPresetCatalog_ContainsValidUniquePresets()
    {
        Assert.True(UiPresetCatalog.All.Count >= 4);
        foreach (var preset in UiPresetCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(preset.Id));
            Assert.False(string.IsNullOrWhiteSpace(preset.Title));
            Assert.StartsWith("#", preset.AccentHex);
            Assert.NotEmpty(preset.VisibleTrendKeys);
            Assert.Equal(preset.Id, UiPresetCatalog.Find(preset.Id)?.Id);
        }
        Assert.Null(UiPresetCatalog.Find("nonexistent-preset"));
    }

    [Fact]
    public void EventBridgeService_FilterAndPayloadSerialization()
    {
        Assert.True(EventBridgeService.MatchesFilter("all", "device.on"));
        Assert.True(EventBridgeService.MatchesFilter("alerts", "alert.leak"));
        Assert.True(EventBridgeService.MatchesFilter("alerts", "offline.detected"));
        Assert.False(EventBridgeService.MatchesFilter("alerts", "scene.run"));
        Assert.True(EventBridgeService.MatchesFilter("device", "device.power"));
        Assert.True(EventBridgeService.MatchesFilter("scene", "scene.executed"));

        var json = EventBridgeService.BuildPayloadJson("device.on", "开灯", "客厅灯已开启", new { did = "d1" });
        using var doc = JsonDocument.Parse(json);
        Assert.Equal("MiHomeHub", doc.RootElement.GetProperty("source").GetString());
        Assert.Equal("device.on", doc.RootElement.GetProperty("event").GetString());
        Assert.Equal("开灯", doc.RootElement.GetProperty("title").GetString());
        Assert.Equal("d1", doc.RootElement.GetProperty("data").GetProperty("did").GetString());
    }
}
