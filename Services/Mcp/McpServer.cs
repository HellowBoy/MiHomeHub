// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace MiHomeHub.Services.Mcp;

public sealed record McpServerOptions(
    int Port,
    string Token,
    bool AllowWrite,
    bool AllowAppControl,
    string ServerVersion = "1.0.0");

/// <summary>
/// 轻量本地 HTTP MCP Server（仅监听 127.0.0.1，Bearer Token 鉴权）。
/// 支持 Streamable HTTP JSON-RPC 2.0：initialize / notifications/initialized / ping / tools/list / tools/call。
/// </summary>
public sealed class McpServer : IDisposable
{
    public const string ProtocolVersion = "2025-03-26";
    public const int DefaultPort = 18765;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly Func<Task<AiToolContext>> _contextFactory;
    private readonly Action<string>? _log;
    private McpServerOptions _options;
    private HttpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;

    public bool IsRunning => _listener is { IsListening: true };
    public string EndpointUrl => $"http://127.0.0.1:{_options.Port}/mcp";

    public McpServer(McpServerOptions options, Func<AiToolContext> contextFactory, Action<string>? log = null)
        : this(options, () => Task.FromResult(contextFactory()), log)
    {
    }

    public McpServer(McpServerOptions options, Func<Task<AiToolContext>> contextFactory, Action<string>? log = null)
    {
        _options = options;
        _contextFactory = contextFactory;
        _log = log;
    }

    public static string GenerateToken()
    {
        Span<byte> buf = stackalloc byte[24];
        RandomNumberGenerator.Fill(buf);
        return Convert.ToHexString(buf).ToLowerInvariant();
    }

    public void UpdateOptions(McpServerOptions options)
    {
        _options = options;
    }

    public void Start()
    {
        if (IsRunning) return;
        var port = Math.Clamp(_options.Port, 1024, 65535);
        _options = _options with { Port = port };

        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();

        _listener = listener;
        _cts = new CancellationTokenSource();
        _loopTask = Task.Run(() => AcceptLoopAsync(listener, _cts.Token));
        _log?.Invoke($"【MCP】已启动：{EndpointUrl}");
    }

    public void Stop()
    {
        var listener = _listener;
        _listener = null;
        if (listener is null) return;

        try { _cts?.Cancel(); } catch { }
        try { listener.Stop(); } catch { }
        try { listener.Close(); } catch { }
        _cts?.Dispose();
        _cts = null;
        _loopTask = null;
        _log?.Invoke("【MCP】已停止");
    }

    public void Dispose() => Stop();

    private async Task AcceptLoopAsync(HttpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && listener.IsListening)
        {
            HttpListenerContext httpCtx;
            try
            {
                httpCtx = await listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (HttpListenerException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }

            _ = Task.Run(() => HandleHttpAsync(httpCtx, ct), ct);
        }
    }

    private async Task HandleHttpAsync(HttpListenerContext httpCtx, CancellationToken ct)
    {
        var req = httpCtx.Request;
        var resp = httpCtx.Response;
        try
        {
            resp.Headers["Access-Control-Allow-Origin"] = "http://127.0.0.1";
            resp.Headers["Access-Control-Allow-Headers"] = "Authorization, Content-Type, X-API-Key, MCP-Protocol-Version";
            resp.Headers["Access-Control-Allow-Methods"] = "POST, GET, OPTIONS";
            resp.Headers["MCP-Protocol-Version"] = ProtocolVersion;

            if (req.HttpMethod.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                resp.StatusCode = 204;
                resp.Close();
                return;
            }

            var path = req.Url?.AbsolutePath.TrimEnd('/') ?? "";
            if (!path.Equals("/mcp", StringComparison.OrdinalIgnoreCase))
            {
                await WriteTextAsync(resp, 404, "application/json; charset=utf-8", "{\"error\":\"not_found\"}").ConfigureAwait(false);
                return;
            }

            if (!IsAllowedOrigin(req.Headers["Origin"]))
            {
                await WriteTextAsync(resp, 403, "application/json; charset=utf-8", "{\"error\":\"forbidden_origin\"}").ConfigureAwait(false);
                return;
            }

            if (!IsAuthorized(req))
            {
                await WriteTextAsync(resp, 401, "application/json; charset=utf-8", "{\"error\":\"unauthorized\"}").ConfigureAwait(false);
                return;
            }

            if (req.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase))
            {
                await WriteTextAsync(resp, 200, "application/json; charset=utf-8",
                    JsonSerializer.Serialize(new
                    {
                        name = "MiHomeHub",
                        protocol = "mcp",
                        version = _options.ServerVersion,
                        protocolVersion = ProtocolVersion,
                    }, JsonOptions)).ConfigureAwait(false);
                return;
            }

            if (!req.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase))
            {
                await WriteTextAsync(resp, 405, "application/json; charset=utf-8", "{\"error\":\"method_not_allowed\"}").ConfigureAwait(false);
                return;
            }

            using var reader = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8);
            var body = await reader.ReadToEndAsync(ct).ConfigureAwait(false);
            var (status, responseJson) = await HandleJsonRpcAsync(body, ct).ConfigureAwait(false);

            if (responseJson is null)
            {
                resp.StatusCode = status;
                resp.Close();
                return;
            }

            await WriteTextAsync(resp, status, "application/json; charset=utf-8", responseJson).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log?.Invoke($"【MCP】请求异常：{ex.Message}");
            try
            {
                await WriteTextAsync(resp, 500, "application/json; charset=utf-8", "{\"error\":\"internal_error\"}").ConfigureAwait(false);
            }
            catch { }
        }
    }

    /// <summary>校验 Origin 头以防御 DNS 重绑定攻击（MCP Streamable HTTP 规范要求）。无 Origin 的原生桌面客户端放行。</summary>
    public static bool IsAllowedOrigin(string? origin)
    {
        if (string.IsNullOrWhiteSpace(origin)) return true;
        if (!Uri.TryCreate(origin.Trim(), UriKind.Absolute, out var uri)) return false;
        return uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
               || uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
               || uri.Host.Equals("::1", StringComparison.OrdinalIgnoreCase);
    }

    private bool IsAuthorized(HttpListenerRequest req)
    {
        var expected = _options.Token;
        if (string.IsNullOrWhiteSpace(expected)) return false;

        string? provided = null;
        var auth = req.Headers["Authorization"];
        if (!string.IsNullOrWhiteSpace(auth) && auth.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            provided = auth[7..].Trim();
        else if (req.Headers["X-API-Key"] is { Length: > 0 } apiKey)
            provided = apiKey.Trim();

        if (string.IsNullOrWhiteSpace(provided)) return false;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(provided),
            Encoding.UTF8.GetBytes(expected));
    }

    /// <summary>纯内存处理单条 JSON-RPC 请求，便于单元测试直接调用。</summary>
    public async Task<(int StatusCode, string? Body)> HandleJsonRpcAsync(string body, CancellationToken ct = default)
    {
        JsonNode? root;
        try
        {
            root = JsonNode.Parse(body);
        }
        catch (JsonException)
        {
            return (400, BuildError(null, -32700, "Parse error"));
        }

        if (root is JsonArray batch)
        {
            if (batch.Count == 0)
                return (400, BuildError(null, -32600, "Invalid Request"));

            var responses = new JsonArray();
            foreach (var item in batch)
            {
                if (item is null) continue;
                var (_, itemBody) = await HandleSingleJsonRpcAsync(item, ct).ConfigureAwait(false);
                if (itemBody is not null)
                    responses.Add(JsonNode.Parse(itemBody));
            }
            return responses.Count == 0 ? (202, null) : (200, responses.ToJsonString(JsonOptions));
        }

        if (root is null)
            return (400, BuildError(null, -32600, "Invalid Request"));

        return await HandleSingleJsonRpcAsync(root, ct).ConfigureAwait(false);
    }

    private async Task<(int StatusCode, string? Body)> HandleSingleJsonRpcAsync(JsonNode root, CancellationToken ct)
    {
        if (root is not JsonObject obj)
            return (400, BuildError(null, -32600, "Invalid Request"));

        var hasId = obj.TryGetPropertyValue("id", out var idNode);
        var method = obj["method"]?.GetValue<string>() ?? "";
        var paramsObj = obj["params"] as JsonObject;

        // 通知类消息没有 id，不返回 JSON-RPC body
        if (!hasId || idNode is null)
        {
            return (202, null);
        }

        switch (method)
        {
            case "initialize":
                return (200, BuildResult(idNode, new JsonObject
                {
                    ["protocolVersion"] = ProtocolVersion,
                    ["capabilities"] = new JsonObject
                    {
                        ["tools"] = new JsonObject { ["listChanged"] = false },
                        ["resources"] = new JsonObject { ["subscribe"] = false, ["listChanged"] = false },
                        ["prompts"] = new JsonObject { ["listChanged"] = false },
                    },
                    ["serverInfo"] = new JsonObject
                    {
                        ["name"] = "MiHomeHub",
                        ["version"] = _options.ServerVersion,
                    },
                }));

            case "ping":
                return (200, BuildResult(idNode, new JsonObject()));

            case "resources/list":
                return (200, BuildResult(idNode, new JsonObject
                {
                    ["resources"] = McpResourcesAndPrompts.BuildResourcesList(),
                }));

            case "resources/read":
            {
                var uri = paramsObj?["uri"]?.GetValue<string>() ?? "";
                var (found, res) = await McpResourcesAndPrompts.ReadResourceAsync(uri, _contextFactory).ConfigureAwait(false);
                if (!found) return (200, BuildError(idNode, -32002, $"Resource not found: {uri}"));
                return (200, BuildResult(idNode, res));
            }

            case "prompts/list":
                return (200, BuildResult(idNode, new JsonObject
                {
                    ["prompts"] = McpResourcesAndPrompts.BuildPromptsList(),
                }));

            case "prompts/get":
            {
                var promptName = paramsObj?["name"]?.GetValue<string>() ?? "";
                var (found, prompt) = McpResourcesAndPrompts.GetPrompt(promptName);
                if (!found) return (200, BuildError(idNode, -32602, $"Prompt not found: {promptName}"));
                return (200, BuildResult(idNode, prompt));
            }

            case "tools/list":
                return (200, BuildResult(idNode, new JsonObject
                {
                    ["tools"] = McpToolAdapter.BuildMcpToolsJson(_options.AllowWrite, _options.AllowAppControl),
                }));

            case "tools/call":
            {
                var toolName = paramsObj?["name"]?.GetValue<string>() ?? "";
                var toolArgs = paramsObj?["arguments"] as JsonObject;
                _log?.Invoke($"【MCP】调用工具：{toolName}");
                try
                {
                    var ctx = await _contextFactory().ConfigureAwait(false);
                    var result = await McpToolAdapter.ExecuteToolAsync(
                        toolName,
                        toolArgs,
                        ctx,
                        _options.AllowWrite,
                        _options.AllowAppControl,
                        ct).ConfigureAwait(false);
                    return (200, BuildResult(idNode, result));
                }
                catch (Exception ex)
                {
                    _log?.Invoke($"【MCP】工具 {toolName} 异常：{ex.Message}");
                    return (200, BuildResult(idNode, new JsonObject
                    {
                        ["content"] = new JsonArray
                        {
                            new JsonObject { ["type"] = "text", ["text"] = $"工具执行异常：{ex.Message}" },
                        },
                        ["isError"] = true,
                    }));
                }
            }

            default:
                return (200, BuildError(idNode, -32601, $"Method not found: {method}"));
        }
    }

    private static string BuildResult(JsonNode id, JsonObject result) => new JsonObject
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id.DeepClone(),
        ["result"] = result,
    }.ToJsonString(JsonOptions);

    private static string BuildError(JsonNode? id, int code, string message) => new JsonObject
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id?.DeepClone(),
        ["error"] = new JsonObject
        {
            ["code"] = code,
            ["message"] = message,
        },
    }.ToJsonString(JsonOptions);

    private static async Task WriteTextAsync(HttpListenerResponse resp, int statusCode, string contentType, string text)
    {
        resp.StatusCode = statusCode;
        resp.ContentType = contentType;
        var bytes = Encoding.UTF8.GetBytes(text);
        resp.ContentLength64 = bytes.Length;
        await resp.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        resp.Close();
    }
}
