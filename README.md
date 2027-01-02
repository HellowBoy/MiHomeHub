<div align="center">

# MiHomeHub

**把米家设备管得又好看、又好用的桌面控制中心**

深色玻璃拟态 · 深浅双主题 · 数据看板 · 桌面组件 · 摄像头实时画面

[![License](https://img.shields.io/badge/license-GPL--3.0--only-blue.svg)](LICENSE)
[![Release](https://img.shields.io/github/v/release/HellowBoy/MiHomeHub?color=27ae60&label=release)](https://github.com/HellowBoy/MiHomeHub/releases/latest)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4.svg)](https://dotnet.microsoft.com)
[![Avalonia](https://img.shields.io/badge/Avalonia-11.3-8B44D0.svg)](https://avaloniaui.net)
[![Platform](https://img.shields.io/badge/platform-Windows%20x64%20%7C%20macOS-0078D4.svg)](#快速开始)
[![Build](https://github.com/HellowBoy/MiHomeHub/actions/workflows/build.yml/badge.svg)](https://github.com/HellowBoy/MiHomeHub/actions/workflows/build.yml)

> 本仓库为 **[Feiyudevs/MiHomeHub](https://github.com/Feiyudevs/MiHomeHub)** 的分支（Fork）修改版（维护者：HellowBoy），保留原作者全部版权声明，继续依 **GPL-3.0-only** 许可证开源。

基于 **Avalonia 11 + .NET 10** 原生构建，一套 C# 代码同时产出 Windows 与 macOS。
扫码登录即可接管灯、空调、窗帘、开关、传感器、音箱、摄像头、场景与自动化。

</div>

<p align="center">
  <img src="docs/screenshots/hero.jpg" alt="MiHomeHub 控制中心与桌面组件同屏" width="100%">
</p>

## 功能

### 界面

- 深浅双主题共享同一套玻璃拟态：半透明卡片、分层圆角、克制的光影，两套配色各自成体系。
- 无边框窗口加自定义标题栏，标题栏与内容区无缝衔接，没有系统灰边。
- 每台设备自动拉取真机产品图，矢量图标兜底，灯带、筒灯、网关、电视一眼可辨。
- 房间、场景、设备的图标都能换 SVG 或 PNG，SVG 支持统一改色；不换也有按语义画好的线稿。
- 场景卡悬停浮起、电源键由灰转紫、抽屉从右侧滑入，点哪里都有回应。

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/screenshots/home-dark.png" alt="深色主题首页"><br>
      <sub><b>深色</b></sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/screenshots/home-light.png" alt="浅色主题首页"><br>
      <sub><b>浅色</b></sub>
    </td>
  </tr>
</table>

### 数据看板

- 温度、湿度、用电、用水、用气、水质、体重七张大卡，加 PM2.5、PM10、甲醛、TVOC、二氧化碳五张小卡，一屏读完整个家。
- 时间范围从今日逐小时到近一年，数据源可按房间或单台设备切，悬停能看到某一刻的数值。
- 看板上直接开关、拖动排序、调更新频率，「＋首页」「＋桌面」决定这张卡出现在哪。
- 没有对应设备时先铺示例预览，接入后自动换成真实读数。
- 同一套卡可钉到桌面，大小、底色与首页同源，曲线和读数跟着设备走。

### 控制

- 灯（亮度 / 色温 / 模式）、空调（模式 / 温度 / 风速 / 摆风）、窗帘（开合 / 暂停 / 百分比）、风扇（挡位 / 无级调速 / 摆风 / 模式）、开关插座、传感器、耗材寿命；只报累计电量的设备按本次开机折算平均功率。
- 摄像头实时画面由内置画面源（[go2rtc](https://github.com/AlexxIT/go2rtc)）局域网直连取流，不开浏览器、不装播放器、不依赖系统 HEVC；能听声音、截图 PNG、录像 MP4 加 WAV、独立窗口放大，云台机型可用方向键转镜头。
- 监控卡直接播实时画面，多台各摆一张，各自播放 / 停止 / 静音；门锁猫眼、带摄像头的家庭屏也能看。
- 控制面板按设备能力自动生成，滑杆、下拉该有就有，新设备不用等适配。
- 灯组、开关组统一开关并同步状态，单盏灯也能查出所属灯组的场景与自动化。
- 小爱音箱支持语音指令、音量与播放控制，曲目封面、进度与队列在主界面和媒体卡里可见。

### 自动化

- 场景与自动化可视化编辑：改名、启停、改图标、拖拽调整执行顺序、增删动作，触发条件与状态条件都能改，改完直写米家云端，手机 App 同步生效。
- 全局快捷键按顺序执行一串动作，比如「关灯 + 关空调 + 拉窗帘」，窗口收进托盘后照样生效。
- 托盘常驻、快捷菜单、开机自启，开机默认静默进托盘。
- 应用内检查更新、下载、安装，Windows 与 macOS 各走各的通道。

<p align="center">
  <img src="docs/screenshots/scene-editor.png" alt="自动化编辑" width="880">
</p>

### 桌面组件

设备、场景、空调、摄像头和仪表可以直接钉在桌面上，不打开窗口也能控制；卡片半透明，壁纸会从底下透上来。

- 五类卡片各管一摊：设备分区放开关与场景，媒体分区管音箱，空调分区调温度与风速，监控分区看画面，数据卡把十二个指标单独拎出来。
- 放什么自己挑，客厅的灯可以和书房的空调摆进同一张卡，不必按房间分组；多块屏分别记住位置和大小。
- 标题栏的 `6/8` 是「开着 6 个 / 共 8 个」，传感器读数直接印在设备行上，掉线的灰下去并标「离线」。
- 灯、插座、窗帘、空调直接点；空调在温度环里加减，监控卡点播放才取流，关掉即停。
- 四条边、四个角都能拖，拖过就记住，各组件保留最小尺寸。
- 右键一键智能排序，按类型聚拢、从设定方向铺满；排列规则可指定优先屏与起排方向，多屏也整齐。
- 底色浓度、纸白卡面、图标颜色都能调，换完立刻落到桌面。
- 默认嵌在壁纸层，不挡别的窗口；点图钉浮到最前，Windows 双击桌面即可隐藏 / 恢复，macOS 用 `Alt+Cmd+D`。

<p align="center">
  <img src="docs/screenshots/desktop-widgets.jpg" alt="桌面组件" width="880">
</p>

### 性能

- 整屏设备卡滑动复用而不重建，五十多台设备的房间照样跟手。
- 启动先用上次的设备快照铺满界面，再在后台刷新，不用对着转圈等。
- 产品图、设备能力、数据曲线都在后台算好再上屏。
- Windows 单文件自包含，不用装 .NET 运行时，双击即用。
- 收进托盘时整个界面被卸下而不是藏起来，桌面只留卡片，内存回落到几兆。

## 功能一览

| 分类 | 能力 |
| --- | --- |
| 账号 | 扫码登录、启动自动续期、退出即清空本机登录数据、公共电脑「仅本次生效」临时登录、多家庭切换 |
| 设备 | 房间分组、全局搜索、详情抽屉、状态轮询、离线标记、耗材与环境读数、自定义图标 |
| 控制 | 灯 / 空调 / 窗帘 / 风扇 / 摄像头属性 / 开关插座面板，设备组统一开关，空调功率估算 |
| 数据看板 | 七张大卡 + 五张小卡，范围与来源切换，编辑 / 排序 / 更新频率，一键投到桌面 |
| 摄像头 | 内置取流与解码、云台、声音、截图、录像、独立放大窗、桌面监控卡 |
| 场景 | 手动执行、可视化编辑、与米家云端双向同步 |
| 快捷键 | 全局组合键按顺序执行控制卡片，托盘状态同样生效 |
| 语音与音乐 | 小爱音箱语音指令、音量与播放控制、封面与进度、队列切换 |
| 桌面 | 五类组件、多显示器、智能排序、排列规则、任意改尺寸、外观自定义 |
| 外观 | 深浅双主题、纸白卡面、图标颜色与底色浓度、硬件加速开关 |
| 更新 | 应用内检查更新、一键下载安装，Windows 与 macOS 分通道 |

## 技术栈

| 项目 | 内容 |
| --- | --- |
| UI | Avalonia 11.3.9（Themes.Fluent、Svg.Skia） |
| 运行时 | .NET 10；Windows `win-x64` 自包含单文件，macOS `osx-x64` / `osx-arm64` |
| MVVM | CommunityToolkit.Mvvm 8.4.0 |
| 二维码 | QRCoder 1.6.0 |
| 摄像头 | 内置 go2rtc 画面源 + 平台解码（Windows 随包软解 / macOS VideoToolbox） |
| 构建 / 打包 | Windows：`build.cmd`、`package.cmd`、Inno Setup 6；macOS：`build/macos/*.sh`、`.dmg` |

性能上靠编译绑定、虚拟化网格复用卡片，缓存优先渲染、网络与曲线异步补齐，后台驻留时卸载界面树归还内存；发布不做裁剪。

## 快速开始

不想编译就直接下载：**[最新版安装包](https://github.com/HellowBoy/MiHomeHub/releases/latest)**
（Windows 安装包约 65 MB，免管理员装到当前用户目录，装好即用、无需 .NET 运行时）。

自己编译需要 Windows x64 与 .NET 10 SDK（版本由 `global.json` 固定），生成安装包还需 Inno Setup 6。

```bat
build.cmd                  :: 编译 + 单文件发布 + 启动
build.cmd -NoRun           :: 只编译
package.cmd                :: 按当前版本打包（exe + 安装包 + SHA256）
package.cmd -Bump patch    :: 升版本后打包
package.cmd -SkipInstaller :: 只出单文件 exe
```

产物是 `publish\sc-win-x64\MiHomeHub.exe`，只运行它、别跑 `bin\Release` 下的中间产物；完整流程见 [docs/一键编译与打包.md](docs/一键编译与打包.md)。

## macOS 版

同一套 C# / .NET 10 + Avalonia 代码也能编出 macOS 版，Windows 端一行不用改：设备控制、数据看板、桌面分区组件、全局快捷键、托盘、开机自启、摄像头与更新都可用。

```bash
bash build/macos/publish-test-build.sh            # 同时出 osx-arm64 与 osx-x64
bash build/macos/publish-test-build.sh --rid osx-arm64
```

产物在 `output/macos-build-next/<rid>/`，自签未公证，第一次打开需右键「打开」。桌面数据卡暂不支持；家庭屏这类要先唤醒麦克风的设备只有画面、没有声音。

## 使用

1. 运行程序，设置 → 账号 → 获取二维码，用米家 App 扫码登录。
2. 登录后自动同步家庭、房间、设备与场景，之后每次启动自动续期，不用反复扫码。

凭证存在 `%APPDATA%\Feiyu\MiHomeHub\auth.json`（Windows 用 DPAPI、macOS 用本机密钥派生的 AES-256-GCM 加密，换机器解不开）。**不要提交或分享**，详见 [SECURITY.md](docs/SECURITY.md)。

在别人电脑上用时，扫码前把登录面板里的「仅本次生效」打开：凭证只留在内存里，退出或关闭应用就什么都不剩，需要时重新扫码即可。

## 新增功能与本地 MCP 接入（v1.2+）

- **20 类设备实时矢量动画**：窗帘（6 样式）、台式电脑开机卡（显示器+主机双风扇与开机进度动画）、双区温控面板表盘（模式联动配色与室温/湿度读数）、现代吊灯体积光锥（含亮度/色温平滑过渡及标记灯具独立卡）、陶瓷香薰/加湿器（超声波雾柱与呼吸灯带）、多模网关拓扑脉冲、全品类传感器（人体雷达/门磁/玻璃温度计与水波湿度滴/光照/圆盘水浸涟漪/壁挂天然气卫士/吸顶烟感百叶）、智能门锁、晾衣架、阀门、空调、音箱、风扇、空气净化器、电暖器、扫地机、洗衣机/干衣机、热水器/饮水机、净水器、智能插座；离屏或静止自动停表。
- **8 个内置提示型 `SKILL.md` 技能**：全屋健康体检、峰谷电价与能耗审计、离家前安全检查、场景与自动化编排助手、摄像头巡检助手、3D 户型与摆设向导、设备离线与局域网排查、外部 MCP 接入向导（纯文本 ~8.7 KB，支持安装同名自定义技能覆盖）。
- **语音播报与 Kokoro-82M 离线多音色**：悬浮窗全部 3 类回复气泡默认自动播报；复用 `sherpa-onnx` 按需下载 **Kokoro-82M（Apache-2.0 可商用）** 多音色离线模型（8 中文 + 2 英文，不膨胀安装包），支持首句抢跑分句播报、后台预热与按「立即可用优先」自动排序。
- **首页与智能增强**：离线设备诊断与忽略提醒、低电/耗材汇总卡、常用收藏（含金色实心星标）与离家检查一键全关、峰谷电价与高耗电排行、多家庭快捷切换与独立看板布局、电脑状态联动、场景健康体检、局域网 miIO 本地控制优先、Webhook / MQTT HTTP 事件桥接。
- **托盘与外观**：托盘组件与托盘控制中心菜单实时跟随深色 / 浅色 / 毛玻璃三主题切换。
- **本地 HTTP MCP 服务**（`设置 → AI → 本地 MCP 服务`，默认关闭）：
  - 仅监听 `127.0.0.1`，强制 Bearer Token 与 `Origin` 防 DNS 重绑定校验，点击「复制客户端配置」即可接入 Cursor / Cherry Studio / Claude Desktop / Antigravity。
  - **Resources**：`mihomehub://home/summary`、`mihomehub://devices/list`、`mihomehub://scenes/list`。
  - **Prompts**：`home_health_check`、`energy_audit`、`away_check`。
  - **只读诊断 Tools**：`scene_health_check`、`energy_tariff_ranking`、`offline_diagnostics`、`list_favorites`、`away_check_status`、`maintenance_alerts`（另含原有查询工具）。
  - **受控写 Tools**（需勾选「允许控制设备与场景」）：`toggle_favorite_device`、`set_offline_alert_mute` 及设备/场景控制工具。

## 文档

- [功能更新记录](CHANGELOG.md)
- [构建与打包](docs/一键编译与打包.md)
- [贡献指南](docs/CONTRIBUTING.md) · [行为准则](docs/CODE_OF_CONDUCT.md)
- [安全说明](docs/SECURITY.md)

## 反馈与上游项目

本修改版遇到问题请在本仓库 [Issues](https://github.com/HellowBoy/MiHomeHub/issues) 反馈，并附带版本号与复现步骤。

原项目由 [Feiyudevs/MiHomeHub](https://github.com/Feiyudevs/MiHomeHub) 创建并维护，如需支持原作者请前往上游仓库查看说明。

## 致谢

- **[Feiyudevs/MiHomeHub](https://github.com/Feiyudevs/MiHomeHub)** —— 本分支基于该上游项目修改。
- **[Do1e/mijia-api](https://github.com/Do1e/mijia-api)** —— 米家云端 API 的 Python 实现，登录、签名与加解密流程移植自该项目。
- **[AlexxIT/go2rtc](https://github.com/AlexxIT/go2rtc)** —— 局域网取流的画面源，按平台内置一份用于摄像头实时画面。

上游以 GPL-3.0 发布，移植部分同样依 GPL-3.0 提供，版权归原作者所有，详见 [NOTICE](NOTICE)。

## 许可证

`GPL-3.0-only`，全文见 [LICENSE](LICENSE)。依据第 6 节：分发可执行文件时，对应源码可在
https://github.com/HellowBoy/MiHomeHub 获取，每个版本以 Git 标签固定，长期保留，不附加额外限制。

---

<div align="center">
<sub>本项目为非官方开源客户端，与小米、米家、美的、海尔、涂鸦、格力、石头、字节跳动（豆包）及微软（Edge）等品牌方均无隶属或合作关系，相关名称与商标归各自权利人所有。在线语音识别 / Edge 朗读等依赖第三方非官方在线接口的功能属于实验性能力，可能因服务端变更随时不可用。</sub>
</div>
