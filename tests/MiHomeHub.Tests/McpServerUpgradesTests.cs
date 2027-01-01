// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MiHomeHub.Models;
using MiHomeHub.Services;
using MiHomeHub.Services.Mcp;
using Xunit;

namespace MiHomeHub.Tests;

public sealed class McpServerUpgradesTests
{
    private static McpServer CreateServer()
    {
        var opts = new McpServerOptions(18765, "secret-token", AllowWrite: false, AllowAppControl: false, "1.2.0");
        var ctx = new AiToolContext
        {
            Snapshot = new AiHomeSnapshot(
                "测试家",
                new List<MijiaDevice>
                {
                    new() { Did = "d1", Name = "客厅灯", RoomName = "客厅", Model = "yeelink.light.color", IsOnline = true, IsOn = true, PowerWatts = 18 }
                },
                new List<MijiaScene>
                {
                    new() { SceneId = "s1", Name = "晚安", IsAutomation = false, Enable = true }
                }),
            Client = () => null,
        };
        return new McpServer(opts, () => ctx);
    }

    [Fact]
    public void IsAllowedOrigin_AllowsLocalAndRejectsExternal()
    {
        Assert.True(McpServer.IsAllowedOrigin(null));
        Assert.True(McpServer.IsAllowedOrigin(""));
        Assert.True(McpServer.IsAllowedOrigin("http://127.0.0.1:3000"));
        Assert.True(McpServer.IsAllowedOrigin("http://localhost:8080"));
        Assert.False(McpServer.IsAllowedOrigin("https://evil.example.com"));
        Assert.False(McpServer.IsAllowedOrigin("not-a-uri"));
    }

    [Fact]
    public async Task Initialize_DeclaresToolsResourcesAndPromptsCapabilities()
    {
        using var server = CreateServer();
        var (status, body) = await server.HandleJsonRpcAsync("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\"}");

        Assert.Equal(200, status);
        var root = JsonNode.Parse(body!)!;
        var caps = root["result"]!["capabilities"]!.AsObject();
        Assert.True(caps.ContainsKey("tools"));
        Assert.True(caps.ContainsKey("resources"));
        Assert.True(caps.ContainsKey("prompts"));
    }

    [Fact]
    public async Task Resources_ListReadAndUnknownError()
    {
        using var server = CreateServer();

        var (_, listBody) = await server.HandleJsonRpcAsync("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"resources/list\"}");
        var listRoot = JsonNode.Parse(listBody!)!;
        Assert.True(listRoot["result"]!["resources"]!.AsArray().Count >= 3);

        var (_, readBody) = await server.HandleJsonRpcAsync(
            "{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"resources/read\",\"params\":{\"uri\":\"mihomehub://home/summary\"}}");
        var readRoot = JsonNode.Parse(readBody!)!;
        var text = readRoot["result"]!["contents"]![0]!["text"]!.GetValue<string>();
        Assert.Contains("\"totalDevices\":1", text);

        var (_, errBody) = await server.HandleJsonRpcAsync(
            "{\"jsonrpc\":\"2.0\",\"id\":4,\"method\":\"resources/read\",\"params\":{\"uri\":\"mihomehub://unknown\"}}");
        var errRoot = JsonNode.Parse(errBody!)!;
        Assert.Equal(-32002, errRoot["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task Prompts_ListGetAndUnknownError()
    {
        using var server = CreateServer();

        var (_, listBody) = await server.HandleJsonRpcAsync("{\"jsonrpc\":\"2.0\",\"id\":5,\"method\":\"prompts/list\"}");
        var listRoot = JsonNode.Parse(listBody!)!;
        Assert.True(listRoot["result"]!["prompts"]!.AsArray().Count >= 3);

        var (_, getBody) = await server.HandleJsonRpcAsync(
            "{\"jsonrpc\":\"2.0\",\"id\":6,\"method\":\"prompts/get\",\"params\":{\"name\":\"away_check\"}}");
        var getRoot = JsonNode.Parse(getBody!)!;
        var promptText = getRoot["result"]!["messages"]![0]!["content"]!["text"]!.GetValue<string>();
        Assert.Contains("mihomehub://devices/list", promptText);

        var (_, errBody) = await server.HandleJsonRpcAsync(
            "{\"jsonrpc\":\"2.0\",\"id\":7,\"method\":\"prompts/get\",\"params\":{\"name\":\"missing_prompt\"}}");
        var errRoot = JsonNode.Parse(errBody!)!;
        Assert.Equal(-32602, errRoot["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public async Task HubTools_ReadOnlyToolsExposedAndExecutable()
    {
        using var server = CreateServer();

        var (_, listBody) = await server.HandleJsonRpcAsync("{\"jsonrpc\":\"2.0\",\"id\":8,\"method\":\"tools/list\"}");
        var tools = JsonNode.Parse(listBody!)!["result"]!["tools"]!.AsArray();
        Assert.Contains(tools, t => t!["name"]!.GetValue<string>() == "scene_health_check");
        Assert.Contains(tools, t => t!["name"]!.GetValue<string>() == "energy_tariff_ranking");
        Assert.Contains(tools, t => t!["name"]!.GetValue<string>() == "offline_diagnostics");
        Assert.Contains(tools, t => t!["name"]!.GetValue<string>() == "list_favorites");
        Assert.Contains(tools, t => t!["name"]!.GetValue<string>() == "away_check_status");
        Assert.Contains(tools, t => t!["name"]!.GetValue<string>() == "maintenance_alerts");

        // allowWrite=false 时不暴露写工具
        Assert.DoesNotContain(tools, t => t!["name"]!.GetValue<string>() == "toggle_favorite_device");

        var (_, callBody) = await server.HandleJsonRpcAsync(
            "{\"jsonrpc\":\"2.0\",\"id\":9,\"method\":\"tools/call\",\"params\":{\"name\":\"energy_tariff_ranking\",\"arguments\":{\"top\":5}}}");
        var callRoot = JsonNode.Parse(callBody!)!;
        Assert.False(callRoot["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("\"totalWatts\":18", callRoot["result"]!["content"]![0]!["text"]!.GetValue<string>());

        var (_, healthBody) = await server.HandleJsonRpcAsync(
            "{\"jsonrpc\":\"2.0\",\"id\":10,\"method\":\"tools/call\",\"params\":{\"name\":\"scene_health_check\",\"arguments\":{}}}");
        var healthRoot = JsonNode.Parse(healthBody!)!;
        Assert.False(healthRoot["result"]!["isError"]!.GetValue<bool>());
        Assert.Contains("\"totalScenes\":1", healthRoot["result"]!["content"]![0]!["text"]!.GetValue<string>());

        var (_, deniedBody) = await server.HandleJsonRpcAsync(
            "{\"jsonrpc\":\"2.0\",\"id\":11,\"method\":\"tools/call\",\"params\":{\"name\":\"toggle_favorite_device\",\"arguments\":{\"did\":\"d1\"}}}");
        var deniedRoot = JsonNode.Parse(deniedBody!)!;
        Assert.True(deniedRoot["result"]!["isError"]!.GetValue<bool>());
    }
}
