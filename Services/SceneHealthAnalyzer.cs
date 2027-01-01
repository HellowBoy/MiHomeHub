// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using MiHomeHub.Models;

namespace MiHomeHub.Services;

public enum SceneHealthSeverity
{
    Error = 0,
    Warning = 1,
    Info = 2
}

public enum SceneHealthKind
{
    MissingDevice,
    OfflineDevice,
    EmptyAction,
    MissingTrigger,
    DisabledAutomation,
    DuplicateName
}

public sealed class SceneHealthIssue
{
    public required SceneHealthSeverity Severity { get; init; }
    public required SceneHealthKind Kind { get; init; }
    public required MijiaScene Scene { get; init; }
    public required string Title { get; init; }
    public required string Detail { get; init; }
    public IReadOnlyList<string> AffectedDids { get; init; } = Array.Empty<string>();

    public string SceneName => string.IsNullOrWhiteSpace(Scene.Name) ? "未命名" : Scene.Name;
    public string SceneTypeLabel => Scene.IsAutomation ? "自动化" : "场景";

    public string SeverityLabel => Severity switch
    {
        SceneHealthSeverity.Error => "严重",
        SceneHealthSeverity.Warning => "警告",
        _ => "提示"
    };

    public string KindLabel => Kind switch
    {
        SceneHealthKind.MissingDevice => "设备缺失",
        SceneHealthKind.OfflineDevice => "设备离线",
        SceneHealthKind.EmptyAction => "无动作",
        SceneHealthKind.MissingTrigger => "无触发条件",
        SceneHealthKind.DisabledAutomation => "已停用",
        SceneHealthKind.DuplicateName => "重名",
        _ => "异常"
    };

    public bool IsError => Severity == SceneHealthSeverity.Error;
    public bool IsWarning => Severity == SceneHealthSeverity.Warning;
    public bool IsInfo => Severity == SceneHealthSeverity.Info;
}

public sealed class SceneHealthReport
{
    public int TotalScenes { get; init; }
    public int TotalAutomations { get; init; }
    public int HealthyCount { get; init; }
    public int ErrorCount { get; init; }
    public int WarningCount { get; init; }
    public int InfoCount { get; init; }
    public IReadOnlyList<SceneHealthIssue> Issues { get; init; } = Array.Empty<SceneHealthIssue>();

    public int TotalItems => TotalScenes + TotalAutomations;

    public string BuildTextReport()
    {
        var sb = new StringBuilder();
        sb.AppendLine($"MiHomeHub 场景与自动化健康体检报告 ({DateTime.Now:yyyy-MM-dd HH:mm})");
        sb.AppendLine($"共检查 {TotalScenes} 个场景、{TotalAutomations} 条自动化；健康 {HealthyCount} 项。");
        sb.AppendLine($"问题汇总：严重 {ErrorCount} 项 · 警告 {WarningCount} 项 · 提示 {InfoCount} 项");
        if (Issues.Count == 0)
        {
            sb.AppendLine("未发现任何问题。");
            return sb.ToString();
        }

        sb.AppendLine();
        foreach (var issue in Issues)
        {
            sb.AppendLine($"[{issue.SeverityLabel}][{issue.KindLabel}] {issue.SceneTypeLabel}「{issue.SceneName}」：{issue.Detail}");
        }
        return sb.ToString();
    }
}

/// <summary>
/// 场景与自动化健康体检分析器（纯函数，无 UI 依赖）：
/// 扫描失效设备引用、离线设备引用、空动作、无触发条件、已停用自动化和重名条目。
/// </summary>
public static class SceneHealthAnalyzer
{
    public static SceneHealthReport Analyze(
        IReadOnlyList<MijiaScene> scenes,
        IReadOnlyList<MijiaDevice> devices)
    {
        var byExactDid = new Dictionary<string, MijiaDevice>(StringComparer.Ordinal);
        var byBaseDid = new Dictionary<string, MijiaDevice>(StringComparer.Ordinal);

        foreach (var d in devices)
        {
            if (string.IsNullOrWhiteSpace(d.Did)) continue;
            byExactDid[d.Did] = d;
            var bd = BaseDid(d.Did);
            if (!byBaseDid.ContainsKey(bd))
                byBaseDid[bd] = d;
        }

        MijiaDevice? FindDevice(string did)
        {
            if (byExactDid.TryGetValue(did, out var exact)) return exact;
            if (byBaseDid.TryGetValue(BaseDid(did), out var baseMatch)) return baseMatch;
            return null;
        }

        var issues = new List<SceneHealthIssue>();
        var totalScenes = 0;
        var totalAutomations = 0;

        // 统计重名（按 手动场景 / 自动化 分别计数）
        var nameCounts = new Dictionary<(bool IsAuto, string Name), int>();
        foreach (var s in scenes)
        {
            if (s.IsAutomation) totalAutomations++;
            else totalScenes++;

            var trimmed = (s.Name ?? "").Trim();
            if (trimmed.Length == 0) continue;
            var key = (s.IsAutomation, trimmed);
            nameCounts[key] = nameCounts.TryGetValue(key, out var c) ? c + 1 : 1;
        }

        var problematicIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var scene in scenes)
        {
            var sceneKey = string.IsNullOrWhiteSpace(scene.SceneId) ? scene.Name : scene.SceneId;
            var hasIssue = false;

            // 1. 空动作
            if (scene.Actions.Count == 0)
            {
                issues.Add(new SceneHealthIssue
                {
                    Severity = SceneHealthSeverity.Error,
                    Kind = SceneHealthKind.EmptyAction,
                    Scene = scene,
                    Title = "未配置任何执行动作",
                    Detail = "当前没有任何动作，执行或触发时不会产生效果。"
                });
                hasIssue = true;
            }

            // 2. 自动化无触发条件
            if (scene.IsAutomation && scene.Triggers.Count == 0)
            {
                issues.Add(new SceneHealthIssue
                {
                    Severity = SceneHealthSeverity.Warning,
                    Kind = SceneHealthKind.MissingTrigger,
                    Scene = scene,
                    Title = "自动化缺少触发条件",
                    Detail = "未检测到有效触发条件，该自动化可能无法自动执行。"
                });
                hasIssue = true;
            }

            // 3. 收集引用的设备 did（触发 / 条件 / 动作）
            var refs = CollectDeviceRefs(scene);
            var missingDids = new List<string>();
            var missingLabels = new List<string>();
            var offlineDids = new List<string>();
            var offlineLabels = new List<string>();

            foreach (var (did, label) in refs)
            {
                var dev = FindDevice(did);
                if (dev == null)
                {
                    if (!missingDids.Contains(did, StringComparer.Ordinal))
                    {
                        missingDids.Add(did);
                        missingLabels.Add(string.IsNullOrWhiteSpace(label) ? did : $"{label} ({did})");
                    }
                }
                else if (!dev.IsOnline)
                {
                    if (!offlineDids.Contains(dev.Did, StringComparer.Ordinal))
                    {
                        offlineDids.Add(dev.Did);
                        offlineLabels.Add(string.IsNullOrWhiteSpace(dev.Name) ? dev.Did : dev.Name);
                    }
                }
            }

            if (missingDids.Count > 0)
            {
                issues.Add(new SceneHealthIssue
                {
                    Severity = SceneHealthSeverity.Error,
                    Kind = SceneHealthKind.MissingDevice,
                    Scene = scene,
                    Title = $"引用了 {missingDids.Count} 台已不存在的设备",
                    Detail = $"失效设备：{FormatPreview(missingLabels)}",
                    AffectedDids = missingDids
                });
                hasIssue = true;
            }

            if (offlineDids.Count > 0)
            {
                issues.Add(new SceneHealthIssue
                {
                    Severity = SceneHealthSeverity.Warning,
                    Kind = SceneHealthKind.OfflineDevice,
                    Scene = scene,
                    Title = $"引用了 {offlineDids.Count} 台当前离线设备",
                    Detail = $"离线设备：{FormatPreview(offlineLabels)}",
                    AffectedDids = offlineDids
                });
                hasIssue = true;
            }

            // 4. 已停用自动化
            if (scene.IsAutomation && !scene.Enable)
            {
                issues.Add(new SceneHealthIssue
                {
                    Severity = SceneHealthSeverity.Info,
                    Kind = SceneHealthKind.DisabledAutomation,
                    Scene = scene,
                    Title = "自动化当前已停用",
                    Detail = "如需恢复运行，请开启该自动化。"
                });
                hasIssue = true;
            }

            // 5. 重名
            var trimmedName = (scene.Name ?? "").Trim();
            if (trimmedName.Length > 0
                && nameCounts.TryGetValue((scene.IsAutomation, trimmedName), out var dupCount)
                && dupCount > 1)
            {
                issues.Add(new SceneHealthIssue
                {
                    Severity = SceneHealthSeverity.Info,
                    Kind = SceneHealthKind.DuplicateName,
                    Scene = scene,
                    Title = $"存在 {dupCount} 条同名{(scene.IsAutomation ? "自动化" : "场景")}",
                    Detail = "重名容易在快捷操作、语音或排查时混淆，建议区分命名。"
                });
                hasIssue = true;
            }

            if (hasIssue && !string.IsNullOrEmpty(sceneKey))
                problematicIds.Add(sceneKey);
        }

        issues.Sort((a, b) =>
        {
            var sev = a.Severity.CompareTo(b.Severity);
            if (sev != 0) return sev;
            var name = string.Compare(a.SceneName, b.SceneName, StringComparison.CurrentCulture);
            if (name != 0) return name;
            return a.Kind.CompareTo(b.Kind);
        });

        var healthy = Math.Max(0, scenes.Count - problematicIds.Count);
        return new SceneHealthReport
        {
            TotalScenes = totalScenes,
            TotalAutomations = totalAutomations,
            HealthyCount = healthy,
            ErrorCount = issues.Count(i => i.Severity == SceneHealthSeverity.Error),
            WarningCount = issues.Count(i => i.Severity == SceneHealthSeverity.Warning),
            InfoCount = issues.Count(i => i.Severity == SceneHealthSeverity.Info),
            Issues = issues
        };
    }

    private static List<(string Did, string Label)> CollectDeviceRefs(MijiaScene scene)
    {
        var list = new List<(string Did, string Label)>();

        foreach (var t in scene.Triggers)
        {
            if (string.Equals(t.Src, "device", StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(t.DeviceDid))
            {
                var label = t.Extra?.DeviceName ?? t.Name;
                list.Add((t.DeviceDid!, label ?? ""));
            }
        }

        if (scene.Condition?.Conditions is { } conds)
        {
            foreach (var c in conds)
            {
                if (!string.IsNullOrWhiteSpace(c.DeviceDid))
                {
                    var label = c.Extra?.DeviceName ?? c.Name;
                    list.Add((c.DeviceDid!, label ?? ""));
                }
            }
        }

        CollectActionRefs(scene.Actions, list);
        if (scene.ElseAction?.Actions is { Count: > 0 } elseActions)
            CollectActionRefs(elseActions, list);

        return list;
    }

    private static void CollectActionRefs(IReadOnlyList<SceneActionItem> actions, List<(string Did, string Label)> list)
    {
        foreach (var a in actions)
        {
            // 跳过「执行另一条场景」
            if (a.Type == 2 || !string.IsNullOrEmpty(a.Payload?.SceneId))
                continue;

            var name = a.Payload?.DeviceName ?? "";
            if (!string.IsNullOrWhiteSpace(a.TargetDid))
                list.Add((a.TargetDid!, name));

            foreach (var w in a.Writes)
            {
                var did = w.Did ?? a.TargetDid;
                if (!string.IsNullOrWhiteSpace(did))
                    list.Add((did!, name));
            }

            foreach (var fd in a.FilterDids)
            {
                if (!string.IsNullOrWhiteSpace(fd))
                    list.Add((fd, name));
            }
        }
    }

    private static string FormatPreview(IReadOnlyList<string> labels)
    {
        if (labels.Count <= 3) return string.Join("、", labels);
        return $"{string.Join("、", labels.Take(3))} 等 {labels.Count} 台";
    }

    private static string BaseDid(string did)
    {
        var dot = did.LastIndexOf(".s", StringComparison.Ordinal);
        return dot > 0 ? did[..dot] : did;
    }
}
