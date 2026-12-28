using System.Globalization;
using System.Reflection;

namespace StockLab.Core.Updates;

/// <summary>发布版本号（稳定版 MAJOR.MINOR.PATCH），支持标签前缀 v。</summary>
public readonly record struct UpdateVersion(int Major, int Minor, int Patch) : IComparable<UpdateVersion>
{
    /// <summary>解析 1.2.3 或 v1.2.3；不接受预发布、构建元数据或缺失段。</summary>
    public static bool TryParse(string? text, out UpdateVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var value = text.Trim();
        if (value.Length > 1 && (value[0] == 'v' || value[0] == 'V'))
        {
            value = value[1..];
        }

        var parts = value.Split('.');
        if (parts.Length != 3 ||
            !TryPart(parts[0], out var major) ||
            !TryPart(parts[1], out var minor) ||
            !TryPart(parts[2], out var patch))
        {
            return false;
        }

        version = new UpdateVersion(major, minor, patch);
        return true;
    }

    private static bool TryPart(string text, out int value)
    {
        value = 0;
        return text.Length > 0 &&
               int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) &&
               value >= 0;
    }

    /// <summary>从程序集版本取三段版本号（构建时由 -p:Version 写入）。</summary>
    public static UpdateVersion FromAssembly(Assembly assembly)
    {
        var version = assembly.GetName().Version;
        return version is null
            ? default
            : new UpdateVersion(Math.Max(0, version.Major), Math.Max(0, version.Minor), Math.Max(0, version.Build));
    }

    public int CompareTo(UpdateVersion other)
    {
        var major = Major.CompareTo(other.Major);
        if (major != 0) return major;
        var minor = Minor.CompareTo(other.Minor);
        if (minor != 0) return minor;
        return Patch.CompareTo(other.Patch);
    }

    public static bool operator >(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) > 0;
    public static bool operator <(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) < 0;
    public static bool operator >=(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) >= 0;
    public static bool operator <=(UpdateVersion left, UpdateVersion right) => left.CompareTo(right) <= 0;

    public override string ToString() => $"{Major}.{Minor}.{Patch}";
}

/// <summary>Release 资产 latest.json 的内容；字段名与 GitHub Actions 生成的小写驼峰 JSON 对应。</summary>
public sealed class ReleaseManifest
{
    public string Version { get; set; } = string.Empty;

    public string Tag { get; set; } = string.Empty;

    public string ReleaseUrl { get; set; } = string.Empty;

    public DateTimeOffset? PublishedAt { get; set; }

    public string? Notes { get; set; }

    public Dictionary<string, ReleaseAsset> Assets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>某个平台 / 架构的更新安装包信息。</summary>
public sealed class ReleaseAsset
{
    public string File { get; set; } = string.Empty;

    public long Size { get; set; }

    public string Sha256 { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;
}

/// <summary>已校验、可供界面显示的可用更新。</summary>
public sealed record UpdateInfo(ReleaseManifest Manifest, ReleaseAsset Asset, string DownloadUrl, UpdateVersion Version);

/// <summary>检查更新的结果；网络等错误以 Failure 返回，不向界面抛异常。</summary>
public sealed class UpdateCheckResult
{
    public bool Success { get; init; }

    public UpdateInfo? Update { get; init; }

    public string Message { get; init; } = string.Empty;

    public bool IsUpdateAvailable => Success && Update is not null;

    public static UpdateCheckResult Failure(string message) => new() { Success = false, Message = message };

    public static UpdateCheckResult Current(string message) => new() { Success = true, Message = message };

    public static UpdateCheckResult Available(string message, UpdateInfo update) =>
        new() { Success = true, Message = message, Update = update };
}

/// <summary>更新包处理阶段（下载进度 / 校验 / 解压 / 就绪）。</summary>
public enum UpdateProgressStage
{
    Downloading,
    Verifying,
    Extracting,
    Ready,
}

/// <summary>下载准备进度。</summary>
public sealed record UpdateProgress(UpdateProgressStage Stage, long BytesReceived, long TotalBytes);

/// <summary>已下载、校验并解压完成的新版本目录。</summary>
public sealed class PreparedUpdate
{
    public UpdateInfo Update { get; init; } = null!;

    public string InstallRoot { get; init; } = string.Empty;

    public string StagingDir { get; init; } = string.Empty;

    public string ScriptPath { get; init; } = string.Empty;

    public string LogFile { get; init; } = string.Empty;

    /// <summary>Android 下载好的 APK 路径（由宿主安装器读取）；Windows 使用 StagingDir / ScriptPath。</summary>
    public string PackagePath { get; init; } = string.Empty;
}

/// <summary>准备安装包的结果。</summary>
public sealed class UpdatePreparationResult
{
    public bool Success { get; init; }

    public PreparedUpdate? Prepared { get; init; }

    public string Message { get; init; } = string.Empty;
}

/// <summary>启动分离式更新脚本的结果。</summary>
public sealed class UpdateLaunchResult
{
    public bool Started { get; init; }

    /// <summary>需要用户先在系统界面完成授权（例如 Android 允许安装未知应用）。</summary>
    public bool NeedsUserAction { get; init; }

    public string Message { get; init; } = string.Empty;
}

/// <summary>平台相关安装方式；检查、下载和校验共用同一套 GitHub Releases 清单。</summary>
public enum UpdatePlatformKind
{
    WindowsPortable,
    AndroidApk,
}

/// <summary>
/// 宿主注入的应用更新服务：Windows 绿色版和 Android 共用设置页更新卡片与检查/进度状态，
/// 各自只负责本平台支持的安装方式。
/// </summary>
public interface IAppUpdateService
{
    string CurrentVersion { get; }

    /// <summary>本平台是否支持应用内完成下载与安装流程（Android 会由系统安装器让用户确认）。</summary>
    bool CanInstallUpdate { get; }

    string InstallBlockedReason { get; }

    string ReleasesPageUrl { get; }

    UpdatePlatformKind Platform { get; }

    /// <summary>设置页版本更新卡片的说明文案。</summary>
    string CardHint { get; }

    /// <summary>设置页版本更新卡片底部的小字提示。</summary>
    string CardFootnote { get; }

    Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default);

    Task<UpdatePreparationResult> DownloadAndPrepareUpdateAsync(
        UpdateInfo update,
        IProgress<UpdateProgress>? progress = null,
        CancellationToken cancellationToken = default);

    Task<UpdateLaunchResult> LaunchInstallerAsync(PreparedUpdate prepared);

    /// <summary>打开当前版本 / Releases 发布页；失败返回 false 与简短原因。</summary>
    bool TryOpenReleasesPage(UpdateInfo? update, out string error);
}

/// <summary>宿主在启动时注册的更新服务；Web 等不支持的平台保持 null，设置页不显示更新卡片。</summary>
public static class AppUpdates
{
    public static IAppUpdateService? Current { get; set; }
}
