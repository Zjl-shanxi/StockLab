// ********************************************
//  ClassName：       SettingsViewModel.cs
//  CreateTime：      2026-12-02  11:34
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  11:38
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Collections.ObjectModel;
using Avalonia.Media;
using StockLab.Core.Data;
using StockLab.Core.Models;
using StockLab.Core.Services;
using StockLab.UI.Common;

namespace StockLab.UI.ViewModels;

/// <summary>数据源优先级列表里的一项。</summary>
public sealed class PriorityItem : ViewModelBase
{
    public string Id { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string Note { get; init; } = string.Empty;

    /// <summary>true = 实时行情源，false = 日线源。</summary>
    public bool IsRealtime { get; init; }
}

/// <summary>
/// 设置页：快捷键、数据源优先级、外观。
/// 直接读写 <see cref="AppSettings"/>，改动即时生效并保存。
/// </summary>
public sealed class SettingsViewModel : ViewModelBase
{
    private readonly Func<AppSettings> _read;
    private readonly Action _save;
    private readonly Action<IReadOnlyList<string>> _applyRealtime;
    private readonly Action _saveAi;

    private string _hotkeyText = string.Empty;
    private string _hotkeyStatus = string.Empty;
    private IBrush _hotkeyBrush = Palette.Secondary;

    private readonly Func<AiSettings> _readAi;

    private readonly AiChatService _ai = new();

    private AiProviderSetting? _selectedAi;

    private string _aiStatus = string.Empty;

    private bool _isAiTesting;

    public SettingsViewModel(
        Func<AppSettings> read,
        Action save,
        Action<IReadOnlyList<string>> applyRealtime,
        Func<AiSettings>? readAi = null,
        Action? saveAi = null)
    {
        _read = read;
        _save = save;
        _applyRealtime = applyRealtime;
        _readAi = readAi ?? (() => new AiSettings());
        _saveAi = saveAi ?? save;

        TestAiCommand = new RelayCommand(_ => SaveAi());
        AddAiProviderCommand = new RelayCommand(_ => AddAiProvider());
        RemoveAiProviderCommand = new RelayCommand(_ => RemoveAiProvider());
        SaveAiCommand = new RelayCommand(_ => SaveAi());
        TestAiConnectionCommand = new AsyncRelayCommand(_ => TestAiAsync(), _ => !IsAiTesting);

        ApplyHotkeyCommand = new RelayCommand(_ => ApplyHotkey());
        MoveUpCommand = new RelayCommand(o => Move(o, -1));
        MoveDownCommand = new RelayCommand(o => Move(o, 1));
        ResetPriorityCommand = new RelayCommand(_ => ResetPriority());

        Reload();
    }

    public RelayCommand AddAiProviderCommand { get; }

    public RelayCommand RemoveAiProviderCommand { get; }

    public RelayCommand TestAiCommand { get; }

    public RelayCommand SaveAiCommand { get; }

    public AsyncRelayCommand TestAiConnectionCommand { get; }

    /// <summary>可选 AI 服务商。</summary>
    public IReadOnlyList<AiProviderSetting> AiProviders => _readAi().Providers;

    /// <summary>当前选中的服务商。</summary>
    public AiProviderSetting? SelectedAi
    {
        get => _selectedAi ??= _readAi().Active;
        set
        {
            if (SetProperty(ref _selectedAi, value) && value is not null)
            {
                _readAi().ActiveId = value.Id;
                NotifyAiFieldsChanged();
                AiStatus = "已切换：" + value.Name;
            }
        }
    }

    /// <summary>厂家名称（可自定义）。</summary>
    public string AiProviderName
    {
        get => SelectedAi?.Name ?? string.Empty;
        set
        {
            if (SelectedAi is { } p)
            {
                p.Name = value;
                OnPropertyChanged();
                NotifyProvidersChanged();
            }
        }
    }

    public string AiBaseUrl
    {
        get => SelectedAi?.BaseUrl ?? string.Empty;
        set
        {
            if (SelectedAi is { } p)
            {
                p.BaseUrl = value;
                OnPropertyChanged();
            }
        }
    }

    public string AiApiKey
    {
        get => SelectedAi?.ApiKey ?? string.Empty;
        set
        {
            if (SelectedAi is { } p)
            {
                p.ApiKey = value;
                OnPropertyChanged();
            }
        }
    }

    public string AiModel
    {
        get => SelectedAi?.Model ?? string.Empty;
        set
        {
            if (SelectedAi is { } p)
            {
                p.Model = value;
                OnPropertyChanged();
            }
        }
    }

    /// <summary>认证方式。</summary>
    public IReadOnlyList<string> AuthModes { get; } = new[] { "bearer", "x-api-key", "both", "none" };

    public string AiAuthMode
    {
        get => SelectedAi?.AuthMode ?? "bearer";
        set
        {
            if (SelectedAi is { } p)
            {
                p.AuthMode = value;
                OnPropertyChanged();
            }
        }
    }

    public string AiHeaders
    {
        get => SelectedAi?.Headers ?? string.Empty;
        set
        {
            if (SelectedAi is { } p)
            {
                p.Headers = value;
                OnPropertyChanged();
            }
        }
    }

    public string AiStatus
    {
        get => _aiStatus;
        private set => SetProperty(ref _aiStatus, value);
    }

    public bool IsAiTesting
    {
        get => _isAiTesting;
        private set => SetProperty(ref _isAiTesting, value);
    }

    public RelayCommand ApplyHotkeyCommand { get; }

    public RelayCommand MoveUpCommand { get; }

    public RelayCommand MoveDownCommand { get; }

    public RelayCommand ResetPriorityCommand { get; }

    /// <summary>实时行情源优先级。</summary>
    public ObservableCollection<PriorityItem> RealtimePriority { get; } = new();

    /// <summary>日线数据源优先级。</summary>
    public ObservableCollection<PriorityItem> DailyPriority { get; } = new();

    /// <summary>热键文本，如 Ctrl+Alt+F。</summary>
    public string HotkeyText
    {
        get => _hotkeyText;
        set => SetProperty(ref _hotkeyText, value);
    }

    public string HotkeyStatus
    {
        get => _hotkeyStatus;
        private set => SetProperty(ref _hotkeyStatus, value);
    }

    public IBrush HotkeyBrush
    {
        get => _hotkeyBrush;
        private set => SetProperty(ref _hotkeyBrush, value);
    }

    /// <summary>从配置重新载入。</summary>
    /// <summary>通知所有 AI 字段刷新（切换厂家时用）。</summary>
    private void NotifyAiFieldsChanged()
    {
        OnPropertyChanged(nameof(AiProviderName));
        OnPropertyChanged(nameof(AiBaseUrl));
        OnPropertyChanged(nameof(AiApiKey));
        OnPropertyChanged(nameof(AiModel));
        OnPropertyChanged(nameof(AiAuthMode));
        OnPropertyChanged(nameof(AiHeaders));
        OnPropertyChanged(nameof(AiProviders));
        OnPropertyChanged(nameof(SelectedAi));
    }

    public void Reload()
    {
        var settings = _read();
        HotkeyText = settings.HotkeyToggleFloat;

        // 配置对象可能被整体替换过（首次载入 / 重新读取），这里重新指向当前实例
        _selectedAi = _readAi().Active;
        NotifyAiFieldsChanged();

        BuildList(RealtimePriority, settings.RealtimePriority, realtime: true);
        BuildList(DailyPriority, settings.DailyPriority, realtime: false);

        HotkeyStatus = PortfolioShortcuts.IsRegistered
            ? "已注册（按 " + HotkeyText + " 可显示 / 隐藏浮窗）"
            : PortfolioShortcuts.Status;
        HotkeyBrush = PortfolioShortcuts.IsRegistered ? Palette.Down : Palette.Warn;
    }

    private void BuildList(ObservableCollection<PriorityItem> target, IReadOnlyList<string>? saved, bool realtime)
    {
        target.Clear();

        var defaults = realtime
            ? new[] { "eastmoney-realtime", "tencent-realtime" }
            : DataProviderRegistry.AutoChain.Select(p => p.Id).ToArray();

        var ordered = new List<string>();
        foreach (var id in saved ?? Array.Empty<string>())
        {
            if (!string.IsNullOrWhiteSpace(id) && !ordered.Contains(id))
            {
                ordered.Add(id);
            }
        }

        foreach (var id in defaults)
        {
            if (!ordered.Contains(id))
            {
                ordered.Add(id);
            }
        }

        foreach (var id in ordered)
        {
            var provider = DataProviderRegistry.All.FirstOrDefault(p => p.Id == id);
            target.Add(new PriorityItem
            {
                Id = id,
                IsRealtime = realtime,
                Name = provider?.Name ?? (id == "eastmoney-realtime" ? "东方财富 · 实时"
                    : id == "tencent-realtime" ? "腾讯财经 · 实时" : id),
                Note = provider?.Note ?? string.Empty,
            });
        }
    }

    private void NotifyProvidersChanged()
    {
        OnPropertyChanged(nameof(AiProviders));
        OnPropertyChanged(nameof(SelectedAi));
    }

    /// <summary>新增一个自定义厂家。</summary>
    private void AddAiProvider()
    {
        var settings = _readAi();
        var index = settings.Providers.Count(p => p.Id.StartsWith("custom", StringComparison.OrdinalIgnoreCase)) + 1;
        var provider = new AiProviderSetting
        {
            Id = "custom" + index,
            Name = "自定义厂家 " + index,
            BaseUrl = "https://",
            Model = string.Empty,
            MaxTokens = 1600,
        };

        settings.Providers.Add(provider);
        settings.ActiveId = provider.Id;
        _selectedAi = provider;
        NotifyProvidersChanged();
        OnPropertyChanged(nameof(AiProviderName));
        OnPropertyChanged(nameof(AiBaseUrl));
        OnPropertyChanged(nameof(AiApiKey));
        OnPropertyChanged(nameof(AiModel));
        SaveAi();
    }

    private void RemoveAiProvider()
    {
        if (SelectedAi is not { } provider || _readAi().Providers.Count <= 1)
        {
            return;
        }

        var settings = _readAi();
        settings.Providers.Remove(provider);
        settings.ActiveId = settings.Providers[0].Id;
        _selectedAi = settings.Providers[0];
        NotifyProvidersChanged();
        OnPropertyChanged(nameof(AiProviderName));
        OnPropertyChanged(nameof(AiBaseUrl));
        OnPropertyChanged(nameof(AiApiKey));
        OnPropertyChanged(nameof(AiModel));
        SaveAi();
    }

    private void SaveAi()
    {
        if (SelectedAi is null)
        {
            return;
        }

        var settings = _readAi();
        settings.MergeDefaults();
        settings.ActiveId = SelectedAi.Id;
        _saveAi();
        AiStatus = $"已保存：{SelectedAi.Name} · {SelectedAi.Model} · {SelectedAi.BaseUrl}";
    }

    private async Task TestAiAsync()
    {
        if (SelectedAi is not { } provider)
        {
            return;
        }

        SaveAi();
        IsAiTesting = true;
        AiStatus = "正在测试 " + provider.Name + " …";
        try
        {
            var result = await _ai.TestAsync(provider).ConfigureAwait(true);
            AiStatus = result.Ok
                ? $"连接成功（{result.LatencyMs}ms）：{result.Text.Trim()}"
                : "连接失败：" + result.Error;
        }
        finally
        {
            IsAiTesting = false;
        }
    }

    private void ApplyHotkey()
    {
        if (!HotkeyParser.TryParse(HotkeyText, out var spec, out var error))
        {
            HotkeyStatus = "格式不对：" + error;
            HotkeyBrush = Palette.Up;
            return;
        }

        var settings = _read();
        settings.HotkeyToggleFloat = spec.Display;
        _save();

        PortfolioShortcuts.NotifyHotkeyChanged(spec.Display);
        HotkeyStatus = PortfolioShortcuts.IsRegistered
            ? "已生效：" + spec.Display
            : PortfolioShortcuts.Status;
        HotkeyBrush = PortfolioShortcuts.IsRegistered ? Palette.Down : Palette.Warn;
    }

    private void Move(object? parameter, int delta)
    {
        if (parameter is not PriorityItem item)
        {
            return;
        }

        var list = item.IsRealtime ? RealtimePriority : DailyPriority;
        var index = list.IndexOf(item);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= list.Count)
        {
            return;
        }

        list.Move(index, target);
        Persist();
    }

    /// <summary>把顺序写回配置并立即生效（实时源即时生效，日线源下次刷新生效）。</summary>
    private void Persist()
    {
        var settings = _read();
        var realtime = RealtimePriority.Select(p => p.Id).ToList();
        var daily = DailyPriority.Select(p => p.Id).ToList();

        settings.RealtimePriority = realtime;
        settings.DailyPriority = daily;
        _save();

        _applyRealtime(realtime);
        DataProviderRegistry.ApplyPriority(daily);
    }

    private void ResetPriority()
    {
        var settings = _read();
        settings.RealtimePriority = new List<string>();
        settings.DailyPriority = new List<string>();
        _save();

        DataProviderRegistry.ApplyPriority(null);
        _applyRealtime(Array.Empty<string>());
        Reload();
    }
}
