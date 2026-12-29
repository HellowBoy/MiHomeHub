// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System.Linq;
using MiHomeHub.Services.Speech;
using Xunit;

namespace MiHomeHub.Tests;

public class LocalAsrModelManagerTests
{
    [Fact]
    public void SpeechEngines_ContainsBothCloudAndLocalEngines_DefaultIsDoubao()
    {
        Assert.Equal(SpeechEngines.DurationKey, SpeechEngines.DefaultKey);
        Assert.Contains(SpeechEngines.All, e => e.Key == SpeechEngines.DurationKey);
        Assert.Contains(SpeechEngines.All, e => e.Key == SpeechEngines.ConcurrentKey);
        Assert.Contains(SpeechEngines.All, e => e.Key == SpeechEngines.LocalParaformerKey);
        Assert.Contains(SpeechEngines.All, e => e.Key == SpeechEngines.LocalSenseVoiceKey);
    }

    [Fact]
    public void LocalAsrModels_AllHaveValidHttpsDownloadUrlsAndRequiredFiles()
    {
        Assert.Equal(2, LocalAsrModelManager.Models.Count);
        foreach (var model in LocalAsrModelManager.Models)
        {
            Assert.True(LocalAsrModelManager.IsLocalEngine(model.EngineKey));
            Assert.StartsWith("https://", model.DownloadUrl);
            Assert.NotEmpty(model.RequiredFiles);
            Assert.Contains("tokens.txt", model.RequiredFiles);
        }

        Assert.False(LocalAsrModelManager.IsLocalEngine(SpeechEngines.DurationKey));
        Assert.False(LocalAsrModelManager.IsLocalEngine(SpeechEngines.ConcurrentKey));
    }

    [Fact]
    public void SpeechConfig_LocalEngine_DoesNotRequireToken()
    {
        var cloud = new SpeechConfig { Engine = SpeechEngines.DurationKey, Token = "" };
        Assert.False(cloud.IsLocal);
        Assert.False(cloud.IsConfigured);

        var local = new SpeechConfig { Engine = SpeechEngines.LocalSenseVoiceKey, Token = "" };
        Assert.True(local.IsLocal);
        // 是否已配置只取决于模型是否已下载，不依赖 Token
        Assert.Equal(LocalAsrModelManager.IsInstalled(SpeechEngines.LocalSenseVoiceKey), local.IsConfigured);
    }
}
