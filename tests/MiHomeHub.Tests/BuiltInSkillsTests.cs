// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System.Linq;
using MiHomeHub.Services;
using Xunit;

namespace MiHomeHub.Tests;

public sealed class BuiltInSkillsTests
{
    [Fact]
    public void BuiltInSkills_ContainsAll8UniqueValidSkills()
    {
        Assert.Equal(8, BuiltInSkills.All.Count);
        Assert.Equal(8, BuiltInSkills.All.Select(s => s.Id).Distinct().Count());
        foreach (var skill in BuiltInSkills.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(skill.Id));
            Assert.False(string.IsNullOrWhiteSpace(skill.Name));
            Assert.False(string.IsNullOrWhiteSpace(skill.Description));
            Assert.False(string.IsNullOrWhiteSpace(skill.Body));
            Assert.True(skill.Enabled);
            Assert.Equal("builtin", skill.Source);
            Assert.True(BuiltInSkills.TryFind(skill.Id, out var found));
            Assert.Equal(skill.Id, found.Id);
        }
    }

    [Fact]
    public void AiSkillStore_ExposesBuiltInSkillsByDefault()
    {
        Assert.True(AiSkillStore.TryFind("home-health-check", out var health));
        Assert.Equal("全屋健康体检", health.Name);
        Assert.True(AiSkillStore.TryFind("mcp-onboarding", out var mcp));
        Assert.Contains("127.0.0.1", mcp.Body);
    }
}
