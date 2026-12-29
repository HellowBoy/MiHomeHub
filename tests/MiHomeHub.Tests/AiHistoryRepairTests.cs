// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Generic;
using MiHomeHub.Models;
using MiHomeHub.ViewModels;
using Xunit;

namespace MiHomeHub.Tests;

public class AiHistoryRepairTests
{
    [Fact]
    public void RepairOrphanedToolCalls_InsertsMissingToolResponses()
    {
        var history = new List<AiTurn>
        {
            AiTurn.System("sys"),
            AiTurn.User("哪些灯开着"),
            AiTurn.Assistant("", [new AiToolCall("c1", "list_devices", "{}"), new AiToolCall("c2", "ask_user_select", "{}")]),
            AiTurn.Tool("c1", "list_devices", "[]"),
            // c2 缺少响应（模拟中断）
            AiTurn.User("帮我关掉客厅灯"),
        };

        var inserted = AiChatVm.RepairOrphanedToolCalls(history);

        Assert.Equal(1, inserted);
        Assert.Equal("tool", history[4].Role);
        Assert.Equal("c2", history[4].ToolCallId);
        Assert.Equal("ask_user_select", history[4].ToolName);
        Assert.Equal("user", history[5].Role);
    }

    [Fact]
    public void RepairOrphanedToolCalls_LeavesValidHistoryUntouched()
    {
        var history = new List<AiTurn>
        {
            AiTurn.System("sys"),
            AiTurn.User("你好"),
            AiTurn.Assistant("", [new AiToolCall("c1", "list_rooms", "{}")]),
            AiTurn.Tool("c1", "list_rooms", "[]"),
            AiTurn.Assistant("好了"),
        };

        var inserted = AiChatVm.RepairOrphanedToolCalls(history);

        Assert.Equal(0, inserted);
        Assert.Equal(5, history.Count);
    }
}
