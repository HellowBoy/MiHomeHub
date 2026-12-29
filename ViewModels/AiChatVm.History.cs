// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using MiHomeHub.Models;

namespace MiHomeHub.ViewModels;

/// <summary>
/// <see cref="AiChatVm"/> 的对话历史一致性维护（从主文件拆出，保持职责清晰）。
/// </summary>
public partial class AiChatVm
{
    /// <summary>
    /// 修复中断/取消或异常后遗留的悬空 tool_calls：
    /// 任何带 Calls 的 assistant 消息，如果紧随其后缺少对应 tool_call_id 的 tool 消息，
    /// 就地补齐「已中断」占位结果，避免下一轮请求被 OpenAI/DeepSeek 接口以 HTTP 400 拒绝。
    /// </summary>
    internal static int RepairOrphanedToolCalls(List<AiTurn> history)
    {
        var inserted = 0;
        for (var i = 0; i < history.Count; i++)
        {
            var turn = history[i];
            if (turn.Role != "assistant" || turn.Calls is not { Count: > 0 } calls)
                continue;

            var respondedIds = new HashSet<string>(StringComparer.Ordinal);
            var j = i + 1;
            while (j < history.Count && history[j].Role == "tool")
            {
                if (!string.IsNullOrEmpty(history[j].ToolCallId))
                    respondedIds.Add(history[j].ToolCallId!);
                j++;
            }

            foreach (var call in calls)
            {
                if (respondedIds.Contains(call.Id)) continue;
                history.Insert(j, AiTurn.Tool(call.Id, call.Name, "（上一轮已中断或取消）"));
                j++;
                inserted++;
            }

            i = j - 1;
        }
        return inserted;
    }
}
