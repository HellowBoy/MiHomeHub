// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Threading.Tasks;

namespace MiHomeHub.Services.Speech;

/// <summary>
/// 统一的语音识别会话接口：云端豆包流式与本地 Sherpa-ONNX 共享同一生命周期，
/// 上层悬浮窗、小爱面板与 AI 管家无需关心底层引擎差异。
/// </summary>
public interface ISpeechSession : IDisposable
{
    event Action<string>? PartialText;
    event Action<string?>? Completed;
    event Action<string>? Failed;
    event Action<float>? Level;

    bool IsRunning { get; }

    Task StartAsync();
    Task StopAsync();
    void Abort();
}
