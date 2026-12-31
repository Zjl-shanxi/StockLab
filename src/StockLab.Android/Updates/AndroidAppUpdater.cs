using Android.Content;
using Android.Content.PM;
using System.Security.Cryptography;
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
    /// 官方 GitHub 不可达时的 Android 回退（2026-12 实测可用）。它们是第三方免费代理，
    /// 只作为通道；无论清单来自哪里，交给安装器前都必须在本地校验 APK 的包名、签名与 versionCode，
    /// 因为攻击者控制的代理可以编造整份 latest.json（含自洽的 SHA-256）。PC 更新器不启用此回退。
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
#if DEBUG
        var overrideUrl = Environment.GetEnvironmentVariable(GitHubReleasesUpdater.ManifestUrlEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(overrideUrl) &&
            Uri.TryCreate(overrideUrl.Trim(), UriKind.Absolute, out var parsed))
        {
            manifestUri = parsed;
        }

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
        // 注意：回退客户端也仅用于下载（不用于信任其清单？见下），修复红队 #1：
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

    public string CardHint => "从 GitHub Releases 检查新版本。APK 下载支持断点续传与多线程加速，校验 SHA-256 后打开系统安装器；按提示确认安装，配置与持仓保留。";

    public string CardFootnote => "Android 需要您在系统安装器中确认安装（不能静默覆盖）。直连 GitHub 失败时会自动尝试公开下载镜像，并在安装前校验 APK 的包名、签名与版本号；也可开启系统代理 / VPN 后重试，或点「打开发布页」手动下载 android.apk。";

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

            // 清理旧版本的 APK 与残留分片（当前目标及它自己的 .part* 保留，用于断点续传）；失败不影响下载。
            var destinationFull = Path.GetFullPath(destination);
            var destinationPrefix = destinationFull + ".";
            foreach (var old in Directory.EnumerateFiles(_updateDirectory))
            {
                var oldFull = Path.GetFullPath(old);
                if (string.Equals(oldFull, destinationFull, StringComparison.OrdinalIgnoreCase) ||
                    oldFull.StartsWith(destinationPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var oldName = Path.GetFileName(oldFull);
                if (!oldName.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) &&
                    !oldName.Contains(".apk.part", StringComparison.OrdinalIgnoreCase) &&
                    !oldName.EndsWith(".parts.json", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try { File.Delete(oldFull); } catch { /* 暂被系统安装器使用则跳过 */ }
            }

            // 清单可能来自官方或某个镜像；下载失败时依次尝试 active → 其它镜像 / 官方，
            // 每个候选最终都要通过 SHA-256 与 APK 包名 / 签名 / versionCode 校验。
            var order = new List<GitHubReleasesUpdater> { _activeReleaseClient };
            order.AddRange(_releaseClients.Where(c => !ReferenceEquals(c, _activeReleaseClient)));
            UpdatePreparationResult? lastFailure = null;
            foreach (var client in order)
            {
                var attempt = await client.DownloadUpdateFileAsync(update, destination, progress, cancellationToken)
                    .ConfigureAwait(false);
                if (attempt.Success && attempt.Prepared is not null)
                {
                    return attempt;
                }

                lastFailure = attempt;
                AppLog.Info("Android 更新下载源失败，将尝试下一个可用源：" + attempt.Message);
                if (cancellationToken.IsCancellationRequested)
                {
                    return PreparationFailed("已取消更新。");
                }
            }

            return lastFailure ?? PreparationFailed("下载 Android 更新失败：没有可用下载源。");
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
            if (!VerifyApkPackage(prepared, out var verifyError))
            {
                TryDeleteApk(prepared.PackagePath);
                return Task.FromResult(LaunchFailed(verifyError));
            }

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
        // 不采用代理返回清单中的 releaseUrl（可能被用来钓鱼）；始终打开固定官方 Releases 页。
        var url = _primaryReleaseClient.ReleasesPageUrl;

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

    /// <summary>
    /// 红队加固：第三方代理可返回自洽但伪造的 latest.json + APK，SHA-256 只防传输损坏，不能证明来源。
    /// 交给系统安装器前从 APK 自身读取 packageName / versionCode / 签名证书，必须与已安装的 StockLab 相同。
    /// </summary>
    private bool VerifyApkPackage(PreparedUpdate prepared, out string error)
    {
        error = string.Empty;
        try
        {
            var pm = _context.PackageManager;
            if (pm is null || string.IsNullOrWhiteSpace(prepared.PackagePath))
            {
                error = "无法读取更新包：系统 PackageManager 不可用。";
                return false;
            }

            var archive = pm.GetPackageArchiveInfo(prepared.PackagePath, PackageInfoFlags.SigningCertificates);
            if (archive is null || string.IsNullOrWhiteSpace(archive.PackageName))
            {
                error = "更新文件不是有效的 Android 安装包，已拒绝安装。";
                return false;
            }

            var installed = pm.GetPackageInfo(_context.PackageName ?? string.Empty, PackageInfoFlags.SigningCertificates);
            if (installed is null)
            {
                error = "无法读取当前已安装版本，已拒绝安装更新。";
                return false;
            }

            if (!string.Equals(archive.PackageName, _context.PackageName, StringComparison.Ordinal))
            {
                error = $"更新包的应用身份（{archive.PackageName}）与当前应用不一致，已拒绝安装。";
                return false;
            }

            if (archive.LongVersionCode <= installed.LongVersionCode)
            {
                error = $"更新包版本号（{archive.LongVersionCode}）未高于当前版本（{installed.LongVersionCode}），已拒绝安装。";
                return false;
            }

            var archiveCerts = SignerDigests(archive);
            var installedCerts = SignerDigests(installed);
            if (archiveCerts.Count == 0 || installedCerts.Count == 0 ||
                !archiveCerts.SetEquals(installedCerts))
            {
                error = "更新包签名证书与当前应用不一致，已拒绝安装（可能是下载源被篡改）。";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = "校验更新包失败，已拒绝安装：" + ex.Message;
            return false;
        }
    }

    private static HashSet<string> SignerDigests(PackageInfo package)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        var signers = package.SigningInfo?.GetApkContentsSigners();
        if (signers is null)
        {
            return result;
        }

        foreach (var signer in signers)
        {
            var bytes = signer?.ToByteArray();
            if (bytes is { Length: > 0 })
            {
                result.Add(Convert.ToHexString(SHA256.HashData(bytes)));
            }
        }

        return result;
    }

    private static void TryDeleteApk(string? path)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // 清理失败不影响拒绝安装。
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
