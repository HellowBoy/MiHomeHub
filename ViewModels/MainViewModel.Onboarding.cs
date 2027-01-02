// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy (modifications)
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeHub.Services;

namespace MiHomeHub.ViewModels;

/// <summary>引导教程的单步定义：指向主界面上的真实控件，配合聚光灯镂空与浮动说明卡逐步引导。</summary>
public sealed record OnboardingStepItem(
    string Title,
    string Subtitle,
    string ActionHint,
    string IconKey,
    string BadgeBrushKey,
    string AccentBrushKey,
    string TargetName,
    int? NavIndex,
    IReadOnlyList<OnboardingTipItem> Tips);

/// <summary>引导教程单步里的细节条目。</summary>
public sealed record OnboardingTipItem(string Title, string Detail);

public partial class MainViewModel
{
    /// <summary>逐步引导教程步骤（每步高亮主界面真实控件，可自动切换对应导航页）。</summary>
    public static IReadOnlyList<OnboardingStepItem> OnboardingSteps { get; } =
    [
        new(
            "多家庭与账号",
            "快捷切换多家庭并独立隔离看板布局，管理协助账号与备注。",
            "点击此胶囊打开账号面板",
            "GeoHome", "AccentSoftBrush", "Accent2Brush", "HomeChipBtn", null,
            [
                new("多家庭独立布局", "每个家庭可单独保存数据看板卡片顺序与显隐。"),
                new("协助账号与拖拽", "右击编辑备注，长按头像约 0.4 秒可拖拽换组。")
            ]),
        new(
            "小爱与语音播报",
            "点击输入文字指令；可在设置开启悬浮圆环（上滑 AI、下滑音箱）。",
            "点击打开小爱面板",
            "GeoBolt", "GreenSoftBrush", "GreenBrush", "XiaoAiBtn", null,
            [
                new("全回复默认播报", "悬浮窗回复均支持自动朗读、滚轮调音量与重播。"),
                new("Kokoro 离线多音色", "设置页按需下载开源可商用多音色，首句抢跑低延迟。")
            ]),
        new(
            "音乐快控",
            "展开控制音箱播放、切歌与音量，播放中可就地操作。",
            "点击展开音乐面板",
            "GeoSliders", "PurpleSoftBrush", "PurpleBrush", "MusicBtn", null,
            [
                new("就地切歌", "播放中胶囊内直接切歌或暂停。"),
                new("音量调节", "展开面板拖动滑块调音量。")
            ]),
        new(
            "极客版网关",
            "检测到中枢网关后显示，一键进入本地极客编排。",
            "点击直达极客版",
            "GeoBolt", "GreenSoftBrush", "GreenBrush", "GeekBtn", null,
            [
                new("自动检测", "支持极客版的中枢网关会自动显示此入口。"),
                new("在线优先", "多网关时在线网关排在最前。")
            ]),
        new(
            "搜索与数据看板",
            "即时过滤设备，双击大/小数据卡均支持居中放大与 Esc 还原。",
            "输入关键词过滤",
            "GeoSearch", "BlueSoftBrush", "BlueBrush", "SearchBox", null,
            [
                new("离线与能耗洞察", "支持离线诊断/忽略提醒、低电耗材汇总与峰谷电价排行。"),
                new("信号格详情", "悬停信号格查看 dBm / IP / MAC。")
            ]),
        new(
            "设备与专属动画",
            "集中管理全屋设备、收藏星标与离家检查一键全关。",
            "查看全屋设备卡片",
            "GeoGrid", "BlueSoftBrush", "BlueBrush", "NavHomeBtn", 0,
            [
                new("20 类设备动画", "含 6 样式窗帘、双区温控盘、台式开机卡、吊灯与全品类传感器。"),
                new("监控回看", "打开摄像头可多路同看、云台微调与时间轴回看。")
            ]),
        new(
            "智能与联动",
            "编排手动场景、本地联动、电脑状态联动与健康体检。",
            "管理智能场景与定时",
            "GeoScene", "PurpleSoftBrush", "PurpleBrush", "NavSceneBtn", 2,
            [
                new("体检与 PC 联动", "一键排查失效设备/空动作；支持锁屏/解锁/休眠触发场景。"),
                new("桥接与全局热键", "支持 Webhook/MQTT 事件桥接与任意窗口热键触发。")
            ]),
        new(
            "设置、MCP 与重看",
            "切换三套主题、配置本地 MCP 与 8 个内置技能，随时重看引导。",
            "打开设置面板",
            "GeoCog", "AccentSoftBrush", "Accent2Brush", "SettingsBtn", 0,
            [
                new("主题与本地控制", "深色 / 浅色 / 毛玻璃全联动，支持局域网 miIO 直连优先。"),
                new("开发者与重看", "关于页连点版本号 5 次开启 AI/MCP；通用页可重看引导。")
            ])
    ];

    /// <summary>引导教程开关。</summary>
    [ObservableProperty] private bool _isOnboardingOpen;

    /// <summary>当前引导步骤索引（0 开始）。</summary>
    [ObservableProperty] private int _onboardingStepIndex;

    public int OnboardingStepCount => OnboardingSteps.Count;

    public OnboardingStepItem CurrentOnboardingStep =>
        OnboardingSteps[Math.Clamp(OnboardingStepIndex, 0, OnboardingSteps.Count - 1)];

    public bool CanOnboardingPrev => OnboardingStepIndex > 0;
    public bool IsOnboardingLastStep => OnboardingStepIndex >= OnboardingSteps.Count - 1;
    public string OnboardingStepText => $"{OnboardingStepIndex + 1} / {OnboardingSteps.Count}";
    public string OnboardingPrimaryText => IsOnboardingLastStep ? "完成" : "下一步";

    partial void OnOnboardingStepIndexChanged(int value)
    {
        OnPropertyChanged(nameof(CurrentOnboardingStep));
        OnPropertyChanged(nameof(CanOnboardingPrev));
        OnPropertyChanged(nameof(IsOnboardingLastStep));
        OnPropertyChanged(nameof(OnboardingStepText));
        OnPropertyChanged(nameof(OnboardingPrimaryText));
    }

    /// <summary>首次启动且尚未完成/跳过引导时自动开启。</summary>
    public void TryAutoOpenOnboarding()
    {
        if (AppSettingsStore.OnboardingDone) return;
        if (IsForceUpdateOpen || IsOnboardingOpen) return;
        OnboardingStepIndex = 0;
        ApplyOnboardingStepNav();
        IsOnboardingOpen = true;
    }

    /// <summary>打开（或重新开始）逐步引导教程。</summary>
    [RelayCommand]
    public void OpenOnboarding()
    {
        IsSettingsOpen = false;
        OnboardingStepIndex = 0;
        ApplyOnboardingStepNav();
        IsOnboardingOpen = true;
    }

    [RelayCommand]
    public void PrevOnboardingStep()
    {
        if (OnboardingStepIndex <= 0) return;
        OnboardingStepIndex--;
        ApplyOnboardingStepNav();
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
        ApplyOnboardingStepNav();
    }

    [RelayCommand]
    public void SkipOnboarding() => CompleteOnboarding();

    private void ApplyOnboardingStepNav()
    {
        if (CurrentOnboardingStep.NavIndex is { } idx && SelectedNavIndex != idx)
            SelectedNavIndex = idx;
    }

    private void CompleteOnboarding()
    {
        AppSettingsStore.SetOnboardingDone(true);
        IsOnboardingOpen = false;
    }
}
