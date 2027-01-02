// Copyright (C) 2026 Feiyu
// Copyright (C) 2026-2027 HellowBoy (modifications)
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MiHomeHub.Models;
using MiHomeHub.Services;
using MiHomeHub.Services.Speech;
using NAudio.Wave;

namespace MiHomeHub.ViewModels;

/// <summary>
/// 设置 → AI → 语音识别：语音引擎与凭证。
/// <para>
/// 引擎是下拉选的，目录在 <see cref="SpeechEngines.All"/>；改动即时落盘，
/// 小爱同学和 AI 管家下一次按麦克风就按新配置走。
/// </para>
/// </summary>
public partial class SpeechSettingsVm : ObservableObject
{
    public IReadOnlyList<OptionItem> EngineOptions { get; } =
        SpeechEngines.All.Select(e => new OptionItem { Label = e.Label, Value = e.Key }).ToList();

    public IReadOnlyList<OptionItem> MicDeviceOptions { get; private set; } =
        MicInputHelper.ListInputDevices()
            .Select(d => new OptionItem { Label = d.Name, Value = d.DeviceNumber.ToString() })
            .ToList();

    [ObservableProperty] private string _engineKey = SpeechEngines.DefaultKey;
    [ObservableProperty] private string _micDeviceKey = MicInputHelper.SystemDefaultDevice.ToString();
    [ObservableProperty] private int _autoSpeakVolume = AppSettingsStore.AiFloatAutoSpeakVolume;
    [ObservableProperty] private string _autoSpeakVoiceKey = AppSettingsStore.AiFloatAutoSpeakVoice;

    public IReadOnlyList<OptionItem> AutoSpeakVoiceOptions { get; private set; } =
        TtsVoiceCatalog.GetAllVoices().Select(v => new OptionItem { Label = v.Label, Value = v.Key }).ToList();

    public string AutoSpeakVolumeText => $"{AutoSpeakVolume}%";

    [ObservableProperty] private string _voiceHintText = "";
    public bool ShowVoiceHint => !string.IsNullOrWhiteSpace(VoiceHintText);

    partial void OnVoiceHintTextChanged(string value) => OnPropertyChanged(nameof(ShowVoiceHint));

    private void UpdateVoiceHintForSelection(string? key)
    {
        if (TtsVoiceCatalog.IsKokoroVoice(key) && !LocalTtsModelManager.IsKokoroInstalled())
            VoiceHintText = "当前所选为 Kokoro 离线音色，模型尚未下载，试听/播报将暂用系统默认语音；请先点击下方「下载」按钮。";
        else
            VoiceHintText = "";
    }

    private void RefreshVoiceOptions()
    {
        var current = AutoSpeakVoiceKey;
        AutoSpeakVoiceOptions = TtsVoiceCatalog.GetAllVoices()
            .Select(v => new OptionItem { Label = v.Label, Value = v.Key }).ToList();
        OnPropertyChanged(nameof(AutoSpeakVoiceOptions));
        if (!string.IsNullOrEmpty(current))
            AutoSpeakVoiceKey = current;
    }

    partial void OnAutoSpeakVoiceKeyChanged(string value)
    {
        if (_loading || string.IsNullOrWhiteSpace(value)) return;
        AppSettingsStore.SetAiFloatAutoSpeakVoice(value);
        UpdateVoiceHintForSelection(value);
        if (TtsVoiceCatalog.IsKokoroVoice(value))
            KokoroTtsPlayer.WarmUpAsync();
    }

    partial void OnAutoSpeakVolumeChanged(int value)
    {
        var clamped = Math.Clamp(value, 0, 100);
        if (clamped != value)
        {
            AutoSpeakVolume = clamped;
            return;
        }
        OnPropertyChanged(nameof(AutoSpeakVolumeText));
        if (_loading) return;
        AppSettingsStore.SetAiFloatAutoSpeakVolume(clamped);
        TtsService.SetVolume(clamped);
    }

    [ObservableProperty] private bool _isDownloadingKokoro;
    [ObservableProperty] private double _kokoroDownloadPercent;
    [ObservableProperty] private string _kokoroStatusText = "";
    private CancellationTokenSource? _kokoroDownloadCts;

    public bool IsKokoroInstalled => LocalTtsModelManager.IsKokoroInstalled();
    public bool ShowKokoroDownloadBtn => !IsKokoroInstalled && !IsDownloadingKokoro;
    public bool ShowKokoroDeleteBtn => IsKokoroInstalled && !IsDownloadingKokoro;

    partial void OnIsDownloadingKokoroChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowKokoroDownloadBtn));
        OnPropertyChanged(nameof(ShowKokoroDeleteBtn));
    }

    private void RefreshKokoroStatus()
    {
        OnPropertyChanged(nameof(IsKokoroInstalled));
        OnPropertyChanged(nameof(ShowKokoroDownloadBtn));
        OnPropertyChanged(nameof(ShowKokoroDeleteBtn));
        KokoroStatusText = IsKokoroInstalled
            ? $"已安装（{LocalTtsModelManager.GetKokoroInstalledSizeText()}，含 8 中文 + 2 英文音色）"
            : $"未安装（{LocalTtsModelManager.KokoroApproxSizeText}，Apache-2.0 可商用，按需下载）";
    }

    [RelayCommand]
    private async Task DownloadKokoroAsync()
    {
        if (IsDownloadingKokoro) return;
        IsDownloadingKokoro = true;
        KokoroDownloadPercent = 0;
        KokoroStatusText = "准备下载 Kokoro 离线多音色模型…";
        _kokoroDownloadCts = new CancellationTokenSource();
        var progress = new Progress<(double Percent, string Status)>(p =>
        {
            KokoroDownloadPercent = p.Percent;
            KokoroStatusText = p.Status;
        });
        try
        {
            await LocalTtsModelManager.DownloadAndInstallKokoroAsync(progress, _kokoroDownloadCts.Token);
            RefreshKokoroStatus();
            RefreshVoiceOptions();
            UpdateVoiceHintForSelection(AutoSpeakVoiceKey);
        }
        catch (OperationCanceledException)
        {
            KokoroStatusText = "已取消下载";
        }
        catch (Exception ex)
        {
            KokoroStatusText = $"下载失败：{ex.Message}";
        }
        finally
        {
            _kokoroDownloadCts?.Dispose();
            _kokoroDownloadCts = null;
            IsDownloadingKokoro = false;
        }
    }

    [RelayCommand]
    private void CancelKokoroDownload() => _kokoroDownloadCts?.Cancel();

    [RelayCommand]
    private void DeleteKokoro()
    {
        try
        {
            LocalTtsModelManager.DeleteKokoro();
            RefreshKokoroStatus();
            RefreshVoiceOptions();
            UpdateVoiceHintForSelection(AutoSpeakVoiceKey);
        }
        catch (Exception ex)
        {
            KokoroStatusText = $"卸载失败：{ex.Message}";
        }
    }

    [RelayCommand]
    private void PreviewAutoSpeak()
    {
        var sample = AutoSpeakVoiceKey.Contains("Zira", StringComparison.OrdinalIgnoreCase)
                     || AutoSpeakVoiceKey.Contains("en-US", StringComparison.OrdinalIgnoreCase)
                     || AutoSpeakVoiceKey.Contains("en-GB", StringComparison.OrdinalIgnoreCase)
            ? "Hello, the current voice and volume are ready."
            : "你好，当前播报音色和音量已就绪";
        TtsService.Speak(sample);
    }
    [ObservableProperty] private string _token = "";
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private bool _statusIsError;
    [ObservableProperty] private bool _isTesting;
    [ObservableProperty] private bool _isDownloadingModel;
    [ObservableProperty] private double _modelDownloadPercent;
    [ObservableProperty] private string _modelStatusText = "";
    [ObservableProperty] private bool _isMicTesting;
    [ObservableProperty] private double _micTestLevel;
    [ObservableProperty] private string _micTestStatus = "点击右侧「测试」说话，确认所选麦克风有正常电平";
    private WaveInEvent? _micTestWave;
    private double _micTestPeakRms;
    private CancellationTokenSource? _downloadCts;

    public string MicTestButtonText => IsMicTesting ? "停止" : "测试";

    partial void OnIsMicTestingChanged(bool value) => OnPropertyChanged(nameof(MicTestButtonText));

    public bool IsLocalEngine => LocalAsrModelManager.IsLocalEngine(EngineKey);
    public bool IsCloudEngine => !IsLocalEngine;
    public bool IsLocalModelInstalled => LocalAsrModelManager.IsInstalled(EngineKey);
    public string LocalModelSizeText => LocalAsrModelManager.GetInstalledSizeText(EngineKey);
    public string LocalModelApproxSize => LocalAsrModelManager.Find(EngineKey)?.ApproxSizeText ?? "";
    public bool ShowLocalDownloadBtn => IsLocalEngine && !IsLocalModelInstalled && !IsDownloadingModel;
    public bool ShowLocalDeleteBtn => IsLocalEngine && IsLocalModelInstalled && !IsDownloadingModel;

    /// <summary>AI 管家窗口里的语音设置浮层是否展开；主设置里不用这个状态。</summary>
    [ObservableProperty] private bool _isConfigOpen;

    /// <summary>Access Token 是否明文显示；小眼睛点一下切换，默认掩码。</summary>
    [ObservableProperty] private bool _showToken;

    /// <summary>直接绑 TextBox.PasswordChar：明文给 '\0'，掩码给 ●。</summary>
    public char TokenMask => ShowToken ? '\0' : '●';

    partial void OnShowTokenChanged(bool value) => OnPropertyChanged(nameof(TokenMask));

    [RelayCommand]
    private void ToggleShowToken() => ShowToken = !ShowToken;

    /// <summary>AI 管家窗口内打开语音设置：先重读磁盘，别拿着旧凭证。</summary>
    [RelayCommand]
    private void OpenConfig()
    {
        Reload();
        IsConfigOpen = true;
    }

    [RelayCommand]
    private void CloseConfig() => IsConfigOpen = false;

    /// <summary>「获取密钥」：用系统浏览器打开当前引擎控制台。</summary>
    [RelayCommand]
    private void OpenConsole()
    {
        var url = ConsoleUrl;
        if (string.IsNullOrWhiteSpace(url)) return;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
            // 拉不起浏览器不影响配置，静默放过
        }
    }

    /// <summary>选中引擎的一句说明，显示在下拉下面。</summary>
    public string EngineNote => SpeechEngines.Find(EngineKey).Note;

    /// <summary>所选引擎的接口地址（只读展示，和其他模型配置页的「接口地址」同一位置）。</summary>
    public string SpeechUrl => SpeechEngines.Find(EngineKey).Url;

    /// <summary>所选引擎的模型 / 资源 ID（只读展示，对应「模型」一行）。</summary>
    public string ResourceId => SpeechEngines.Find(EngineKey).ResourceId;

    /// <summary>当前引擎的密钥获取页，设置页那颗「获取密钥」按钮跳这里。</summary>
    public string ConsoleUrl => SpeechEngines.Find(EngineKey).ConsoleUrl;

    /// <summary>显示在配置页里的整行文案：前面带上「获取密钥」。</summary>
    public string ConsoleUrlText => string.IsNullOrWhiteSpace(ConsoleUrl) ? "" : $"获取密钥：{ConsoleUrl}";

    [RelayCommand]
    private void SaveConfig()
    {
        Persist();
        if (!StatusIsError) IsConfigOpen = false;
    }

    public bool StatusIsOk => !StatusIsError && !string.IsNullOrEmpty(StatusText);

    public bool IsConfigured => SpeechConfigStore.IsConfigured;

    private bool _loading;

    public SpeechSettingsVm() => Reload();

    /// <summary>打开设置页时重读磁盘，别让两个实例各写各的。</summary>
    public void Reload()
    {
        StopMicTest();
        MicDeviceOptions = MicInputHelper.ListInputDevices()
            .Select(d => new OptionItem { Label = d.Name, Value = d.DeviceNumber.ToString() })
            .ToList();
        OnPropertyChanged(nameof(MicDeviceOptions));
        SpeechConfigStore.RefreshFromDisk();
        var config = SpeechConfigStore.Current;
        _loading = true;
        EngineKey = SpeechEngines.Find(config.Engine).Key;
        var validMic = MicInputHelper.ClampDeviceNumber(config.MicDeviceNumber);
        MicDeviceKey = validMic.ToString();
        AutoSpeakVoiceOptions = TtsVoiceCatalog.GetAllVoices()
            .Select(v => new OptionItem { Label = v.Label, Value = v.Key }).ToList();
        OnPropertyChanged(nameof(AutoSpeakVoiceOptions));
        AutoSpeakVoiceKey = AppSettingsStore.AiFloatAutoSpeakVoice;
        RefreshKokoroStatus();
        UpdateVoiceHintForSelection(AutoSpeakVoiceKey);
        AutoSpeakVolume = AppSettingsStore.AiFloatAutoSpeakVolume;
        Token = config.Token;
        _loading = false;
        ShowToken = false;
        StatusIsError = false;
        StatusText = config.IsConfigured ? "已配置" : "";
        OnPropertyChanged(nameof(StatusIsOk));
        OnPropertyChanged(nameof(IsConfigured));
        OnPropertyChanged(nameof(EngineNote));
        OnPropertyChanged(nameof(ConsoleUrl));
        OnPropertyChanged(nameof(ConsoleUrlText));
        OnPropertyChanged(nameof(SpeechUrl));
        OnPropertyChanged(nameof(ResourceId));
        RefreshLocalModelState();
    }

    partial void OnEngineKeyChanged(string value)
    {
        OnPropertyChanged(nameof(EngineNote));
        OnPropertyChanged(nameof(ConsoleUrl));
        OnPropertyChanged(nameof(ConsoleUrlText));
        OnPropertyChanged(nameof(SpeechUrl));
        OnPropertyChanged(nameof(ResourceId));
        RefreshLocalModelState();
        Persist();
    }

    partial void OnMicDeviceKeyChanged(string value)
    {
        StopMicTest();
        Persist();
    }

    [RelayCommand]
    private void ToggleMicTest()
    {
        if (IsMicTesting)
        {
            StopMicTest();
            return;
        }
        if (!OperatingSystem.IsWindows())
        {
            MicTestStatus = "当前平台暂不支持麦克风测试";
            return;
        }

        try
        {
            var dev = MicInputHelper.ClampDeviceNumber(
                int.TryParse(MicDeviceKey, out var idx) ? idx : MicInputHelper.SystemDefaultDevice);
            _micTestPeakRms = 0;
            MicTestLevel = 0;
            var wave = new WaveInEvent
            {
                DeviceNumber = dev,
                WaveFormat = new WaveFormat(16000, 16, 1),
                BufferMilliseconds = 50,
                NumberOfBuffers = 4,
            };
            wave.DataAvailable += OnMicTestData;
            wave.StartRecording();
            _micTestWave = wave;
            IsMicTesting = true;
            MicTestStatus = $"正在监听：{MicInputHelper.DescribeDevice(dev)}，请说话…";
        }
        catch (Exception ex)
        {
            StopMicTest();
            MicTestStatus = $"无法打开麦克风：{ex.Message}";
        }
    }

    private void OnMicTestData(object? sender, WaveInEventArgs e)
    {
        var count = e.BytesRecorded / 2;
        if (count <= 0) return;
        double sum = 0;
        for (var i = 0; i < count; i++)
        {
            var s = (short)((e.Buffer[i * 2] & 0xFF) | (e.Buffer[i * 2 + 1] << 8));
            var n = s / 32768.0;
            sum += n * n;
        }
        var rawRms = Math.Sqrt(sum / count);
        if (rawRms > _micTestPeakRms) _micTestPeakRms = rawRms;
        var pct = Math.Clamp(rawRms * 380.0, 0, 100);

        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (!IsMicTesting) return;
            MicTestLevel = pct;
            MicTestStatus = _micTestPeakRms switch
            {
                < 0.005 => "未检测到明显声音，请确认是否选错麦克风或已静音",
                < 0.025 => "收音偏小，建议靠近麦克风或调高系统输入音量",
                _ => "收音正常",
            };
        });
    }

    private void StopMicTest()
    {
        var wave = _micTestWave;
        _micTestWave = null;
        if (wave is not null)
        {
            wave.DataAvailable -= OnMicTestData;
            try { wave.StopRecording(); } catch { }
            try { wave.Dispose(); } catch { }
        }
        IsMicTesting = false;
        MicTestLevel = 0;
        if (wave is not null)
        {
            MicTestStatus = _micTestPeakRms switch
            {
                < 0.005 => "上次测试几乎无声音，请检查麦克风选择",
                < 0.025 => "上次测试收音偏小",
                _ => "上次测试收音正常",
            };
        }
    }

    partial void OnIsDownloadingModelChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowLocalDownloadBtn));
        OnPropertyChanged(nameof(ShowLocalDeleteBtn));
    }

    private void RefreshLocalModelState()
    {
        OnPropertyChanged(nameof(IsLocalEngine));
        OnPropertyChanged(nameof(IsCloudEngine));
        OnPropertyChanged(nameof(IsLocalModelInstalled));
        OnPropertyChanged(nameof(LocalModelSizeText));
        OnPropertyChanged(nameof(LocalModelApproxSize));
        OnPropertyChanged(nameof(ShowLocalDownloadBtn));
        OnPropertyChanged(nameof(ShowLocalDeleteBtn));
        if (IsLocalEngine && !IsDownloadingModel)
        {
            ModelStatusText = IsLocalModelInstalled
                ? $"已下载（{LocalModelSizeText}），离线可用"
                : $"未下载（约 {LocalModelApproxSize.Replace("约 ", "")}），点击右侧一键下载";
        }
        else if (!IsLocalEngine)
        {
            ModelStatusText = "";
        }
    }

    [RelayCommand]
    private async Task DownloadLocalModelAsync()
    {
        if (IsDownloadingModel || !IsLocalEngine) return;
        IsDownloadingModel = true;
        ModelDownloadPercent = 0;
        StatusIsError = false;
        _downloadCts = new CancellationTokenSource();
        var key = EngineKey;
        try
        {
            var progress = new Progress<(double Percent, string Status)>(p =>
            {
                ModelDownloadPercent = p.Percent;
                ModelStatusText = p.Status;
            });
            await LocalAsrModelManager.DownloadAndInstallAsync(key, progress, _downloadCts.Token);
            StatusIsError = false;
            StatusText = "本地模型已就绪";
        }
        catch (OperationCanceledException)
        {
            ModelStatusText = "已取消下载";
        }
        catch (Exception ex)
        {
            StatusIsError = true;
            ModelStatusText = $"下载失败：{ex.Message}";
        }
        finally
        {
            _downloadCts?.Dispose();
            _downloadCts = null;
            IsDownloadingModel = false;
            RefreshLocalModelState();
            OnPropertyChanged(nameof(IsConfigured));
        }
    }

    [RelayCommand]
    private void CancelModelDownload() => _downloadCts?.Cancel();

    [RelayCommand]
    private void DeleteLocalModel()
    {
        if (!IsLocalEngine || IsDownloadingModel) return;
        try
        {
            LocalAsrModelManager.Delete(EngineKey);
            StatusIsError = false;
            StatusText = "已卸载本地模型";
        }
        catch (Exception ex)
        {
            StatusIsError = true;
            StatusText = $"卸载失败：{ex.Message}";
        }
        RefreshLocalModelState();
        OnPropertyChanged(nameof(IsConfigured));
    }

    partial void OnTokenChanged(string value) => Persist();

    partial void OnStatusTextChanged(string value) => OnPropertyChanged(nameof(StatusIsOk));
    partial void OnStatusIsErrorChanged(bool value) => OnPropertyChanged(nameof(StatusIsOk));

    /// <summary>用屏幕上的凭证连一次云识别：建连、发一小段静音、等一帧回包。</summary>
    [RelayCommand]
    private async Task TestAsync()
    {
        if (IsTesting) return;
        var probe = new SpeechConfig { Token = Token, Engine = EngineKey };
        if (!probe.IsConfigured)
        {
            StatusIsError = true;
            StatusText = "先填 Access Token";
            return;
        }

        IsTesting = true;
        StatusIsError = false;
        StatusText = "正在测试…";
        try
        {
            var result = await VolcAsrProbe.TestAsync(probe);
            StatusIsError = !result.Ok;
            StatusText = result.Message;
        }
        finally
        {
            IsTesting = false;
        }
    }

    private void Persist()
    {
        if (_loading) return;
        try
        {
            SpeechConfigStore.Save(new SpeechConfig
            {
                Token = Token,
                Engine = EngineKey,
                MicDeviceNumber = int.TryParse(MicDeviceKey, out var micIdx) ? micIdx : MicInputHelper.SystemDefaultDevice,
            });
            StatusIsError = false;
            StatusText = Token?.Trim().Length > 0 ? "已保存" : "";
            OnPropertyChanged(nameof(IsConfigured));
        }
        catch (Exception ex)
        {
            StatusIsError = true;
            StatusText = $"保存失败：{ex.Message}";
        }
    }
}
