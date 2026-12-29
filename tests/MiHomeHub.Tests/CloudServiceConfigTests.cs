// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using MiHomeHub.Services;
using MiHomeHub.ViewModels;
using Xunit;

namespace MiHomeHub.Tests;

public class CloudServiceConfigTests
{
    [Fact]
    public void CreateDefaults_ContainsOfficialRepoAndPluginUrls()
    {
        var defaults = CloudServiceConfigStore.CreateDefaults();

        Assert.Equal("https://github.com/Feiyudevs/MiHomeHub", defaults.UpdateRepoBase);
        Assert.Equal("https://cdn.jsdelivr.net/gh/Feiyudevs/MiHomeHub@main/update.json", defaults.UpdateMirrorUrl);
        Assert.Equal("https://raw.githubusercontent.com/Feiyudevs/MiHomeHub-Plugins/main/index.json", defaults.PluginIndexRawUrl);
        Assert.Equal("https://cdn.jsdelivr.net/gh/Feiyudevs/MiHomeHub-Plugins@main/index.json", defaults.PluginIndexMirrorUrl);
    }

    [Fact]
    public void IsValidHttpUrl_AcceptsHttpAndHttpsOnly()
    {
        Assert.True(CloudServiceSettingsVm.IsValidHttpUrl("https://api.feiyux.cn/api"));
        Assert.True(CloudServiceSettingsVm.IsValidHttpUrl("http://127.0.0.1:8080/api"));
        Assert.False(CloudServiceSettingsVm.IsValidHttpUrl("ftp://example.com"));
        Assert.False(CloudServiceSettingsVm.IsValidHttpUrl("not-a-url"));
        Assert.False(CloudServiceSettingsVm.IsValidHttpUrl(""));
    }
}
