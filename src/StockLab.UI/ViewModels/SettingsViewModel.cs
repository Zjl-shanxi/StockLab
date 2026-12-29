// ********************************************
//  ClassName：       SettingsViewModel.cs
//  CreateTime：      2026-12-02  11:34
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  11:38
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using StockLab.Core.Data;
using StockLab.Core.Models;
using StockLab.Core.Services;
using StockLab.Core.Updates;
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
    private string? _themeMode;

    private readonly Func<AppSettings> _read;
    private readonly Action _save;
    private readonly Action<IReadOnlyList<string>> _applyRealtime;

    private string _hotkeyText = string.Empty;
    private string _hotkeyStatus = string.Empty;
    private IBrush _hotkeyBrush = Palette.Secondary;
    private bool _showHelpHints = true;

    private readonly IAppUpdateService? _updateService;
    private UpdateInfo? _availableUpdate;
    private PreparedUpdate? _preparedUpdate;
    private bool _isUpdateBusy;
    private bool _automaticUpdateCheckStarted;
    private bool _updateCheckCompleted;
    private string _updateStatusText = "尚未检查更新。";
    private IBrush _updateStatusBrush = Palette.Secondary;

    public SettingsViewModel(
        Func<AppSettings> read,
        Action save,
        Action<IReadOnlyList<string>> applyRealtime)
    {
        _read = read;
        _save = save;
        _applyRealtime = applyRealtime;
        _updateService = AppUpdates.Current;

        ApplyHotkeyCommand = new RelayCommand(_ => ApplyHotkey());
        MoveUpCommand = new RelayCommand(o => Move(o, -1));
        MoveDownCommand = new RelayCommand(o => Move(o, 1));
        ResetPriorityCommand = new RelayCommand(_ => ResetPriority());

        Reload();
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
    private string _dataTransferStatus = string.Empty;

    /// <summary>导出 / 导入结果提示。</summary>
    public string DataTransferStatus
    {
        get => _dataTransferStatus;
        private set => SetProperty(ref _dataTransferStatus, value);
    }

    /// <summary>供视图写入导出/导入结果。</summary>
    public void SetDataTransferStatus(string text) => DataTransferStatus = text;

    /// <summary>导入已完成预检，等待用户确认覆盖。</summary>
    public bool HasPendingImport => MainViewModel.Instance.HasPendingImport;

    public string PendingImportText => MainViewModel.Instance.PendingImportText;

    public void NotifyImportPendingChanged()
    {
        OnPropertyChanged(nameof(HasPendingImport));
        OnPropertyChanged(nameof(PendingImportText));
    }
    /// <summary>切换主题：system（跟随系统）/ dark / light，立即生效并写入配置。</summary>
    public void SetTheme(string mode)
    {
        _themeMode = mode;
        Common.ThemeManager.Apply(mode);
        _save();
        NotifyThemeChanged();
    }

    /// <summary>主题变化后刷新与外观相关的绑定（含选中态）。</summary>
    public void NotifyThemeChanged()
    {
        // 主题可能从持仓页顶栏切换，这里以 ThemeManager 的原始模式为准，避免设置页选中态滞后。
        _themeMode = Common.ThemeManager.Mode;
        OnPropertyChanged(nameof(ThemeModeText));
        OnPropertyChanged(nameof(ThemeMode));
        OnPropertyChanged(nameof(ThemeIsSystem));
        OnPropertyChanged(nameof(ThemeIsDark));
        OnPropertyChanged(nameof(ThemeIsLight));
    }

    /// <summary>当前主题模式原始值（system / dark / light），用于设置页选中态。</summary>
    public string ThemeMode => (_themeMode ?? Common.ThemeManager.System).ToLowerInvariant();

    /// <summary>是否「跟随系统」。</summary>
    public bool ThemeIsSystem => ThemeMode is not ("dark" or "light");

    /// <summary>是否固定深色。</summary>
    public bool ThemeIsDark => ThemeMode == "dark";

    /// <summary>是否固定浅色。</summary>
    public bool ThemeIsLight => ThemeMode == "light";
    /// <summary>当前主题的中文描述（用于设置页显示）。</summary>
    public string ThemeModeText => ThemeMode switch
    {
        "dark" => "深色",
        "light" => "浅色",
        _ => "跟随系统",
    };
    public string HotkeyText
    {
        get => _hotkeyText;
        set => SetProperty(ref _hotkeyText, value);
    }

    /// <summary>是否显示参数旁的新手说明（默认打开）；切换后立即生效并保存配置。</summary>
    public bool ShowHelpHints
    {
        get => _showHelpHints;
        set
        {
            if (SetProperty(ref _showHelpHints, value))
            {
                _save();
            }
        }
    }

    // ==================== GitHub Releases 更新 ====================

    /// <summary>宿主注册了更新服务时，设置页才显示更新卡片（Windows 桌面与 Android 均支持；Web 自动隐藏）。</summary>
    public bool IsUpdateSupported => _updateService is not null;

    /// <summary>当前版本，例如「当前 v1.0.0」。</summary>
    public string UpdateCurrentVersionText => _updateService is null ? string.Empty : "当前 v" + _updateService.CurrentVersion;

    public string UpdateCardHint => _updateService?.CardHint ?? string.Empty;

    public string UpdateCardFootnote => _updateService?.CardFootnote ?? string.Empty;

    /// <summary>检查 / 下载 / 校验 / 准备安装的状态说明。</summary>
    public string UpdateStatusText
    {
        get => _updateStatusText;
        private set => SetProperty(ref _updateStatusText, value);
    }

    public IBrush UpdateStatusBrush
    {
        get => _updateStatusBrush;
        private set => SetProperty(ref _updateStatusBrush, value);
    }

    /// <summary>主按钮是否可点（检查或下载期间禁用，避免重复启动安装程序）。</summary>
    public bool CanRunUpdateAction => !_isUpdateBusy;

    /// <summary>主按钮文字：检查更新 → 下载并更新到 vX → 重启并安装 vX（Android 为安装 vX）。</summary>
    public string UpdateActionText
    {
        get
        {
            if (_updateService is null) return "检查更新";
            if (_isUpdateBusy)
            {
                return _availableUpdate is null ? "检查中…" : "正在更新…";
            }

            if (_preparedUpdate is not null)
            {
                return _updateService.Platform == UpdatePlatformKind.AndroidApk
                    ? $"安装下载好的 v{_preparedUpdate.Update.Version}"
                    : $"重启并安装 v{_preparedUpdate.Update.Version}";
            }

            if (_availableUpdate is not null)
            {
                return _updateService.CanInstallUpdate
                    ? $"下载并更新到 v{_availableUpdate.Version}"
                    : "打开发布页下载";
            }

            return "检查更新";
        }
    }

    /// <summary>向 GitHub Releases 查询 latest.json，比较版本；失败时在卡片内显示原因。</summary>
    public async Task CheckForUpdatesAsync()
    {
        var service = _updateService;
        if (service is null || _isUpdateBusy) return;

        _isUpdateBusy = true;
        NotifyUpdateStateChanged();
        UpdateStatusText = "正在连接 GitHub Releases 检查更新…";
        UpdateStatusBrush = Palette.Secondary;

        try
        {
            var result = await service.CheckForUpdatesAsync();
            if (!result.Success)
            {
                _availableUpdate = null;
                _preparedUpdate = null;
                // 核心更新器对未知异常已带「检查更新失败：」前缀，这里避免界面显示「检查更新失败：检查更新失败：…」。
                UpdateStatusText = result.Message.StartsWith("检查更新失败", StringComparison.Ordinal)
                    ? result.Message
                    : "检查更新失败：" + result.Message;
                UpdateStatusBrush = Palette.Up;
                return;
            }

            if (result.Update is { } available)
            {
                _availableUpdate = available;
                _preparedUpdate = null;
                UpdateStatusText = DescribeAvailableUpdate(service, available);
                UpdateStatusBrush = Palette.Accent;
            }
            else
            {
                _availableUpdate = null;
                _preparedUpdate = null;
                UpdateStatusText = result.Message;
                UpdateStatusBrush = Palette.Down;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("检查更新异常", ex);
            UpdateStatusText = "检查更新失败：" + ex.Message;
            UpdateStatusBrush = Palette.Up;
        }
        finally
        {
            _updateCheckCompleted = true;
            _isUpdateBusy = false;
            NotifyUpdateStateChanged();
        }
    }

    /// <summary>
    /// Android 启动后自动检查一次新版本（只检查，不下载、不安装）；手动点过检查则不再重复。
    /// PC 仍由设置页的手动「检查更新」触发。
    /// </summary>
    public async Task AutoCheckForUpdatesAsync()
    {
        if (_automaticUpdateCheckStarted || _updateService is null) return;
        _automaticUpdateCheckStarted = true;

        // 给启动和首屏行情刷新让路；随后在 UI 线程恢复状态更新。
        await Task.Delay(2500);
        if (_updateCheckCompleted || _isUpdateBusy) return;
        await CheckForUpdatesAsync();
    }

    /// <summary>主按钮：未检查则检查；发现新版本则下载校验并启动安装；已准备好则直接启动。</summary>
    public async Task RunPrimaryUpdateActionAsync()
    {
        var service = _updateService;
        if (service is null || _isUpdateBusy) return;

        if (_preparedUpdate is null && _availableUpdate is null)
        {
            await CheckForUpdatesAsync();
            return;
        }

        if (_preparedUpdate is null && _availableUpdate is not null && !service.CanInstallUpdate)
        {
            // 自动替换不可用（权限不足 / 开发构建）时给出确定的手动下载出口，不盲目尝试覆盖。
            UpdateStatusText = service.InstallBlockedReason;
            UpdateStatusBrush = Palette.Warn;
            OpenUpdateReleases();
            return;
        }

        _isUpdateBusy = true;
        NotifyUpdateStateChanged();
        var shutdown = false;

        try
        {
            if (_preparedUpdate is null)
            {
                var update = _availableUpdate!;
                UpdateStatusText = $"正在下载 v{update.Version}…";
                UpdateStatusBrush = Palette.Secondary;
                var progress = new Progress<UpdateProgress>(ApplyUpdateProgress);

                var preparation = await service.DownloadAndPrepareUpdateAsync(update, progress);
                if (!preparation.Success || preparation.Prepared is null)
                {
                    UpdateStatusText = FormatUpdateFailure(preparation.Message);
                    UpdateStatusBrush = Palette.Up;
                    return;
                }

                _preparedUpdate = preparation.Prepared;
                UpdateStatusText = service.Platform == UpdatePlatformKind.AndroidApk
                    ? "更新包已通过校验，正在打开系统安装器…"
                    : "更新包已通过校验并解压，正在启动更新程序…";
                UpdateStatusBrush = Palette.Down;
                NotifyUpdateStateChanged();
            }

            var launch = await service.LaunchInstallerAsync(_preparedUpdate);
            if (!launch.Started)
            {
                UpdateStatusText = launch.Message;
                UpdateStatusBrush = launch.NeedsUserAction ? Palette.Warn : Palette.Up;
                if (!launch.NeedsUserAction)
                {
                    // 更新包已损坏 / 被清理 / 签名校验失败：清掉旧 PreparedUpdate，下次点击重新检查并下载，
                    // 不能一直重试同一个坏包。需要用户授权（如 Android 安装未知来源）时保留已校验包。
                    _preparedUpdate = null;
                    NotifyUpdateStateChanged();
                }
                return;
            }

            UpdateStatusText = launch.Message;
            UpdateStatusBrush = Palette.Down;
            shutdown = service.Platform == UpdatePlatformKind.WindowsPortable;
        }
        catch (Exception ex)
        {
            AppLog.Error("执行更新异常", ex);
            UpdateStatusText = "更新失败：" + ex.Message;
            UpdateStatusBrush = Palette.Up;
        }
        finally
        {
            _isUpdateBusy = false;
            NotifyUpdateStateChanged();
            if (shutdown)
            {
                ScheduleDesktopShutdown();
            }
        }
    }

    /// <summary>打开发布页（优先当前新版本的 Release 页面，否则 Releases 列表）。</summary>
    public void OpenUpdateReleases()
    {
        var service = _updateService;
        if (service is null) return;

        if (!service.TryOpenReleasesPage(_availableUpdate, out var error))
        {
            AppLog.Error("打开发布页失败：" + error, null);
            UpdateStatusText = "无法打开浏览器：" + error;
            UpdateStatusBrush = Palette.Up;
        }
    }

    private static string DescribeAvailableUpdate(IAppUpdateService service, UpdateInfo update)
    {
        var published = update.Manifest.PublishedAt is { } time
            ? $"（发布于 {time.ToLocalTime():yyyy-MM-dd}）"
            : string.Empty;
        var text = $"发现新版本 v{update.Version}{published}。";
        if (service.Platform == UpdatePlatformKind.AndroidApk)
        {
            return text + "点击按钮下载 APK；校验完成后在系统安装器中确认安装，配置与数据保留。";
        }

        return service.CanInstallUpdate
            ? text + "点击按钮下载并自动安装；应用会重启，Settings 与 Logs 保留。"
            : text + " 当前目录不能自动安装：" + service.InstallBlockedReason;
    }

    private void ApplyUpdateProgress(UpdateProgress progress)
    {
        if (!_isUpdateBusy || _preparedUpdate is not null) return;

        switch (progress.Stage)
        {
            case UpdateProgressStage.Downloading:
            {
                var percent = progress.TotalBytes > 0
                    ? (int)Math.Clamp(progress.BytesReceived * 100L / progress.TotalBytes, 0L, 100L)
                    : 0;
                var received = (progress.BytesReceived / 1048576d).ToString("0.0", CultureInfo.InvariantCulture);
                var total = (progress.TotalBytes / 1048576d).ToString("0.0", CultureInfo.InvariantCulture);
                UpdateStatusText = $"正在下载 v{_availableUpdate?.Version}… {percent}%（{received} / {total} MB）";
                UpdateStatusBrush = Palette.Secondary;
                break;
            }
            case UpdateProgressStage.Verifying:
                UpdateStatusText = "下载完成，正在校验 SHA-256…";
                UpdateStatusBrush = Palette.Secondary;
                break;
            case UpdateProgressStage.Extracting:
                UpdateStatusText = "校验通过，正在解压更新包…";
                UpdateStatusBrush = Palette.Secondary;
                break;
            case UpdateProgressStage.Ready:
                UpdateStatusText = _updateService?.Platform == UpdatePlatformKind.AndroidApk
                    ? "更新包已通过校验，准备打开系统安装器…"
                    : "更新包已校验并解压，准备安装…";
                UpdateStatusBrush = Palette.Down;
                break;
        }
    }

    private void NotifyUpdateStateChanged()
    {
        OnPropertyChanged(nameof(CanRunUpdateAction));
        OnPropertyChanged(nameof(UpdateActionText));
    }

    private static string FormatUpdateFailure(string message)
    {
        if (string.IsNullOrWhiteSpace(message)) return "更新失败：未知错误";
        return message.StartsWith("更新失败", StringComparison.Ordinal) ||
               message.StartsWith("准备更新失败", StringComparison.Ordinal) ||
               message.StartsWith("准备 Android 更新失败", StringComparison.Ordinal) ||
               message.StartsWith("下载更新失败", StringComparison.Ordinal)
            ? message
            : "更新失败：" + message;
    }

    private static void ScheduleDesktopShutdown()
    {
        if (Avalonia.Application.Current?.ApplicationLifetime is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
        {
            return;
        }

        // 先让本次更新的提示刷新一帧；后台更新脚本在等待当前 PID 退出后替换目录。
        Avalonia.Threading.Dispatcher.UIThread.Post(() => desktop.Shutdown());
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

    public void Reload()
    {
        var settings = _read();
        _themeMode = settings.Theme;
        NotifyThemeChanged();
        HotkeyText = settings.HotkeyToggleFloat;
        _showHelpHints = settings.ShowHelpHints;
        OnPropertyChanged(nameof(ShowHelpHints));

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
