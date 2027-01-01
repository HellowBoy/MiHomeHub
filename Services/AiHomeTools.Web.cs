// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy (modifications)
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using MiHomeHub.Models;
using MiHomeHub.Services.Weather;

namespace MiHomeHub.Services;

/// <summary>
/// 与智能家居无关的通用工具：不挂任何家里的功能开关，日常对话与 MCP 随时可用。
/// </summary>
public static partial class AiHomeTools
{
    public static IReadOnlyList<AiToolSpec> GeneralSpecs { get; } =
    [
        new("read_link",
            "读取一个网页或 GitHub 仓库 / 目录 / 文件的内容（只读）：GitHub 仓库返回简介、Star、语言、顶层文件与 README，目录列出文件，文件返回正文；普通网页返回标题与正文纯文本。用户发来链接问「这是什么 / 做什么的 / 写了什么」或需要查资料时调它；不要拿 install_skill 当浏览器用（只有用户明确要安装技能时才调 install_skill）。",
            """
            {"type":"object","properties":{"url":{"type":"string","description":"要读取的链接（http / https），GitHub 也可以直接传 github.com/owner/repo 或 owner/repo"}},"required":["url"]}
            """),
        new("get_current_time",
            "获取本机当前的准确日期、时间、星期和时区。用户问「现在几点」「今天几号」「星期几」或需要精确时间判断时调用。",
            """
            {"type":"object","properties":{}}
            """),
        new("get_weather",
            "查询实时天气与未来几天预报（复用软件内置天气服务，支持全国城市离线匹配及海外城市）。city 可省略：省略时查询当前家庭在软件首页设置的城市。",
            """
            {"type":"object","properties":{"city":{"type":"string","description":"城市名（如 北京、上海、广州），可省略以使用软件当前设置的城市"}}}
            """),
    ];

    private static async Task<AiToolResult> ReadLinkToolAsync(AiToolCall call, CancellationToken ct)
    {
        var args = ParseArgs(call.ArgumentsJson);
        var url = ReadString(args, "url");
        if (url.Length == 0) return AiToolResult.Fail(call, "缺少 url");

        var result = await WebLinkReader.ReadAsync(url, ct).ConfigureAwait(false);
        return result.Ok
            ? new AiToolResult(call.Id, call.Name, true, result.Json)
            : AiToolResult.Fail(call, result.Error);
    }

    private static AiToolResult GetCurrentTimeTool(AiToolCall call)
    {
        var now = DateTimeOffset.Now;
        var weekday = now.DayOfWeek switch
        {
            DayOfWeek.Monday => "星期一",
            DayOfWeek.Tuesday => "星期二",
            DayOfWeek.Wednesday => "星期三",
            DayOfWeek.Thursday => "星期四",
            DayOfWeek.Friday => "星期五",
            DayOfWeek.Saturday => "星期六",
            _ => "星期日",
        };
        var payload = new JsonObject
        {
            ["date"] = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            ["time"] = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
            ["weekday"] = weekday,
            ["timezone"] = now.Offset.ToString(),
            ["formatted"] = $"{now:yyyy-MM-dd HH:mm:ss}（{weekday}）",
        };
        return new AiToolResult(call.Id, call.Name, true, payload.ToJsonString(Json));
    }

    private static async Task<AiToolResult> GetWeatherToolAsync(AiToolCall call, AiToolContext ctx)
    {
        var args = ParseArgs(call.ArgumentsJson);
        var requestedCity = ReadString(args, "city");

        string cityName;
        double lat;
        double lon;

        if (requestedCity.Length > 0)
        {
            var places = await WeatherData.SearchCitiesAsync(requestedCity, limit: 1).ConfigureAwait(false);
            if (places.Count == 0)
                return AiToolResult.Fail(call, $"没有找到城市「{requestedCity}」，请换个常见城市名再试");
            cityName = places[0].Display;
            lat = places[0].Lat;
            lon = places[0].Lon;
        }
        else
        {
            var saved = WeatherCityStore.Load(ctx.Snapshot.HomeId);
            cityName = saved.Name;
            lat = saved.Lat;
            lon = saved.Lon;
        }

        var forecast = await WeatherData.GetForecastAsync(lat, lon).ConfigureAwait(false);
        if (forecast is null)
            return AiToolResult.Fail(call, $"暂时无法获取「{cityName}」的天气数据，请检查网络后再试");

        var days = new JsonArray();
        foreach (var d in forecast.Days.Take(4))
        {
            days.Add(new JsonObject
            {
                ["date"] = d.Date,
                ["weather"] = WeatherData.Describe(d.Code),
                ["tempMinC"] = Math.Round(d.Tmin, 1),
                ["tempMaxC"] = Math.Round(d.Tmax, 1),
                ["rainChancePct"] = d.Pop,
            });
        }

        var payload = new JsonObject
        {
            ["city"] = cityName,
            ["currentTempC"] = Math.Round(forecast.CurrentTemp, 1),
            ["weather"] = WeatherData.Describe(forecast.CurrentCode),
            ["days"] = days,
        };

        if (forecast.Today is { } t)
        {
            if (!double.IsNaN(t.FeelsLike)) payload["feelsLikeC"] = Math.Round(t.FeelsLike, 1);
            if (!double.IsNaN(t.Humidity)) payload["humidityPct"] = Math.Round(t.Humidity, 0);
            if (!double.IsNaN(t.WindKmh))
            {
                payload["windKmh"] = Math.Round(t.WindKmh, 1);
                if (!double.IsNaN(t.WindDeg)) payload["windDir"] = WeatherData.WindDirText(t.WindDeg);
            }
            if (!string.IsNullOrWhiteSpace(t.Sunrise)) payload["sunrise"] = t.Sunrise;
            if (!string.IsNullOrWhiteSpace(t.Sunset)) payload["sunset"] = t.Sunset;
        }

        return new AiToolResult(call.Id, call.Name, true, payload.ToJsonString(Json));
    }
}
