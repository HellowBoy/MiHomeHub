// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeHub.Services;
using MiHomeHub.Services.Mcp;

namespace MiHomeHub.ViewModels;

/// <summary>
/// 本地 HTTP MCP 服务的视图模型接线：默认关闭，仅监听 127.0.0.1 并强制 Bearer Token 鉴权。
/// 复用现有的 <see cref="BuildAiSnapshot"/> / <see cref="AiHomeTools"/>，不影响内置 AI 小爱管家。
/// </summary>
public partial class MainViewModel
{
    private McpServer? _mcpServer;

    [ObservableProperty] private bool _mcpEnabled = AppSettingsStore.McpEnabled;
    [ObservableProperty] private int _mcpPort = AppSettingsStore.McpPort;
    [ObservableProperty] private string _mcpToken = EnsureMcpToken();
    [ObservableProperty] private bool _mcpAllowWrite = AppSettingsStore.McpAllowWrite;
    [ObservableProperty] private bool _mcpAllowAppControl = AppSettingsStore.McpAllowAppControl;
    [ObservableProperty] private bool _mcpIsRunning;
    [ObservableProperty] private string _mcpStatusText = "未启用";

    public string McpEndpointUrl => $"http://127.0.0.1:{Math.Clamp(McpPort, 1024, 65535)}/mcp";

    private static string EnsureMcpToken()
    {
        if (!string.IsNullOrWhiteSpace(AppSettingsStore.McpToken))
            return AppSettingsStore.McpToken;
        var generated = McpServer.GenerateToken();
        AppSettingsStore.SetMcpToken(generated);
        return generated;
    }

    partial void OnMcpEnabledChanged(bool value)
    {
        AppSettingsStore.SetMcpEnabled(value);
        SyncMcpServerState();
    }

    partial void OnMcpPortChanged(int value)
    {
        var clamped = Math.Clamp(value, 1024, 65535);
        AppSettingsStore.SetMcpPort(clamped);
        OnPropertyChanged(nameof(McpEndpointUrl));
        if (McpEnabled) RestartMcpServer();
    }

    partial void OnMcpTokenChanged(string value)
    {
        AppSettingsStore.SetMcpToken(value);
        _mcpServer?.UpdateOptions(BuildMcpOptions());
    }

    partial void OnMcpAllowWriteChanged(bool value)
    {
        AppSettingsStore.SetMcpAllowWrite(value);
        _mcpServer?.UpdateOptions(BuildMcpOptions());
    }

    partial void OnMcpAllowAppControlChanged(bool value)
    {
        AppSettingsStore.SetMcpAllowAppControl(value);
        _mcpServer?.UpdateOptions(BuildMcpOptions());
    }

    [RelayCommand]
    private void RegenerateMcpToken()
    {
        McpToken = McpServer.GenerateToken();
        Log("【MCP】已重置访问令牌");
    }

    public string BuildMcpClientConfigJson()
    {
        var obj = new JsonObject
        {
            ["mcpServers"] = new JsonObject
            {
                ["mihomehub"] = new JsonObject
                {
                    ["url"] = McpEndpointUrl,
                    ["headers"] = new JsonObject
                    {
                        ["Authorization"] = $"Bearer {McpToken}",
                    },
                },
            },
        };
        return obj.ToJsonString(new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
    }

    public void SyncMcpServerState()
    {
        if (!McpEnabled)
        {
            StopMcpServer();
            McpStatusText = "未启用";
            return;
        }
        if (_mcpServer is { IsRunning: true })
        {
            _mcpServer.UpdateOptions(BuildMcpOptions());
            McpIsRunning = true;
            McpStatusText = $"运行中 · {McpEndpointUrl}";
            return;
        }
        RestartMcpServer();
    }

    private void RestartMcpServer()
    {
        StopMcpServer();
        try
        {
            var server = new McpServer(BuildMcpOptions(), BuildMcpToolContextAsync, Log);
            server.Start();
            _mcpServer = server;
            McpIsRunning = true;
            McpStatusText = $"运行中 · {server.EndpointUrl}";
        }
        catch (Exception ex)
        {
            McpIsRunning = false;
            McpStatusText = $"启动失败：{ex.Message}";
            Log($"【MCP】启动失败：{ex.Message}");
        }
    }

    public void StopMcpServer()
    {
        if (_mcpServer is null)
        {
            McpIsRunning = false;
            return;
        }
        var server = _mcpServer;
        _mcpServer = null;
        try { server.Dispose(); } catch { }
        McpIsRunning = false;
        if (!McpEnabled) McpStatusText = "未启用";
    }

    private McpServerOptions BuildMcpOptions() => new(
        Math.Clamp(McpPort, 1024, 65535),
        McpToken,
        McpAllowWrite,
        McpAllowAppControl,
        typeof(MainViewModel).Assembly.GetName().Version?.ToString(3) ?? "1.0.0");

    private async System.Threading.Tasks.Task<AiToolContext> BuildMcpToolContextAsync()
    {
        // 在 UI 线程拍家庭快照，防止后台 HttpListener 线程并发遍历 ObservableCollection 抛 CollectionModified
        var snapshot = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(BuildAiSnapshot);
        return BuildMcpToolContextCore(snapshot);
    }

    private AiToolContext BuildMcpToolContext() => BuildMcpToolContextCore(BuildAiSnapshot());

    private AiToolContext BuildMcpToolContextCore(AiHomeSnapshot snapshot) => new()
    {
        Snapshot = snapshot,
        Client = () => _client,
        Log = Log,
        Refresh = () => LoadScenesAsync(),
        CaptureCamera = (camera, ct) => CameraFrameGrabber.CaptureAsync(this, camera, ct),
        MoveCameraPtz = (camera, request, capture, ct) => CameraPtzAction.RunAsync(this, camera, request, capture, ct),
        SupportsVision = true,
    };
}
