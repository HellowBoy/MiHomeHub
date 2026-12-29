// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using MiHomeHub.Models;
using MiHomeHub.Services;
using MiHomeHub.Services.Mcp;
using Xunit;

namespace MiHomeHub.Tests;

public class McpServerTests
{
    private static McpServer CreateServer(bool allowWrite = false, bool allowAppControl = true)
    {
        var snapshot = new AiHomeSnapshot(
            "测试家",
            [
                new MijiaDevice { Did = "1", Name = "客厅主灯", RoomName = "客厅", Model = "yeelink.light.ceiling", IsOnline = true },
                new MijiaDevice { Did = "2", Name = "卧室台灯", RoomName = "卧室", Model = "yeelink.light.lamp", IsOnline = true },
            ],
            []);
        var options = new McpServerOptions(18765, "test-token", allowWrite, allowAppControl, "1.1.8");
        return new McpServer(options, () => new AiToolContext
        {
            Snapshot = snapshot,
            Client = () => null,
        });
    }

    [Fact]
    public async Task Initialize_And_Ping_ReturnValidJsonRpc()
    {
        using var server = CreateServer();

        var (initStatus, initBody) = await server.HandleJsonRpcAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{}}""");
        Assert.Equal(200, initStatus);
        var initJson = JsonNode.Parse(initBody!)!.AsObject();
        Assert.Equal(McpServer.ProtocolVersion, initJson["result"]!["protocolVersion"]!.GetValue<string>());
        Assert.Equal("MiHomeHub", initJson["result"]!["serverInfo"]!["name"]!.GetValue<string>());

        var (notifyStatus, notifyBody) = await server.HandleJsonRpcAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
        Assert.Equal(202, notifyStatus);
        Assert.Null(notifyBody);

        var (pingStatus, pingBody) = await server.HandleJsonRpcAsync("""{"jsonrpc":"2.0","id":"p1","method":"ping"}""");
        Assert.Equal(200, pingStatus);
        var pingJson = JsonNode.Parse(pingBody!)!.AsObject();
        Assert.Equal("p1", pingJson["id"]!.GetValue<string>());
        Assert.NotNull(pingJson["result"]);
    }

    [Fact]
    public async Task ToolsList_RespectsFlags_AndNeverExposesInteractiveTools()
    {
        using var readOnly = CreateServer(allowWrite: false, allowAppControl: false);
        var (_, roBody) = await readOnly.HandleJsonRpcAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
        var roNames = JsonNode.Parse(roBody!)!["result"]!["tools"]!.AsArray()
            .Select(n => n!["name"]!.GetValue<string>())
            .ToHashSet();

        Assert.Contains("list_rooms", roNames);
        Assert.Contains("list_devices", roNames);
        Assert.DoesNotContain("set_power", roNames);
        Assert.DoesNotContain("app_switch_theme", roNames);
        Assert.DoesNotContain("ask_user_select", roNames);

        using var full = CreateServer(allowWrite: true, allowAppControl: true);
        var (_, fullBody) = await full.HandleJsonRpcAsync("""{"jsonrpc":"2.0","id":3,"method":"tools/list"}""");
        var fullNames = JsonNode.Parse(fullBody!)!["result"]!["tools"]!.AsArray()
            .Select(n => n!["name"]!.GetValue<string>())
            .ToHashSet();

        Assert.Contains("set_power", fullNames);
        Assert.Contains("app_switch_theme", fullNames);
        Assert.DoesNotContain("ask_user_select", fullNames);
    }

    [Fact]
    public async Task ToolsCall_ExecutesReadTool_AndEnforcesPermissions()
    {
        using var server = CreateServer(allowWrite: false, allowAppControl: false);

        var (okStatus, okBody) = await server.HandleJsonRpcAsync("""{"jsonrpc":"2.0","id":10,"method":"tools/call","params":{"name":"list_rooms","arguments":{}}}""");
        Assert.Equal(200, okStatus);
        var okResult = JsonNode.Parse(okBody!)!["result"]!.AsObject();
        Assert.False(okResult["isError"]!.GetValue<bool>());
        Assert.Contains("客厅", okResult["content"]![0]!["text"]!.GetValue<string>());

        var (_, writeBody) = await server.HandleJsonRpcAsync("""{"jsonrpc":"2.0","id":11,"method":"tools/call","params":{"name":"set_power","arguments":{"name":"客厅主灯","on":false}}}""");
        var writeResult = JsonNode.Parse(writeBody!)!["result"]!.AsObject();
        Assert.True(writeResult["isError"]!.GetValue<bool>());

        var (_, appBody) = await server.HandleJsonRpcAsync("""{"jsonrpc":"2.0","id":12,"method":"tools/call","params":{"name":"app_switch_theme","arguments":{"theme":"dark"}}}""");
        var appResult = JsonNode.Parse(appBody!)!["result"]!.AsObject();
        Assert.True(appResult["isError"]!.GetValue<bool>());

        var (_, askBody) = await server.HandleJsonRpcAsync("""{"jsonrpc":"2.0","id":13,"method":"tools/call","params":{"name":"ask_user_select","arguments":{}}}""");
        var askResult = JsonNode.Parse(askBody!)!["result"]!.AsObject();
        Assert.True(askResult["isError"]!.GetValue<bool>());
    }

    [Fact]
    public async Task InvalidJson_And_UnknownMethod_ReturnStandardErrors()
    {
        using var server = CreateServer();

        var (parseStatus, parseBody) = await server.HandleJsonRpcAsync("{not-json");
        Assert.Equal(400, parseStatus);
        Assert.Equal(-32700, JsonNode.Parse(parseBody!)!["error"]!["code"]!.GetValue<int>());

        var (methodStatus, methodBody) = await server.HandleJsonRpcAsync("""{"jsonrpc":"2.0","id":9,"method":"unknown/op"}""");
        Assert.Equal(200, methodStatus);
        Assert.Equal(-32601, JsonNode.Parse(methodBody!)!["error"]!["code"]!.GetValue<int>());
    }

    [Fact]
    public void GenerateToken_ReturnsUniqueHexStrings()
    {
        var t1 = McpServer.GenerateToken();
        var t2 = McpServer.GenerateToken();
        Assert.Equal(48, t1.Length);
        Assert.NotEqual(t1, t2);
    }

    [Fact]
    public async Task LiveHttpLoopback_AuthAndJsonRpcWorkEndToEnd()
    {
        // 动态找一个空闲端口，避免与本机运行中的实例冲突
        var tcp = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        tcp.Start();
        var port = ((System.Net.IPEndPoint)tcp.LocalEndpoint).Port;
        tcp.Stop();

        var snapshot = new AiHomeSnapshot(
            "测试家",
            [new MijiaDevice { Did = "1", Name = "客厅主灯", RoomName = "客厅", Model = "yeelink.light.ceiling", IsOnline = true }],
            []);
        var options = new McpServerOptions(port, "secret-token-123", false, true, "1.1.8");
        using var server = new McpServer(options, () => new AiToolContext { Snapshot = snapshot, Client = () => null });
        server.Start();

        using var http = new System.Net.Http.HttpClient();
        var url = $"http://127.0.0.1:{port}/mcp";

        // 未带 Token 应返回 401
        using var unauth = await http.PostAsync(url, new System.Net.Http.StringContent("""{"jsonrpc":"2.0","id":1,"method":"ping"}""", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(System.Net.HttpStatusCode.Unauthorized, unauth.StatusCode);

        // 带 Bearer Token 的 GET 健康检查 + POST tools/call
        http.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "secret-token-123");
        using var getResp = await http.GetAsync(url);
        Assert.Equal(System.Net.HttpStatusCode.OK, getResp.StatusCode);
        Assert.Equal(McpServer.ProtocolVersion, string.Join("", getResp.Headers.GetValues("MCP-Protocol-Version")));

        using var callResp = await http.PostAsync(
            url,
            new System.Net.Http.StringContent("""{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"list_rooms","arguments":{}}}""", System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(System.Net.HttpStatusCode.OK, callResp.StatusCode);
        var body = await callResp.Content.ReadAsStringAsync();
        Assert.Contains("客厅", body);
        Assert.False(JsonNode.Parse(body)!["result"]!["isError"]!.GetValue<bool>());
    }
}
