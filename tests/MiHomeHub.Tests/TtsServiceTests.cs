// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Linq;
using MiHomeHub.Services;
using MiHomeHub.Services.Speech;
using Xunit;

namespace MiHomeHub.Tests;

public class TtsServiceTests
{
    [Fact]
    public void CleanForSpeech_StripsMarkdownAndWhitespace()
    {
        var raw = "## 标题\n**明天** `12月31日` 晴，详情见[预报](https://example.com)。\n```js\nconsole.log(1)\n```";
        var cleaned = LocalTtsPlayer.CleanForSpeech(raw);
        Assert.Equal("标题 明天 12月31日 晴，详情见预报。", cleaned);
    }

    [Fact]
    public void CleanForSpeech_EmptyReturnsEmpty()
    {
        Assert.Equal("", LocalTtsPlayer.CleanForSpeech(null));
        Assert.Equal("", LocalTtsPlayer.CleanForSpeech("   "));
        Assert.Equal("", LocalTtsPlayer.CleanForSpeech("```code```"));
    }

    [Fact]
    public void VoiceCatalog_ContainsEdgeAndLocalVoices()
    {
        var voices = TtsVoiceCatalog.GetAllVoices();
        Assert.Contains(voices, v => v.Key == TtsVoiceCatalog.DefaultVoiceKey && v.IsOnline);
        Assert.Contains(voices, v => v.Key == TtsVoiceCatalog.LocalDefaultKey && !v.IsOnline);
        Assert.True(voices.Count(v => v.IsOnline) >= 5);
        if (OperatingSystem.IsWindows())
            Assert.True(voices.Count(v => !v.IsOnline) >= 2);
    }

    [Fact]
    public void VoiceCatalog_PrefixHelpersWork()
    {
        Assert.True(TtsVoiceCatalog.IsEdgeVoice("edge:zh-CN-XiaoxiaoNeural"));
        Assert.False(TtsVoiceCatalog.IsEdgeVoice("local:default"));
        Assert.Equal("zh-CN-XiaoxiaoNeural", TtsVoiceCatalog.ExtractEdgeShortName("edge:zh-CN-XiaoxiaoNeural"));
        Assert.Equal("abc", TtsVoiceCatalog.ExtractLocalTokenId("local:abc"));
    }

    [Fact]
    public void AppSettingsStore_ClampsAutoSpeakVolumeAndVoice()
    {
        var origVol = AppSettingsStore.AiFloatAutoSpeakVolume;
        var origVoice = AppSettingsStore.AiFloatAutoSpeakVoice;
        try
        {
            AppSettingsStore.SetAiFloatAutoSpeakVolume(-10);
            Assert.Equal(0, AppSettingsStore.AiFloatAutoSpeakVolume);
            AppSettingsStore.SetAiFloatAutoSpeakVolume(150);
            Assert.Equal(100, AppSettingsStore.AiFloatAutoSpeakVolume);
            AppSettingsStore.SetAiFloatAutoSpeakVolume(65);
            Assert.Equal(65, AppSettingsStore.AiFloatAutoSpeakVolume);

            AppSettingsStore.SetAiFloatAutoSpeakVoice("   ");
            Assert.Equal(TtsVoiceCatalog.DefaultVoiceKey, AppSettingsStore.AiFloatAutoSpeakVoice);
            AppSettingsStore.SetAiFloatAutoSpeakVoice("edge:zh-CN-YunxiNeural");
            Assert.Equal("edge:zh-CN-YunxiNeural", AppSettingsStore.AiFloatAutoSpeakVoice);
        }
        finally
        {
            AppSettingsStore.SetAiFloatAutoSpeakVolume(origVol);
            AppSettingsStore.SetAiFloatAutoSpeakVoice(origVoice);
        }
    }

    [Fact]
    public void EdgeTtsDrm_GenerateSecMsGecV2_MatchesReferenceVector()
    {
        var token = EdgeTtsDrm.GenerateSecMsGecV2(1700000000);
        Assert.Equal("2CD23A2CA0B2595A-F3C846C370E05F9CC83ACC5F995C5F5D87A4D0F14CE8936A0F902E64099E38A2", token);
    }
}
