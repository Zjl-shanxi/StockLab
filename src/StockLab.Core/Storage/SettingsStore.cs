// ********************************************
//  ClassName：       SettingsStore.cs
//  CreateTime：      2026-11-30  20:54
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  05:18
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Text.Json;
using StockLab.Core.Models;

namespace StockLab.Core.Storage;

/// <summary>
/// 本地配置存储：持仓、自选股与回测参数。
/// <para>
/// 主文件放在**不会被编译清理**的目录（解决方案根的 <c>Settings\settings.json</c>），
/// 每次保存同时往调试目录 <c>bin\Debug\net8.0\Settings\settings.json</c> 写一份镜像；
/// 读取时取两份里较新且能解析的那一份，主文件缺失会自动用镜像补回。
/// 写入采用「临时文件 + 原子替换」，并把上一版留成 <c>.bak</c>。
/// </para>
/// </summary>
public sealed class SettingsStore
{
    private const string FileName = "settings.json";

    private const string BackupSuffix = ".bak";

    private readonly string? _filePath;

    private readonly string? _mirrorFilePath;

    /// <summary>
    /// 构造配置存储。
    /// </summary>
    /// <param name="directory">主配置目录；为空表示不支持持久化。</param>
    /// <param name="mirrorDirectory">镜像目录（调试目录 Settings），为空则不同步。</param>
    public SettingsStore(string? directory, string? mirrorDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory = directory;
            _filePath = Path.Combine(directory, FileName);
        }

        if (!string.IsNullOrWhiteSpace(mirrorDirectory)
            && !string.Equals(mirrorDirectory, directory, StringComparison.OrdinalIgnoreCase))
        {
            MirrorDirectory = mirrorDirectory;
            _mirrorFilePath = Path.Combine(mirrorDirectory, FileName);
        }
    }

    /// <summary>是否具备持久化能力。</summary>
    public bool IsPersistent => !string.IsNullOrEmpty(_filePath);

    /// <summary>主配置目录。</summary>
    public string? Directory { get; }

    /// <summary>镜像目录（调试目录）。</summary>
    public string? MirrorDirectory { get; }

    /// <summary>主配置文件完整路径。</summary>
    public string? FilePath => _filePath;

    /// <summary>最近一次读写的错误或提示信息。</summary>
    public string? LastError { get; private set; }

    /// <summary>本次读取是否来自备份文件。</summary>
    public bool LoadedFromBackup { get; private set; }

    /// <summary>读取配置：主文件与镜像取较新的一份；主文件缺失或损坏时自动恢复。</summary>
    public AppSettings Load()
    {
        LoadedFromBackup = false;

        if (_filePath is null)
        {
            return new AppSettings();
        }

        var newest = NewestReadable();
        if (newest is { } found)
        {
            if (!string.Equals(found.Path, _filePath, StringComparison.OrdinalIgnoreCase))
            {
                LastError = $"已从 {Path.GetDirectoryName(found.Path)} 恢复配置";
                Save(found.Settings);
                return found.Settings;
            }

            LastError = null;

            // 镜像缺失或比主文件旧时补一份，保证调试目录里始终能看到同一份配置
            if (_mirrorFilePath is not null
                && (!File.Exists(_mirrorFilePath)
                    || SafeWriteTime(_mirrorFilePath) < SafeWriteTime(found.Path)))
            {
                Save(found.Settings);
            }

            return found.Settings;
        }

        // 兼容旧版：settings.json 直接放在程序目录根下
        var legacyFile = SettingsLocator.LegacyFilePath(Path.GetDirectoryName(Directory));
        if (legacyFile is not null)
        {
            var legacy = TryRead(legacyFile);
            if (legacy is not null)
            {
                LastError = $"已从 {legacyFile} 迁移配置";
                Save(legacy);
                return legacy;
            }
        }

        // 主文件缺失或损坏：用 .bak 兜底
        var backupPath = _filePath + BackupSuffix;
        if (File.Exists(backupPath))
        {
            var backup = TryRead(backupPath);
            if (backup is not null)
            {
                LoadedFromBackup = true;
                LastError = "主配置无法读取，已从 settings.json.bak 恢复";
                Save(backup);
                return backup;
            }
        }

        // 主文件存在但解析失败：留一份快照便于人工找回
        if (File.Exists(_filePath))
        {
            var preserved = _filePath + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            try
            {
                File.Copy(_filePath, preserved, overwrite: true);
                LastError = $"配置损坏，已另存为 {Path.GetFileName(preserved)}，本次使用默认配置";
            }
            catch (Exception)
            {
                LastError = "配置损坏且无法备份，本次使用默认配置";
            }

            return AppSettings.CreateDefault();
        }

        // 首次运行：把默认配置落盘，之后就在这个文件上改
        var defaults = AppSettings.CreateDefault();
        Save(defaults);
        return defaults;
    }

    /// <summary>保存配置：写主文件（含 .bak），再同步镜像目录。</summary>
    /// <returns>主文件是否写入成功。</returns>
    public bool Save(AppSettings settings)
    {
        if (_filePath is null || settings is null)
        {
            return false;
        }

        string json;
        try
        {
            json = JsonSerializer.Serialize(settings, AppSettingsJsonContext.Default.AppSettings);
        }
        catch (Exception ex)
        {
            LastError = ex.GetType().Name + ": " + ex.Message;
            return false;
        }

        var ok = WriteAtomic(_filePath, json, keepBackup: true);

        if (_mirrorFilePath is not null)
        {
            WriteAtomic(_mirrorFilePath, json, keepBackup: false);
        }

        return ok;
    }

    private (string Path, AppSettings Settings)? NewestReadable()
    {
        var paths = new List<string>();

        if (_filePath is not null && File.Exists(_filePath))
        {
            paths.Add(_filePath);
        }

        if (_mirrorFilePath is not null && File.Exists(_mirrorFilePath))
        {
            paths.Add(_mirrorFilePath);
        }

        foreach (var path in paths.OrderByDescending(SafeWriteTime).ToList())
        {
            var settings = TryRead(path);
            if (settings is not null)
            {
                return (path, settings);
            }
        }

        return null;
    }

    private static DateTime SafeWriteTime(string path)
    {
        try
        {
            return File.GetLastWriteTimeUtc(path);
        }
        catch (Exception)
        {
            return DateTime.MinValue;
        }
    }

    private bool WriteAtomic(string path, string json, bool keepBackup)
    {
        try
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                System.IO.Directory.CreateDirectory(directory);
            }

            var tempPath = path + ".tmp";
            File.WriteAllText(tempPath, json);

            if (keepBackup && File.Exists(path))
            {
                try
                {
                    File.Copy(path, path + BackupSuffix, overwrite: true);
                }
                catch (Exception)
                {
                    LastError = "旧配置备份失败，已直接覆盖";
                }
            }

            File.Move(tempPath, path, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            LastError = ex.GetType().Name + ": " + ex.Message;
            return false;
        }
    }

    private static AppSettings? TryRead(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }

            var json = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(json))
            {
                return null;
            }

            var settings = JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.AppSettings);
            if (settings is null)
            {
                return null;
            }

            settings.Watchlist ??= new List<WatchlistEntry>();
            settings.Portfolio ??= new PortfolioSettings();
            settings.Portfolio.Holdings ??= new List<HoldingEntry>();
            settings.Portfolio.VisibleColumns ??= new List<string>();
            return settings;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
