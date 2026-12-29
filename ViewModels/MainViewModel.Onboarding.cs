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
            "家庭与多账号",
            "从这里切换家庭或管理多个账号",
            "操作提示：点击此胶囊打开账号面板，可切换家庭或管理协助账号与备注",
            "GeoHome", "AccentSoftBrush", "Accent2Brush", "HomeChipBtn", null,
            [
                new("协助账号与备注", "右击账号可编辑备注（保留原账号名），方便区分自己与协助账号的家庭。"),
                new("长按拖拽换组", "鼠标长按头像约 0.4 秒抖动后，可直接拖到另一个分组。")
            ]),
        new(
            "小爱同学与语音",
            "文字指令、桌面悬浮圆环与音箱唤醒都在这里",
            "操作提示：点击此胶囊打开文字面板；桌面悬浮圆环按住说话，上滑 AI 管家、下滑小爱同学、原地松手取消",
            "GeoBolt", "GreenSoftBrush", "GreenBrush", "XiaoAiBtn", null,
            [
                new("顶部胶囊与悬浮圆环", "点击顶部胶囊输入文字指令（控制静默、问答出声）；长按桌面悬浮圆环说话，上滑发给 AI 小爱管家、下滑发给小爱同学、原地松手取消；连点 2 次及以上按住可拖动位置。"),
                new("声纹图标唤醒音箱", "展开面板后，按住左上角声纹图标可唤醒音箱，松开静默发送「退下」退出。悬浮圆环可在「设置 → 桌面组件 → 桌面交互」中关闭。")
            ]),
        new(
            "音乐快控",
            "一键控制音箱播放、切歌与音量",
            "操作提示：点击「音乐」胶囊展开播放面板，播放中可直接切歌或暂停",
            "GeoSliders", "PurpleSoftBrush", "PurpleBrush", "MusicBtn", null,
            [
                new("就地切歌", "音箱正在播放时，胶囊内直接显示上一曲、暂停/播放与下一曲。"),
                new("音量调节", "展开面板后可拖动滑块调节音量，无需翻找设备详情页。")
            ]),
        new(
            "极客版中枢网关",
            "快速进入本地中枢网关极客版编排界面",
            "操作提示：点击「极客」胶囊直达网关极客界面，多网关时可手动选择",
            "GeoBolt", "GreenSoftBrush", "GreenBrush", "GeekBtn", null,
            [
                new("自动检测", "家庭中检测到支持极客版的中枢网关后，此按钮会自动出现在音乐右侧。"),
                new("在线优先", "多个网关时展开列表，在线网关排在最前并带有状态小图标。")
            ]),
        new(
            "搜索、刷新与信号状态",
            "快速定位设备并同步最新在线与网络状态",
            "操作提示：输入设备名或房间名即时过滤，点左侧刷新同步最新状态",
            "GeoSearch", "BlueSoftBrush", "BlueBrush", "SearchBox", null,
            [
                new("实时搜索", "输入设备名或房间名即时过滤卡片，清空即恢复全部。"),
                new("信号格与详情", "左侧刷新可强制同步；在线且有 RSSI 的设备在名称后显示信号格，悬停看 dBm / IP / MAC。")
            ]),
        new(
            "首页与设备卡片",
            "集中查看设备状态，右键即可管理每张卡片",
            "操作提示：点击左侧「首页」查看全屋卡片，右键卡片可编辑或置顶",
            "GeoGrid", "BlueSoftBrush", "BlueBrush", "NavHomeBtn", 0,
            [
                new("多键开关与标灯", "支持把多键开关拆分到对应房间，或标记为「灯」计入全屋灯光统计。"),
                new("监控与回看", "在设备页打开摄像头可多路同看、转云台、对讲，并查看云端 / SD 卡时间轴回看。")
            ]),
        new(
            "智能场景与快捷键",
            "把常用操作编成场景联动，或绑定全局快捷键",
            "操作提示：点击左侧「智能」管理场景与定时，下方可配全局快捷键",
            "GeoScene", "PurpleSoftBrush", "PurpleBrush", "NavSceneBtn", 2,
            [
                new("场景与本地联动", "支持手动场景、条件联动、本地联动与周期定时任务。"),
                new("全局热键", "下方「快捷键」可设置组合键，在任意窗口一键唤出面板、桌面组件或语音。")
            ]),
        new(
            "设置与重新引导",
            "自定义主题外观、隐私偏好，或随时重看本教程",
            "操作提示：点击右上角齿轮打开设置，在「通用 → 引导教程」可重新引导",
            "GeoCog", "AccentSoftBrush", "Accent2Brush", "SettingsBtn", 0,
            [
                new("主题与隐私", "支持深浅 / 毛玻璃主题；匿名统计与桌面设备分区默认关闭，可按需开启。"),
                new("随时重新引导", "在「设置 → 通用 → 引导教程」点击「重新引导」即可再次逐步体验。")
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
    public string OnboardingPrimaryText => IsOnboardingLastStep ? "完成引导" : "下一步";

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
