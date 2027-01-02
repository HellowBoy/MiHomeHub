# 更新记录（Changelog）

本文件记录 **[HellowBoy/MiHomeHub](https://github.com/HellowBoy/MiHomeHub)** 分支（`develop`）相对于上游 **[Feiyudevs/MiHomeHub](https://github.com/Feiyudevs/MiHomeHub)**（`main`）的主要功能新增与修复。

所有修改均保留原作者版权声明，并依据 **GPL-3.0-only** 许可证提供，详细合规说明见 [NOTICE](NOTICE) 与 [LICENSE](LICENSE)。

---

## [1.2.2] - 2027-01-01

### 新增
- **内置 8 个提示型 `SKILL.md` 技能**（总计 ~8.7 KB 纯文本，几乎不增加安装包体积）：
  - `home-health-check`（全屋健康体检）
  - `energy-tariff-advisor`（峰谷电价与能耗审计）
  - `away-safety-check`（离家前安全检查）
  - `scene-automation-architect`（场景与自动化编排助手）
  - `camera-patrol`（摄像头巡检助手）
  - `floorplan-3d-designer`（3D 户型与摆设向导）
  - `device-troubleshooter`（设备离线与局域网排查）
  - `mcp-onboarding`（外部 MCP 接入向导）
  - 支持用户安装同名自定义技能自动覆盖内置技能。

### 改进与修复（v1.2.2 后续）
- **重设计 6 类设备动画**：
  - **灯**：现代吊灯造型（吸顶盘、吊线、渐变圆顶灯罩、体积光锥与台面光斑反射），随亮度与色温平滑过渡。
  - **香薰机 / 加湿器**：极简陶瓷收口机身 + 呼吸灯带 + 核心超声波雾柱与 9 团渐显渐隐雾云。
  - **天然气卫士**：方圆壁挂面板 + 双圈金属格栅 + 底部状态灯带；正常态绿色呼吸，报警态跳动火焰与三层声波环。
  - **温湿度**：左侧带刻度玻璃温度计（呼吸液柱）+ 右侧裁剪水滴内动态晃动水波。
  - **水浸卫士**：3/4 视角圆盘机身 + 双金属探针；触发态渲染水洼、三层同心涟漪与下落水滴。
  - **烟感报警器**：吸顶式光学百叶圆顶；报警态渲染升腾烟雾团、红色脉冲环与告警灯眼。
- **修复部分设备未显示动画卡片**：补齐 `IsWaterLeakSensor`、`IsGasSensor`（排除燃气热水器）、`IsSmokeSensor`、`IsTempHumiditySensor`（排除空调/温控器/热水器）、`IsLightLuxSensor`、`ShowEnvSensorVisualCard`、`ShowStandaloneLightVisual`（覆盖标记为灯的开关/灯带），`IsDiffuserOrHumidifier` 补充匹配 `香蒸` / `aroma`。
- **GPL-3.0 第 5(a) 条合规完善**：对比 `main` 分支，为全部修改的 C# 文件补齐 `HellowBoy (modifications)` 修改声明（保留原作者版权），并新增本更新记录文件。
- **2027-01-02 后续完善（版本号保持 `1.2.2`）**：
  - **新增台式电脑开机卡动画**：新增 `PcBootVisual`（显示器 + 主机双风扇 + 电源脉冲/信号光点/进度条过渡），正确识别 `cddz.plug.pc*`、`电脑`、`主机` 等设备并从插座类排除。
  - **温控面板双区升级**：`ThermostatVisual` 升级为左侧 24 道刻度精密表盘 + 右侧模式状态胶囊/室温/湿度/舒适区间提示，去除双层冗余边框并联动 `AcModeLabel`。
  - **AI 小爱管家性能优化**：关闭窗口改为隐藏复用（退出/关闭开发模式时彻底销毁），将 SQLite 配置刷新移到后台异步执行，消除点击卡顿与闪烁。
  - **空气小卡双击放大样式统一**：将 `Border.AirCard` 全套样式移至全局 `MainWindowStyles.axaml`，与大卡居中放大效果完全一致。
  - **悬浮窗语音与 Kokoro 离线多音色 TTS**：
    - 全部 3 类悬浮窗回复气泡默认开启自动播报；修复 Edge 合成中静音失效、推断 SSML `xml:lang`、增加回退状态事件。
    - 修复下滑发给音箱先假报成功/吞掉错误/换行未清理问题；修复上滑发给 AI 连续竞态覆盖、直连指令缺 `try/catch` 及 `startIndex` 越界问题。
    - 接入 **Kokoro-82M** 多音色离线 TTS（Apache-2.0 可商用，按需下载约 125 MB，含 8 中文 + 2 英文音色）；支持首句抢跑分句播报、Edge 2.5s 快速握手超时、Kokoro 后台预热、按「立即可用优先」动态排序与未下载内联提示。
  - **更新引导教程**：同步更新 `MainViewModel.Onboarding.cs` 的 8 步引导内容，覆盖多家庭布局隔离、悬浮窗全回复播报与 Kokoro、双击大小卡放大、20 类设备动画、场景健康体检、PC 联动与本地 MCP/技能。

---

## [1.2.1] - 2027-01-01

### 新增
- 新增壁挂式温控面板圆盘动画（`ThermostatVisual`）。
- 重设计多模网关拓扑脉冲动画（`GatewayVisual`）。
- 补齐温湿度、光照度、人体雷达、水浸、烟感/燃气等传感器专属动画（`SensorVisual`）。
- **本地 HTTP MCP 服务升级**：
  - 新增标准 `Resources`（`mihomehub://home/summary`、`devices/list`、`scenes/list`）。
  - 新增标准 `Prompts`（`home_health_check`、`energy_audit`、`away_check`）。
  - 新增 `Origin` 防 DNS 重绑定校验（非本机来源返回 403）。
  - 新增 8 个原生工具：`scene_health_check`、`energy_tariff_ranking`、`offline_diagnostics`、`list_favorites`、`away_check_status`、`maintenance_alerts`、`toggle_favorite_device`、`set_offline_alert_mute`。
  - 完善设置页 MCP「接入说明」与 `README.md` 接入文档。

---

## [1.2.0] - 2027-01-01

### 新增
- 新增 **17 类米家常见设备实时动画控件**：晾衣架、阀门、灯光、空调、音箱、传感器、网关、香薰/加湿器、风扇、空气净化器、电暖器、扫地机、智能门锁、洗衣机/干衣机、热水器/饮水机、净水器、智能插座；连同 6 样式窗帘动画共覆盖 18 类设备。

### 修复
- 修复设备抽屉收藏后星标图标未切换为金色实心星（`#F5B841`）的问题。
- 修正预发布版本署名文案为 `HellowBoy (based on Feiyu)`。

---

## [1.1.9] - 2027-01-01

### 新增
- **首页与设备管理**：拆分「在线 / 离线」双区入口；离线设备诊断工具栏与忽略提醒（P0-1）；低电量与耗材到期汇总卡（P0-2）；常用收藏与离家检查一键全关（P0-3）。
- **能耗与多家庭**：峰谷分时电价配置与实时高耗电排行弹窗（P1-6）；多家庭快捷切换与按家庭独立保存看板布局（P1-7）。
- **智能与联动**：电脑状态联动（锁屏/解锁/休眠/唤醒/启动触发场景，P1-4）；场景与自动化「健康体检」弹窗（P2-8）；局域网 miIO 本地控制优先探测（P1-5）；Webhook / MQTT HTTP 事件桥接（P2-10）。
- **看板交互**：数据看板卡片支持双击居中放大、再次双击还原。

### 修复与优化
- 深度修复 3D Home 与户型编辑器多项交互与重命名问题。
- 修复托盘组件与托盘控制中心菜单跟随深色 / 浅色 / 毛玻璃三套主题切换。
- 修复本地联动延迟中止与定时执行空保护，完善事件桥接触发。
- 按统一规范优化设置页新增卡片与弹窗排版，移除冗余「主题与仪表盘预设」。

---

## [1.1.8] - 2026-12-30

### 新增与优化
- **窗帘控制与 6 样式动画**：双开、单开左收、单开右收、卷帘、百叶帘、梦幻帘按设备持久化；目标滑杆与轮询解耦、过滤 ±1% 抖动，动画按 `TravelSeconds` 匀速跟随目标并在暂停时冻结。
- **桌面小爱悬浮圆环**（默认关闭）：支持斜十字四象限滑动、贴边缩小、置顶保持与多状态配色气泡。
- **本地离线语音识别与双引擎播报**：集成 `sherpa-onnx`（Apache-2.0）Paraformer / SenseVoice 按需下载，保留豆包流式 2.0；新增本机 SAPI/OneCore + 在线 Edge TTS 播报与音色试听。
- **本软件界面控制与本地 MCP 服务**：新增 `AiHomeTools.App`、`FloatingAiCommandRouter` 与默认关闭的本机 `127.0.0.1` MCP 服务（Bearer Token 鉴权）。
- **引导与设置优化**：重做首次交互式引导，开发者模式默认关闭并支持密码保护，优化麦克风增益与电平测试。
