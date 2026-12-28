using Android.Content;
using Android.Content.PM;
using StockLab.Core.Updates;
using StockLab.UI.Common;

namespace StockLab.Android.Updates;

/// <summary>
/// Android 应用内更新：检查 latest.json 的 android 资产、下载并校验 APK，然后交给系统安装器。
/// 普通应用无法静默覆盖自身；用户需在系统页面确认安装，首次可能还需允许「安装未知应用」。
/// </summary>
internal sealed class AndroidAppUpdater : IAppUpdateService
{
    private const string UpdateSubdir = "updates";

    private const string FileProviderAuthoritySuffix = ".fileprovider";

    private const string ApkMimeType = "application/vnd.android.package-archive";

    /// <summary>
    /// 官方 GitHub 不可达时的 Android 下载回退（2026-12 实测可用）。它们是第三方免费代理，
    /// 只用于 APK 下载与清单回退；系统安装器仍会校验 APK 必须由与已安装版本相同的 keystore 签名。
    /// 官方源优先，只有它失败才尝试，PC 更新器不启用此回退。
    /// </summary>
    private static readonly string[] MirrorUrlPrefixes =
    {
        "https://ghproxy.net/",
        "https://gh-proxy.com/",
    };

    private readonly Context _context;

    private readonly GitHubReleasesUpdater _primaryReleaseClient;

    private readonly List<GitHubReleasesUpdater> _releaseClients;

    private GitHubReleasesUpdater _activeReleaseClient;

    private readonly string _updateDirectory;

    public AndroidAppUpdater(Context context)
    {
        _context = context.ApplicationContext ?? context;

        var cacheRoot = _context.CacheDir?.AbsolutePath
            ?? throw new InvalidOperationException("Android 缓存目录不可用");
        _updateDirectory = Path.Combine(cacheRoot, UpdateSubdir);
        Directory.CreateDirectory(_updateDirectory);

        var currentVersion = ReadCurrentVersion(_context);
        Uri? manifestUri = null;
        var overrideUrl = Environment.GetEnvironmentVariable(GitHubReleasesUpdater.ManifestUrlEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(overrideUrl) &&
            Uri.TryCreate(overrideUrl.Trim(), UriKind.Absolute, out var parsed))
        {
            manifestUri = parsed;
        }

#if DEBUG
        // 仅 Debug 构建：可用 adb run-as 写 cache/stocklab-debug-update-url.txt 指向本地测试 feed，
        // 避免模拟器访问 GitHub CDN 太慢时无法验证下载 / 校验 / 系统安装器链路。Release 不包含此入口。
        try
        {
            var debugFeedFile = Path.Combine(cacheRoot, "stocklab-debug-update-url.txt");
            if (File.Exists(debugFeedFile))
            {
                var debugUrl = File.ReadAllText(debugFeedFile).Trim();
                if (Uri.TryCreate(debugUrl, UriKind.Absolute, out var debugUri))
                {
                    manifestUri = debugUri;
                    AppLog.Info("Android 更新使用调试清单地址：" + debugUri);
                }
            }
        }
        catch
        {
            // 调试镜像读取失败不影响默认 GitHub feed。
        }
#endif

        // 复用 PC 的 GitHub Releases 清单 / 流式下载 / SHA-256 校验，只把资产键切成 android。
        GitHubReleasesUpdater CreateClient(Uri? uri, string? urlPrefix = null) => new(
            currentVersion,
            _updateDirectory,
            Path.Combine(_updateDirectory, "work"),
            "StockLab-Android.apk",
            assetKey: "android",
            manifestUri: uri,
            assetUrlPrefix: urlPrefix);

        _primaryReleaseClient = CreateClient(manifestUri);
        _releaseClients = new List<GitHubReleasesUpdater> { _primaryReleaseClient };
        _activeReleaseClient = _primaryReleaseClient;

        // 调试 / 自定义清单只使用给定地址（避免本地验证误走代理）；正式流程才会加官方代理回退。
        if (manifestUri is null)
        {
            var officialManifest = new Uri(
                $"https://github.com/{GitHubReleasesUpdater.DefaultOwner}/{GitHubReleasesUpdater.DefaultRepository}/releases/latest/download/latest.json");
            foreach (var prefix in MirrorUrlPrefixes)
            {
                _releaseClients.Add(CreateClient(new Uri(prefix + officialManifest.AbsoluteUri), prefix));
            }
        }

        AppLog.Info($"Android 更新服务已启用：当前 v{_primaryReleaseClient.CurrentVersion}，更新源 {_releaseClients.Count} 个，缓存 {_updateDirectory}");
    }

    public string CurrentVersion => _primaryReleaseClient.CurrentVersion;

    public bool CanInstallUpdate => true;

    public string InstallBlockedReason => string.Empty;

    public string ReleasesPageUrl => _primaryReleaseClient.ReleasesPageUrl;

    public UpdatePlatformKind Platform => UpdatePlatformKind.AndroidApk;

    public string CardHint => "从 GitHub Releases 检查新版本。下载 APK 并校验 SHA-256 后打开系统安装器；按提示确认安装，配置与持仓保留。";

    public string CardFootnote => "Android 需要您在系统安装器中确认安装（不能静默覆盖）。直连 GitHub 失败时会自动尝试公开下载镜像；也可开启系统代理 / VPN 后重试，或点「打开发布页」手动下载 android.apk。";

    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        UpdateCheckResult? lastFailure = null;
        foreach (var client in _releaseClients)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return UpdateCheckResult.Failure("已取消检查更新。");
            }

            var result = await client.CheckForUpdatesAsync(cancellationToken);
            if (result.Success)
            {
                _activeReleaseClient = client;
                return result;
            }

            lastFailure = result;
            AppLog.Info("Android 更新源检查失败，将尝试下一个可用源：" + result.Message);
        }

        _activeReleaseClient = _primaryReleaseClient;
        return lastFailure ?? UpdateCheckResult.Failure("没有可用的更新源，请检查网络后重试。");
    }

    public async Task<UpdatePreparationResult> DownloadAndPrepareUpdateAsync(
        UpdateInfo update,
        IProgress<UpdateProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (update is null)
        {
            return PreparationFailed("没有可安装的更新。");
        }

        var destination = Path.Combine(_updateDirectory, update.Asset.File);
        if (!IsWithinUpdateDirectory(destination))
        {
            return PreparationFailed("更新安装包路径不合法。");
        }

        try
        {
            Directory.CreateDirectory(_updateDirectory);

            // 清理上次遗留的 APK（当前目标除外）；失败不影响下载。
            foreach (var oldApk in Directory.EnumerateFiles(_updateDirectory, "*.apk"))
            {
                if (!string.Equals(Path.GetFullPath(oldApk), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(oldApk); } catch { /* 暂被系统安装器使用则跳过 */ }
                }
            }

            return await _activeReleaseClient.DownloadUpdateFileAsync(update, destination, progress, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            return PreparationFailed("准备 Android 更新失败：" + ex.Message);
        }
    }

    public Task<UpdateLaunchResult> LaunchInstallerAsync(PreparedUpdate prepared)
    {
        if (prepared is null ||
            string.IsNullOrWhiteSpace(prepared.PackagePath) ||
            !File.Exists(prepared.PackagePath) ||
            !IsWithinUpdateDirectory(prepared.PackagePath))
        {
            return Task.FromResult(LaunchFailed("更新 APK 不完整，请重新检查并下载更新。"));
        }

        if (!CanInstallFromUnknownSources())
        {
            return Task.FromResult(RequestUnknownSourcesPermission(prepared));
        }

        try
        {
            var javaFile = new Java.IO.File(prepared.PackagePath);
            var authority = _context.PackageName + FileProviderAuthoritySuffix;
            var uri = AndroidX.Core.Content.FileProvider.GetUriForFile(_context, authority, javaFile);

            var intent = new Intent(Intent.ActionView);
            intent.SetDataAndType(uri, ApkMimeType);
            intent.AddFlags(ActivityFlags.GrantReadUriPermission);
            intent.AddFlags(ActivityFlags.NewTask);
            intent.ClipData = ClipData.NewRawUri("StockLab update", uri);
            _context.StartActivity(intent);

            return Task.FromResult(new UpdateLaunchResult
            {
                Started = true,
                Message = $"已打开系统安装器：请确认安装 v{prepared.Update.Version}。完成后按系统提示点「打开」，或稍后重新打开应用。",
            });
        }
        catch (Exception ex)
        {
            return Task.FromResult(LaunchFailed("无法打开 Android 系统安装器：" + ex.Message));
        }
    }

    public bool TryOpenReleasesPage(UpdateInfo? update, out string error)
    {
        error = string.Empty;
        var url = update?.Manifest.ReleaseUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            url = _primaryReleaseClient.ReleasesPageUrl;
        }

        try
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var parsed) ||
                (parsed.Scheme != Uri.UriSchemeHttps && parsed.Scheme != Uri.UriSchemeHttp))
            {
                error = "发布页地址不合法";
                return false;
            }

            var intent = new Intent(Intent.ActionView);
            intent.SetData(global::Android.Net.Uri.Parse(url));
            intent.AddFlags(ActivityFlags.NewTask);
            _context.StartActivity(intent);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private bool CanInstallFromUnknownSources()
    {
        try
        {
            return _context.PackageManager?.CanRequestPackageInstalls() == true;
        }
        catch
        {
            return false;
        }
    }

    private UpdateLaunchResult RequestUnknownSourcesPermission(PreparedUpdate prepared)
    {
        var version = prepared.Update.Version;
        var packageUri = global::Android.Net.Uri.Parse("package:" + _context.PackageName);
        var message = $"请允许本应用安装 APK：已打开系统设置。开启「允许来自此来源的应用」后返回，再点「安装下载好的 v{version}」。";

        try
        {
            var settings = new Intent("android.settings.MANAGE_UNKNOWN_APP_SOURCES", packageUri);
            settings.AddFlags(ActivityFlags.NewTask);
            _context.StartActivity(settings);
            return new UpdateLaunchResult { Started = false, NeedsUserAction = true, Message = message };
        }
        catch (Exception firstError)
        {
            AppLog.Error("Android 无法打开安装未知应用设置：", firstError);
            // 个别 ROM 没有 MANAGE_UNKNOWN_APP_SOURCES，退回本应用详情页（通常也可进入安装未知应用开关）。
            try
            {
                var details = new Intent("android.settings.APPLICATION_DETAILS_SETTINGS", packageUri);
                details.AddFlags(ActivityFlags.NewTask);
                _context.StartActivity(details);
                return new UpdateLaunchResult { Started = false, NeedsUserAction = true, Message = message };
            }
            catch (Exception ex)
            {
                AppLog.Error("Android 无法打开应用详情设置：", ex);
                return new UpdateLaunchResult
                {
                    Started = false,
                    NeedsUserAction = true,
                    Message = $"无法自动打开系统安装权限页。请到系统设置 → 应用 → 特殊权限 → 安装未知应用 中允许本应用，然后返回再点「安装下载好的 v{version}」。",
                };
            }
        }
    }

    private bool IsWithinUpdateDirectory(string path)
    {
        try
        {
            var full = Path.GetFullPath(path);
            var root = Path.GetFullPath(_updateDirectory);
            if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;
            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static UpdateVersion ReadCurrentVersion(Context context)
    {
        try
        {
            var manager = context.PackageManager;
            var packageName = context.PackageName;
            if (manager is not null && !string.IsNullOrWhiteSpace(packageName))
            {
#pragma warning disable CS0618 // 兼容 API 34+ 的 Android 绑定，取 versionName 即可
                var info = manager.GetPackageInfo(packageName, 0);
#pragma warning restore CS0618
                if (info is not null && UpdateVersion.TryParse(info.VersionName, out var version))
                {
                    return version;
                }
            }
        }
        catch
        {
            // 版本读取失败时使用程序集版本兜底。
        }

        return UpdateVersion.FromAssembly(typeof(StockLab.UI.App).Assembly);
    }

    private static UpdatePreparationResult PreparationFailed(string message) =>
        new() { Success = false, Message = message };

    private static UpdateLaunchResult LaunchFailed(string message) =>
        new() { Started = false, Message = message };
}
