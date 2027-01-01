// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Generic;
using System.Linq;
using MiHomeHub.Models;
using MiHomeHub.Services;
using Xunit;

namespace MiHomeHub.Tests;

public sealed class SceneHealthAnalyzerTests
{
    private static MijiaDevice Device(string did, string name, bool online = true) => new()
    {
        Did = did,
        Name = name,
        IsOnline = online,
        Model = "test.model"
    };

    private static MijiaScene Scene(
        string id,
        string name,
        bool isAutomation = false,
        bool enable = true,
        List<SceneTrigger>? triggers = null,
        List<SceneActionItem>? actions = null,
        List<SceneTrigger>? conditions = null,
        List<SceneActionItem>? elseActions = null)
    {
        return new MijiaScene
        {
            SceneId = id,
            Name = name,
            IsAutomation = isAutomation,
            Enable = enable,
            Trigger = triggers != null ? new SceneTriggerGroup { Triggers = triggers } : null,
            Action = actions != null ? new SceneActionGroup { Actions = actions } : null,
            Condition = conditions != null ? new SceneConditionGroup { Conditions = conditions } : null,
            ElseAction = elseActions != null ? new SceneActionGroup { Actions = elseActions } : null
        };
    }

    private static SceneActionItem DeviceAction(string did, string deviceName = "灯") => new()
    {
        Type = 0,
        Payload = new SceneActionPayload { Did = did, DeviceName = deviceName }
    };

    private static SceneActionItem JumpAction(string sceneId) => new()
    {
        Type = 2,
        Payload = new SceneActionPayload { SceneId = sceneId }
    };

    private static SceneTrigger DeviceTrigger(string did, string deviceName = "开关") => new()
    {
        Src = "device",
        Extra = new SceneTriggerExtra { Did = did, DeviceName = deviceName }
    };

    [Fact]
    public void Analyze_HealthyScenesAndAutomations_ReportsZeroIssues()
    {
        var devices = new[] { Device("d1", "客厅灯", true), Device("d2", "门磁", true) };
        var scenes = new[]
        {
            Scene("s1", "晚安", isAutomation: false, actions: new() { DeviceAction("d1", "客厅灯") }),
            Scene("a1", "开门开灯", isAutomation: true, enable: true,
                triggers: new() { DeviceTrigger("d2", "门磁") },
                actions: new() { DeviceAction("d1", "客厅灯") })
        };

        var report = SceneHealthAnalyzer.Analyze(scenes, devices);

        Assert.Equal(1, report.TotalScenes);
        Assert.Equal(1, report.TotalAutomations);
        Assert.Equal(2, report.HealthyCount);
        Assert.Empty(report.Issues);
    }

    [Fact]
    public void Analyze_MissingAndOfflineDevices_DetectedAcrossTriggerActionAndElse()
    {
        var devices = new[] { Device("d_offline", "阳台灯", online: false), Device("d_ok", "客厅灯", online: true) };
        var scenes = new[]
        {
            Scene("a1", "综合测试", isAutomation: true,
                triggers: new() { DeviceTrigger("d_missing_t", "旧门磁") },
                actions: new() { DeviceAction("d_offline", "阳台灯"), JumpAction("s_other") },
                elseActions: new() { DeviceAction("d_missing_e", "旧插座") })
        };

        var report = SceneHealthAnalyzer.Analyze(scenes, devices);

        var missing = Assert.Single(report.Issues, i => i.Kind == SceneHealthKind.MissingDevice);
        Assert.Equal(SceneHealthSeverity.Error, missing.Severity);
        Assert.Contains("d_missing_t", missing.AffectedDids);
        Assert.Contains("d_missing_e", missing.AffectedDids);

        var offline = Assert.Single(report.Issues, i => i.Kind == SceneHealthKind.OfflineDevice);
        Assert.Equal(SceneHealthSeverity.Warning, offline.Severity);
        Assert.Contains("d_offline", offline.AffectedDids);
    }

    [Fact]
    public void Analyze_EmptyAction_MissingTrigger_DisabledAndDuplicates()
    {
        var devices = new[] { Device("d1", "客厅灯", true) };
        var scenes = new[]
        {
            Scene("s1", "关灯", isAutomation: false, actions: new()),
            Scene("s2", "关灯", isAutomation: false, actions: new() { DeviceAction("d1") }),
            Scene("a1", "无人自动化", isAutomation: true, enable: false,
                triggers: new(),
                actions: new() { DeviceAction("d1") })
        };

        var report = SceneHealthAnalyzer.Analyze(scenes, devices);

        Assert.Contains(report.Issues, i => i.Kind == SceneHealthKind.EmptyAction && i.Scene.SceneId == "s1");
        Assert.Contains(report.Issues, i => i.Kind == SceneHealthKind.MissingTrigger && i.Scene.SceneId == "a1");
        Assert.Contains(report.Issues, i => i.Kind == SceneHealthKind.DisabledAutomation && i.Scene.SceneId == "a1");
        Assert.Equal(2, report.Issues.Count(i => i.Kind == SceneHealthKind.DuplicateName));
        Assert.DoesNotContain(report.Issues, i => i.Kind == SceneHealthKind.MissingTrigger && !i.Scene.IsAutomation);
    }

    [Fact]
    public void Analyze_MatchesSubChannelDidToParentDevice()
    {
        var devices = new[] { Device("12345", "双开开关", online: true) };
        var scenes = new[]
        {
            Scene("s1", "开右路", actions: new() { DeviceAction("12345.s2", "右路灯") })
        };

        var report = SceneHealthAnalyzer.Analyze(scenes, devices);

        Assert.Empty(report.Issues);
    }

    [Fact]
    public void Analyze_SortsBySeverityAndBuildsTextReport()
    {
        var devices = new[] { Device("d_off", "灯", online: false) };
        var scenes = new[]
        {
            Scene("a1", "停用项", isAutomation: true, enable: false,
                triggers: new() { DeviceTrigger("d_off") },
                actions: new() { DeviceAction("d_gone") })
        };

        var report = SceneHealthAnalyzer.Analyze(scenes, devices);

        Assert.Equal(SceneHealthSeverity.Error, report.Issues.First().Severity);
        Assert.Equal(SceneHealthSeverity.Info, report.Issues.Last().Severity);
        var text = report.BuildTextReport();
        Assert.Contains("健康体检报告", text);
        Assert.Contains("停用项", text);
    }
}
