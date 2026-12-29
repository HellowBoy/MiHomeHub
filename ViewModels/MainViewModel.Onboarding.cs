// Copyright (C) 2026 Feiyu
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeHub.Services;

namespace MiHomeHub.ViewModels;

/// <summary>引导教程里的一步内容（标题、副标题、图标及 3 条功能细节）。</summary>
public sealed record OnboardingStepItem(
    string Title,
    string Subtitle,
    string IconKey,
    string BadgeBrushKey,
    string AccentBrushKey,
    IReadOnlyList<OnboardingTipItem> Tips);

/// <summary>引导教程单步里的细节条目。</summary>
public sealed record OnboardingTipItem(string Title, string Detail);

public partial class MainViewModel
{
    /// <summary>引导教程步骤内容。</summary>
    public static IReadOnlyList<OnboardingStepItem> OnboardingSteps { get; } =
    [
        new(
            "欢迎使用 MiHomeHub",
            "你的桌面米家控制中心，更快、更清晰地管理全屋设备",
            "GeoHome", "AccentSoftBrush", "Accent2Brush",
            [
                new("多家庭与多账号", "顶部切换家庭或账户，支持客户分组、备注，长按头像即可拖动切换分组。"),
                new("本地运行与隐私", "凭据与个人配置仅存本机，匿名使用统计默认关闭，可在设置中随时调整。"),
                new("托盘与桌面常驻", "关闭窗口默认收进系统托盘，随时单击托盘图标或使用全局快捷键唤出。")
            ]),
        new(
            "首页与设备卡片",
            "一屏掌握设备开关、读数、离线与网络信号状态",
            "GeoGrid", "BlueSoftBrush", "BlueBrush",
            [
                new("信号强度与状态", "在线且有 RSSI 的设备会在名称后显示信号格，悬停查看连接方式、dBm、IP 与 MAC。"),
                new("多键开关与灯具", "可将多键开关拆分到对应房间，或标记为「灯」统一计入全屋灯光统计。"),
                new("右键与快捷操作", "右键设备卡片可编辑名称、图标、置顶、隐藏或进入详情控制面板。")
            ]),
        new(
            "智能场景与快捷键",
            "自动化联动、定时任务与全局热键，一键触达",
            "GeoScene", "PurpleSoftBrush", "PurpleBrush",
            [
                new("场景与自动执行", "支持手动场景、条件联动与本地联动，减少逐个点开关的繁琐操作。"),
                new("定时任务", "为灯光、插座、空调等设定周期定时，后台按时自动执行。"),
                new("全局快捷键", "在任意窗口按下快捷键即可唤出控制面板、桌面组件或语音输入。")
            ]),
        new(
            "小爱同学与语音控制",
            "文字指令、按住说话与音箱唤醒，多种方式下发",
            "GeoBolt", "GreenSoftBrush", "GreenBrush",
            [
                new("文字与问答指令", "点顶部「小爱同学」输入指令；控制类静默执行，问天气/时间等会出声回答。"),
                new("按住麦克风说话", "长按麦克风按钮或标题栏胶囊即可语音转文字并自动发送，松开完成。"),
                new("声纹图标唤醒音箱", "在支持唤醒的音箱上，按住左上角声纹图标唤醒，松开静默发送「退下」退出。")
            ]),
        new(
            "摄像头监控与回看",
            "多路实时画面、云台控制与云端 / SD 卡录像回看",
            "GeoCamera", "BlueSoftBrush", "BlueBrush",
            [
                new("多路同看与声音", "支持多路低占用同看、静音开关，声音中断时自动尝试重连。"),
                new("云台与对讲", "打开单路画面可拖动方向键转云台，按住对讲按钮即可实时喊话。"),
                new("云端与 SD 卡回看", "按日期筛选云端事件片段，或在 SD 卡时间轴拖动回看与录制保存。")
            ]),
        new(
            "极客版与个性化",
            "进阶网关工具、外观主题与随时重新引导入口",
            "GeoSliders", "PurpleSoftBrush", "PurpleBrush",
            [
                new("顶部「极客」直达", "检测到支持极客版的中枢网关后自动显示按钮，多网关时在线优先可手动选择。"),
                new("主题与桌面组件", "支持深浅主题与毛玻璃外观，可按需开启桌面设备分区与数据卡。"),
                new("随时重新引导", "在「设置 → 通用 → 引导教程」中，点击「重新引导」即可再次查看本教程。")
            ])
    ];

    /// <summary>引导教程浮层开关。</summary>
    [ObservableProperty] private bool _isOnboardingOpen;

    /// <summary>当前引导步骤索引（0 开始）。</summary>
    [ObservableProperty] private int _onboardingStepIndex;

    public int OnboardingStepCount => OnboardingSteps.Count;

    public OnboardingStepItem CurrentOnboardingStep =>
        OnboardingSteps[Math.Clamp(OnboardingStepIndex, 0, OnboardingSteps.Count - 1)];

    public bool CanOnboardingPrev => OnboardingStepIndex > 0;
    public bool IsOnboardingLastStep => OnboardingStepIndex >= OnboardingSteps.Count - 1;
    public string OnboardingStepText => $"{OnboardingStepIndex + 1} / {OnboardingSteps.Count}";
    public string OnboardingPrimaryText => IsOnboardingLastStep ? "开始使用" : "下一步";

    partial void OnOnboardingStepIndexChanged(int value)
    {
        OnPropertyChanged(nameof(CurrentOnboardingStep));
        OnPropertyChanged(nameof(CanOnboardingPrev));
        OnPropertyChanged(nameof(IsOnboardingLastStep));
        OnPropertyChanged(nameof(OnboardingStepText));
        OnPropertyChanged(nameof(OnboardingPrimaryText));
    }

    /// <summary>首次启动且尚未完成/跳过引导时自动弹出。</summary>
    public void TryAutoOpenOnboarding()
    {
        if (AppSettingsStore.OnboardingDone) return;
        if (IsForceUpdateOpen || IsOnboardingOpen) return;
        OnboardingStepIndex = 0;
        IsOnboardingOpen = true;
    }

    /// <summary>打开（或重新打开）功能引导教程。</summary>
    [RelayCommand]
    public void OpenOnboarding()
    {
        IsSettingsOpen = false;
        OnboardingStepIndex = 0;
        IsOnboardingOpen = true;
    }

    [RelayCommand]
    public void PrevOnboardingStep()
    {
        if (OnboardingStepIndex > 0) OnboardingStepIndex--;
    }

    [RelayCommand]
    public void NextOnboardingStep()
    {
        if (IsOnboardingLastStep)
        {
            CompleteOnboarding();
            return;
        }
        OnboardingStepIndex++;
    }

    [RelayCommand]
    public void SkipOnboarding() => CompleteOnboarding();

    private void CompleteOnboarding()
    {
        AppSettingsStore.SetOnboardingDone(true);
        IsOnboardingOpen = false;
    }
}
