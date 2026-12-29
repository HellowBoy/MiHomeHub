// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System.Collections.Generic;
using System.Text.Json.Serialization;
using MiHomeHub.Models;

namespace MiHomeHub.Services;

/// <summary>通用紧凑格式 JSON 源生成上下文（无缩进，避免反射与重复创建 JsonSerializerOptions）。</summary>
[JsonSerializable(typeof(Dictionary<string, bool>))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(AuthData))]
[JsonSerializable(typeof(List<AccountRecord>))]
internal sealed partial class AppJsonContext : JsonSerializerContext;

/// <summary>通用缩进格式 JSON 源生成上下文（供落盘配置文件复用）。</summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AuthData))]
[JsonSerializable(typeof(IReadOnlyList<AccountRecord>))]
internal sealed partial class AppIndentedJsonContext : JsonSerializerContext;
