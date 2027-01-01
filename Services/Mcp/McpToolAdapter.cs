// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MiHomeHub.Models;

namespace MiHomeHub.Services.Mcp;

/// <summary>
/// 将现有 <see cref="AiHomeTools"/> 适配为 MCP 工具协议（tools/list 与 tools/call），
/// 不复制任何业务逻辑，也不影响内置 AI 小爱管家的进程内直调。
/// </summary>
public static class McpToolAdapter
{
    public static IReadOnlyList<AiToolSpec> ListSpecs(bool allowWrite, bool allowAppControl)
    {
        var list = new List<AiToolSpec>();
        list.AddRange(AiHomeTools.GeneralSpecs);

        foreach (var spec in AiHomeTools.Specs)
        {
            if (AiHomeTools.IsAppTool(spec.Name) && !allowAppControl)
                continue;
            list.Add(spec);
        }

        if (allowWrite)
            list.AddRange(AiHomeTools.WriteSpecs);

        // 交互式选择卡（ask_user_select）仅服务于内置聊天窗口 UI，不对外暴露
        return list;
    }

    public static JsonArray BuildMcpToolsJson(bool allowWrite, bool allowAppControl)
    {
        var arr = new JsonArray();
        foreach (var spec in ListSpecs(allowWrite, allowAppControl))
        {
            JsonNode? schema;
            try
            {
                schema = JsonNode.Parse(string.IsNullOrWhiteSpace(spec.ParametersJson) ? "{}" : spec.ParametersJson);
            }
            catch
            {
                schema = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };
            }

            arr.Add(new JsonObject
            {
                ["name"] = spec.Name,
                ["description"] = spec.Description,
                ["inputSchema"] = schema ?? new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() },
            });
        }
        foreach (var extra in McpHubTools.BuildToolsJson(allowWrite))
            arr.Add(extra);
        return arr;
    }

    public static async Task<JsonObject> ExecuteToolAsync(
        string toolName,
        JsonObject? arguments,
        AiToolContext ctx,
        bool allowWrite,
        bool allowAppControl,
        CancellationToken ct = default)
    {
        var name = (toolName ?? "").Trim();
        if (name.Length == 0)
            return ErrorResult("缺少工具名称 name");

        if (McpHubTools.IsHandled(name))
            return McpHubTools.Execute(name, arguments, ctx, allowWrite);

        if (AiHomeTools.InteractiveSpecs.Any(s => string.Equals(s.Name, name, StringComparison.Ordinal)))
            return ErrorResult($"工具「{name}」仅限内置 AI 管家交互使用，MCP 暂不支持");

        if (AiHomeTools.IsAppTool(name) && !allowAppControl)
            return ErrorResult($"外部 MCP 未开启「允许操作本软件界面」，已拒绝调用「{name}」");

        var isWrite = AiHomeTools.IsWriteTool(name);
        if (isWrite && !allowWrite)
            return ErrorResult($"外部 MCP 未开启「允许控制设备与场景」，已拒绝写操作「{name}」");

        var argsJson = arguments?.ToJsonString() ?? "{}";
        var call = new AiToolCall($"mcp-{Guid.NewGuid():N}", name, argsJson);

        AiToolResult result;
        if (isWrite)
        {
            var plan = await AiHomeTools.PlanWriteAsync(call, ctx).ConfigureAwait(false);
            if (!plan.Ok)
                return ErrorResult(string.IsNullOrWhiteSpace(plan.Error) ? $"{plan.Title}：校验未通过" : plan.Error);
            result = await plan.Run!(ct).ConfigureAwait(false);
        }
        else
        {
            result = await AiHomeTools.ExecuteAsync(call, ctx, ct).ConfigureAwait(false);
        }

        return FormatResult(result);
    }

    private static JsonObject FormatResult(AiToolResult result)
    {
        var content = new JsonArray
        {
            new JsonObject
            {
                ["type"] = "text",
                ["text"] = result.Content ?? "",
            },
        };

        if (!string.IsNullOrWhiteSpace(result.ImagePath) && File.Exists(result.ImagePath))
        {
            try
            {
                var bytes = File.ReadAllBytes(result.ImagePath);
                var ext = Path.GetExtension(result.ImagePath).ToLowerInvariant();
                var mime = ext switch
                {
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".webp" => "image/webp",
                    _ => "image/png",
                };
                content.Add(new JsonObject
                {
                    ["type"] = "image",
                    ["data"] = Convert.ToBase64String(bytes),
                    ["mimeType"] = mime,
                });
            }
            catch
            {
                // 图片读取失败时仍保留文字结果
            }
        }

        return new JsonObject
        {
            ["content"] = content,
            ["isError"] = !result.Ok,
        };
    }

    private static JsonObject ErrorResult(string message) => new()
    {
        ["content"] = new JsonArray
        {
            new JsonObject
            {
                ["type"] = "text",
                ["text"] = message,
            },
        },
        ["isError"] = true,
    };
}
