// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy (modifications)
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MiHomeHub.Controls;
using MiHomeHub.ViewModels;

namespace MiHomeHub.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
        TrendBoard.AddHandler(PointerPressedEvent, OnTrendCardPressed, RoutingStrategies.Tunnel);
        TrendQuickRow.AddHandler(PointerPressedEvent, OnTrendCardPressed, RoutingStrategies.Tunnel);
    }

    /// <summary>双击数据看板中的任意卡片，居中放大显示；再次双击或点空白/Esc 还原。</summary>
    private void OnTrendCardPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount < 2) return;
        if (e.Source is not Visual source) return;
        // 卡片内部的按钮 / 下拉 / 滑杆 / 输入框 / 滚动条不触发放大
        if (source is Button || source.FindAncestorOfType<Button>() is not null ||
            source is ComboBox || source.FindAncestorOfType<ComboBox>() is not null ||
            source is Slider || source.FindAncestorOfType<Slider>() is not null ||
            source is TextBox || source.FindAncestorOfType<TextBox>() is not null ||
            source is ToggleButton || source.FindAncestorOfType<ToggleButton>() is not null ||
            source is OptionPicker || source.FindAncestorOfType<OptionPicker>() is not null ||
            source is ScrollBar || source.FindAncestorOfType<ScrollBar>() is not null)
            return;

        ContentControl? card = null;
        if (sender is TrendBoardPanel board)
        {
            foreach (var child in board.Children)
            {
                if (child is ContentControl cc && cc.IsVisible &&
                    (ReferenceEquals(source, cc) || source.GetVisualAncestors().Contains(cc)))
                {
                    card = cc;
                    break;
                }
            }
        }
        else
        {
            // 单卡模式下，向上找到直接挂有 ContentTemplate 的趋势卡 ContentControl
            card = source.FindAncestorOfType<ContentControl>();
            while (card != null && card.ContentTemplate == null)
                card = card.FindAncestorOfType<ContentControl>();
        }

        if (card?.ContentTemplate == null || card.Content == null) return;
        if (TopLevel.GetTopLevel(this) is not MainWindow win) return;

        var isSmall = TrendBoardPanel.GetSmallCard(card);
        win.ShowZoomedTrendCard(card, isSmall);
        e.Handled = true;
    }

    private void OnGotoScenes(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.SelectedNavIndex = 2;
    }

    
    private void OnGotoRooms(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) vm.ShowAllDevices();
    }

    /// <summary>「在线设备」卡右侧「离线」标签：独立打开离线设备清单，不触发外层按钮的在线清单。</summary>
    private void OnOfflineTagPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (DataContext is MainViewModel vm)
            vm.OpenOfflineListCommand.Execute(null);
    }

    /// <summary>「数据看板」标题行双击：真实数据 ⇄ 演示数据。</summary>
    private void OnTrendHeaderPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount >= 2 && DataContext is MainViewModel vm)
        {
            // 标题旁的「编辑」按钮不算标题：连着点两下按钮不该顺手把首页切成演示数据
            if (e.Source is Visual source &&
                (source is Button || source.FindAncestorOfType<Button>() is not null)) return;
            vm.ToggleTrendPreview();
        }
    }

    // ───────────────────────── 天气胶囊：点击弹出城市选择弹窗 ─────────────────────────
    // 弹窗正文、搜索防抖、Esc / 点选城市都搬到了 WeatherCityDialogView；
    // 胶囊这里只负责把弹窗打开，避免再出现「鼠标移过去自动弹浮层、往下列表挪就被收掉」的问题。

    private void OnWeatherChipPressed(object? sender, PointerPressedEventArgs e)
        => (DataContext as MainViewModel)?.OpenWeatherPickerCommand.Execute(null);

    /// <summary>天气卡右上角的设置（齿轮）：和天气胶囊走同一条入口，开主界面里的城市弹窗。</summary>
    private void OnWeatherCardChangeCity(object? sender, EventArgs e)
        => (DataContext as MainViewModel)?.OpenWeatherPickerCommand.Execute(null);
}
