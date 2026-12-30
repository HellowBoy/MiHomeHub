// Copyright (C) 2026 Feiyu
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
            "家庭与账号",
            "切换家庭、管理协助账号与备注，长按头像可拖拽换组。",
            "点击此胶囊打开账号面板",
            "GeoHome", "AccentSoftBrush", "Accent2Brush", "HomeChipBtn", null,
            [
                new("协助账号与备注", "右击账号可编辑备注（保留原账号名）。"),
                new("长按拖拽换组", "长按头像约 0.4 秒抖动后可拖动换组。")
            ]),
        new(
            "小爱同学",
            "点击输入文字指令；长按桌面悬浮圆环说话，上滑 AI、下滑音箱。",
            "点击打开小爱面板",
            "GeoBolt", "GreenSoftBrush", "GreenBrush", "XiaoAiBtn", null,
            [
                new("顶部胶囊与悬浮圆环", "支持文字指令与桌面悬浮圆环长按语音。"),
                new("声纹唤醒", "按住面板左上角声纹图标唤醒音箱，松开退下。")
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
            "搜索与信号",
            "按名称或房间即时过滤，在线设备名称后显示信号格。",
            "输入关键词过滤",
            "GeoSearch", "BlueSoftBrush", "BlueBrush", "SearchBox", null,
            [
                new("实时搜索", "输入设备名或房间名即时过滤。"),
                new("信号格", "悬停信号格查看 dBm / IP / MAC。")
            ]),
        new(
            "设备卡片",
            "集中管理全屋设备，右键卡片可编辑、标灯或置顶。",
            "查看全屋设备卡片",
            "GeoGrid", "BlueSoftBrush", "BlueBrush", "NavHomeBtn", 0,
            [
                new("多键与标灯", "支持多键拆分与手动标灯统计。"),
                new("监控回看", "打开摄像头可多路同看与时间轴回看。")
            ]),
        new(
            "智能与快捷键",
            "创建场景、本地联动与定时，或绑定全局快捷键。",
            "管理智能场景与定时",
            "GeoScene", "PurpleSoftBrush", "PurpleBrush", "NavSceneBtn", 2,
            [
                new("场景与联动", "支持手动场景、条件与本地联动。"),
                new("全局热键", "在任意窗口一键唤出面板或语音。")
            ]),
        new(
            "设置与重看",
            "切换主题与隐私选项；随时在「通用 → 引导教程」重看。",
            "打开设置面板",
            "GeoCog", "AccentSoftBrush", "Accent2Brush", "SettingsBtn", 0,
            [
                new("主题与隐私", "支持深浅 / 毛玻璃主题与隐私开关。"),
                new("重新引导", "在设置通用页可再次逐步体验。")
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
