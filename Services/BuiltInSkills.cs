// Copyright (C) 2026 HellowBoy
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Linq;

namespace MiHomeHub.Services;

/// <summary>
/// MiHomeHub 内置的 8 个提示型技能（SKILL.md 纯文本，总计仅 ~7KB，几乎不增加安装包体积）。
/// 仅提供操作流程与排查指引，不执行任何外部脚本或命令。
/// </summary>
public static class BuiltInSkills
{
    public static readonly IReadOnlyList<AiSkill> All = new[]
    {
        Make("home-health-check", "全屋健康体检",
            "一次性排查离线设备、低电量/耗材预警以及场景与自动化的失效引用、空动作和停用状态。",
            """
            # 全屋健康体检

            当用户要求「体检 / 检查家里设备 / 看看有没有异常」时，按以下顺序执行：

            1. **离线设备诊断**：调用 `offline_diagnostics`（或读取 `mihomehub://home/summary`），按房间汇总离线设备，并标注是否已忽略启动提醒。
            2. **低电与耗材预警**：调用 `maintenance_alerts`，列出电量 ≤20% 或耗材即将到期的设备。
            3. **场景与自动化体检**：调用 `scene_health_check`，按「严重（设备缺失/无动作）→ 警告（设备离线/无触发）→ 提示（已停用/重名）」排序汇报。
            4. **输出建议**：用简洁列表给出问题摘要和下一步可执行的修复操作（如替换旧设备、忽略季节性设备提醒、开启停用自动化或更换电池）。
            """),

        Make("energy-tariff-advisor", "峰谷电价与能耗审计",
            "结合实时功率与峰谷分时电价配置，定位高耗电设备并给出错峰节能建议。",
            """
            # 峰谷电价与能耗审计

            当用户询问「现在哪台最耗电 / 电费怎么算 / 怎么省电」时：

            1. 调用 `energy_tariff_ranking`（可传 `top: 10`）获取实时总功率、当前时段（峰时/谷时/平价）、电价与日均估算。
            2. 按功率降序展示前几台高耗电设备，注明所在房间、实时功率与占比。
            3. 若当前处于峰时且存在大功率设备（空调、电暖器、热水器、烘干机等），给出具体的错峰或降功率建议。
            4. 提示用户可在首页 `数据看板 → 电价 · 排行` 中自定义本地峰谷电价与时段。
            """),

        Make("away-safety-check", "离家前安全检查",
            "离家前快速核查仍在线开启的灯具、空调、风扇、电暖器、插座、阀门及门锁状态。",
            """
            # 离家前安全检查

            当用户说「我要出门了 / 帮我做离家检查 / 看看还有啥没关」时：

            1. 调用 `away_check_status`，列出所有当前仍在线开启的灯具、空调、风扇、电暖器、插座、阀门及加湿/香薰设备。
            2. 若同时有门锁或门窗传感器信息，一并提醒当前锁定/闭合状态。
            3. **写操作前先确认**：不要未经确认直接批量关闭；列出清单后询问用户是否关闭全部或指定设备。
            4. 提示用户也可直接点击首页「离家检查」统计卡并点「全部关闭」一键处理。
            """),

        Make("scene-automation-architect", "场景与自动化编排助手",
            "指导选择手动场景、云端自动化、本机定时或本地联动，并在保存后检查重名与失效引用。",
            """
            # 场景与自动化编排助手

            帮用户新建或修改自动化时，先判断最合适的执行载体：

            - **手动场景**：一键批量控制多台设备（适合快捷操作、电脑状态联动或快捷键）。
            - **云端自动化**：依赖米家云端触发、希望电脑关机后也生效的规则。
            - **本机定时**：指定时刻 / 倒计时 / 循环任务，仅在本软件运行时触发。
            - **本地联动**：米家自动化里选不到的设备（如第三方/云云设备）状态触发联动，同样需软件保持运行。

            创建或修改完成后，调用 `scene_health_check` 核对是否引入了重名、无动作或引用失效设备的问题。
            """),

        Make("camera-patrol", "摄像头巡检助手",
            "按房间巡检在线摄像头，配合云台微调抓拍画面并给出简洁的安全摘要。",
            """
            # 摄像头巡检助手

            当用户说「帮我看看家里监控 / 巡检一下摄像头」时：

            1. 先列出所有摄像头并确认在线状态，标注离线或电池唤醒类设备。
            2. 对用户指定的摄像头按需抓拍当前画面；如用户要求调整视角，再执行小幅度云台转动后重新抓拍。
            3. 以房间为单位简明汇报所见画面与异常，不要臆测未成功抓拍的内容。
            4. 提醒：频繁唤醒电池摄像头/猫眼门锁会增加耗电，非必要避免连续抓拍。
            """),

        Make("floorplan-3d-designer", "3D 户型与摆设向导",
            "指导使用户型编辑器与 3D Home 进行房间分区、家具摆放、窗帘样式及设备位置绑定。",
            """
            # 3D 户型与摆设向导

            协助用户调整户型或 3D 场景时遵循：

            1. 先确认目标户型方案名称，避免误改其他家庭或未保存方案。
            2. 优先确定墙体与房间分区，再摆放大型家具（床/沙发/柜体），最后绑定灯具、窗帘与传感器位置。
            3. 窗帘支持 6 种样式（双开、单开左/右、卷帘、百叶帘、梦幻帘），可在设备详情里按设备单独配置。
            4. 修改完成后提醒用户在编辑器中核对门窗朝向与房间命名。
            """),

        Make("device-troubleshooter", "设备离线与局域网排查",
            "针对设备掉线、响应慢或局域网直连超时，提供系统化分层排查流程。",
            """
            # 设备离线与局域网排查

            当用户反馈「某台设备离线 / 控制没反应 / 本地控制连不上」时：

            1. 调用 `offline_diagnostics` 确认该设备当前在线状态及是否已忽略提醒。
            2. 按链路逐层排查：电源供电 → 蓝牙/Zigbee 网关信号 → 路由器 Wi-Fi / 2.4GHz 频段 → 米家云端状态。
            3. 若涉及局域网直连（`设置 → 设备 → 局域网本地控制优先`），检查是否同网段、是否存在有效的 `LocalIp` 与 32 位 `token`，并提示可点「检测本地设备」测延迟。
            4. 对季节性收纳设备（如冬/夏季电器），建议调用 `set_offline_alert_mute`（或在离线弹窗点「忽略提醒」）减少启动打扰。
            """),

        Make("mcp-onboarding", "外部 MCP 接入向导",
            "指导将 Cursor、Cherry Studio、Claude Desktop、Antigravity 等外部 AI 接入 MiHomeHub 本地 MCP 服务。",
            """
            # 外部 MCP 接入向导

            当用户询问「怎么把 MiHomeHub 接到 Cursor / Claude / Cherry Studio / 其他 AI」时：

            1. 引导用户打开 `设置 → AI → 本地 MCP 服务`（若无 AI 标签页，先在 `设置 → 关于` 连点版本号 5 次开启开发者模式）。
            2. 开启服务后点击「复制客户端配置」，将 JSON 粘贴到对应客户端的 MCP 配置文件即可。
            3. 解释三类标准能力：
               - **Resources**：`mihomehub://home/summary`、`mihomehub://devices/list`、`mihomehub://scenes/list`
               - **Prompts**：`home_health_check`、`energy_audit`、`away_check`
               - **Tools**：6 个只读诊断工具默认可用；开启「允许控制设备与场景」后额外开放收藏/静音及设备控制写工具。
            4. 安全说明：服务仅监听 `127.0.0.1`，强制校验 Bearer Token 与 Origin（防 DNS 重绑定）。
            """),
    };

    private static AiSkill Make(string id, string name, string description, string body) => new()
    {
        Id = id,
        Name = name,
        Description = description,
        Body = body.Trim(),
        Directory = "",
        Source = "builtin",
        Enabled = true,
        Files = [],
        InstalledAt = new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc),
    };

    public static bool TryFind(string key, out AiSkill skill)
    {
        skill = All.FirstOrDefault(s =>
            string.Equals(s.Id, key, StringComparison.OrdinalIgnoreCase)
            || string.Equals(s.Name, key, StringComparison.OrdinalIgnoreCase))!;
        return skill is not null;
    }
}
