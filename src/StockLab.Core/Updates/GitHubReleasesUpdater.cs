using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StockLab.Core.Updates;

/// <summary>
/// 不依赖自建服务器的 GitHub Releases 更新器。
/// 热路径只使用 Release 资产里的 latest.json 与固定 ``releases/latest/download`` 路径，
/// 不调用 GitHub API，因此不消耗 API 限额；下载后必须通过 latest.json 中的 SHA-256 校验。
/// Windows 绿色版可自动替换并重启；Android 宿主可用同一客户端检查 / 下载 / 校验 APK（assetKey = android），
/// 再由宿主交给系统安装器。桌面自动替换不适用于 bin\Debug、只读目录、安装器等场景。
/// </summary>
public sealed class GitHubReleasesUpdater : IAppUpdateService, IDisposable
{
    public const string DefaultOwner = "Zjl-shanxi";

    public const string DefaultRepository = "StockLab";

    public const string DefaultExecutableName = "JaSeq 持仓统筹.exe";

    /// <summary>测试或镜像用：覆盖 latest.json 地址的环境变量；正式用户不需要设置。</summary>
    public const string ManifestUrlEnvironmentVariable = "STOCKLAB_UPDATE_MANIFEST_URL";

    private const int MaxManifestBytes = 512 * 1024;

    private const long MaxExtractedBytes = 2L * 1024 * 1024 * 1024;

    /// <summary>单个安装包允许的最大字节数（防止被篡改的清单声明超大文件耗尽缓存/磁盘）。</summary>
    private const long MaxAssetBytes = 512L * 1024 * 1024;

    private const int MaxArchiveEntries = 5000;

    private static readonly Regex TagPattern = new(@"^v[0-9]+\.[0-9]+\.[0-9]+$", RegexOptions.CultureInvariant);

    private static readonly Regex Sha256Pattern = new(@"^[0-9a-fA-F]{64}$", RegexOptions.CultureInvariant);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly Lazy<string> UpdateScript = new(LoadUpdateScript, LazyThreadSafetyMode.ExecutionAndPublication);

    private readonly HttpClient _http;

    private readonly bool _ownsHttp;

    private readonly UpdateVersion _currentVersion;

    private readonly string _installRoot;

    private readonly string _updatesRoot;

    private readonly string _executableName;

    private readonly string _assetKey;

    private readonly string _assetSuffix;

    /// <summary>Android 回退代理前缀（如 https://ghproxy.net/）；Windows 正式更新始终留空。</summary>
    private readonly string _assetUrlPrefix;

    private readonly Uri _manifestUri;

    private readonly string _releasesPageUrl;

    private readonly bool _canInstallInPlace;

    private readonly string _installBlockedReason;

    /// <param name="currentVersion">当前版本（1.2.3）。</param>
    /// <param name="installRoot">程序所在目录（绿色版根目录）。</param>
    /// <param name="updatesRoot">更新缓存目录，必须与程序目录同卷且在程序目录之外。</param>
    /// <param name="executableName">包内 / 当前程序目录内启动用 exe 文件名。</param>
    /// <param name="owner">GitHub 仓库所有者。</param>
    /// <param name="repository">GitHub 仓库名。</param>
    /// <param name="manifestUri">测试 / 镜像覆盖的 latest.json 地址。</param>
    /// <param name="httpClient">可注入的 HttpClient（单测用）；拥有者负责释放。</param>
    /// <param name="assetKey">latest.json 的 assets 键；默认按当前系统/架构推断（Windows 为 win-x64）。Android 宿主传 android。</param>
    /// <param name="assetUrlPrefix">可选：下载资产时加在官方资产 URL 前的代理前缀；仅 Android 宿主回退时使用。</param>
    public GitHubReleasesUpdater(
        UpdateVersion currentVersion,
        string installRoot,
        string updatesRoot,
        string executableName = DefaultExecutableName,
        string owner = DefaultOwner,
        string repository = DefaultRepository,
        Uri? manifestUri = null,
        HttpClient? httpClient = null,
        string? assetKey = null,
        string? assetUrlPrefix = null)
    {
        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repository))
        {
            throw new ArgumentException("GitHub 仓库 owner / repository 不能为空");
        }

        if (string.IsNullOrWhiteSpace(executableName) ||
            executableName != Path.GetFileName(executableName) ||
            executableName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException("可执行文件名不合法", nameof(executableName));
        }

        _currentVersion = currentVersion;
        _installRoot = NormalizeDirectory(installRoot);
        _updatesRoot = NormalizeDirectory(updatesRoot);
        _executableName = executableName;
        _assetKey = string.IsNullOrWhiteSpace(assetKey) ? CurrentAssetKey() : assetKey.Trim().ToLowerInvariant();
        _assetSuffix = _assetKey.StartsWith("android", StringComparison.OrdinalIgnoreCase) ? ".apk" : ".zip";
        _assetUrlPrefix = string.IsNullOrWhiteSpace(assetUrlPrefix) ? string.Empty : assetUrlPrefix.Trim();
        _releasesPageUrl = $"https://github.com/{owner}/{repository}/releases";
        _manifestUri = manifestUri ?? new Uri($"https://github.com/{owner}/{repository}/releases/latest/download/latest.json");
        _http = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        _ownsHttp = httpClient is null;
        if (_ownsHttp)
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("StockLab-Updater/" + currentVersion);
        }

        _canInstallInPlace = CheckCanInstallInPlace(out _installBlockedReason);
    }

    /// <summary>当前版本号（1.2.3）。</summary>
    public string CurrentVersion => _currentVersion.ToString();

    public UpdatePlatformKind Platform => UpdatePlatformKind.WindowsPortable;

    /// <summary>本 Windows 绿色版是否支持程序内替换（界面显示更新卡片 / 下载按钮时使用）。</summary>
    public bool CanInstallUpdate => _canInstallInPlace;

    public string CardHint => "从 GitHub Releases 检查新版本（无需自建服务器）。下载后先校验 SHA-256，再自动重启替换程序文件；Settings 与 Logs 会保留。";

    public string CardFootnote => "绿色版请解压到有写入权限的文件夹；开发构建或网络无法访问 GitHub 时，用「打开发布页」手动下载完整 zip。";

    /// <summary>GitHub Releases 网页（手动下载入口）。</summary>
    public string ReleasesPageUrl => _releasesPageUrl;

    /// <summary>当前目录是否可由程序内更新器自动替换。</summary>
    public bool CanInstallInPlace => _canInstallInPlace;

    /// <summary>不能自动安装时的可读原因。</summary>
    public string InstallBlockedReason => _installBlockedReason;

    /// <summary>程序所在目录（已去掉末尾分隔符）。</summary>
    public string InstallRoot => _installRoot;

    /// <summary>下载缓存目录（默认是程序同级的 .stocklab-updates）。</summary>
    public string UpdatesRoot => _updatesRoot;

    /// <summary>
    /// 桌面进程启动时构造：版本取入口程序集，缓存目录在程序目录的同级隐藏目录，
    /// 保证更新暂存与程序目录同卷可用目录重命名原子切换。
    /// </summary>
    public static GitHubReleasesUpdater CreateForCurrentInstall()
    {
        var installRoot = NormalizeDirectory(AppContext.BaseDirectory);
        var executableName = DefaultExecutableName;
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath) &&
            !Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            executableName = Path.GetFileName(processPath);
        }

        var version = UpdateVersion.FromAssembly(Assembly.GetEntryAssembly() ?? typeof(GitHubReleasesUpdater).Assembly);
        var parent = Directory.GetParent(installRoot)?.FullName ?? Path.GetTempPath();
        var updatesRoot = Path.Combine(parent, ".stocklab-updates");

        Uri? manifestUri = null;
#if DEBUG
        var overrideUrl = Environment.GetEnvironmentVariable(ManifestUrlEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(overrideUrl) && Uri.TryCreate(overrideUrl.Trim(), UriKind.Absolute, out var parsed))
        {
            manifestUri = parsed;
        }
#endif

        return new GitHubReleasesUpdater(version, installRoot, updatesRoot, executableName, manifestUri: manifestUri);
    }

    /// <summary>
    /// 获取 latest.json 并比较版本。不抛网络异常：失败时返回 Success=false 与中文原因。
    /// 每次手动检查都是重新读取最新的 Release 清单，不使用上次结果。
    /// </summary>
    public async Task<UpdateCheckResult> CheckForUpdatesAsync(CancellationToken cancellationToken = default)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var token = timeout.Token;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _manifestUri);
            request.Headers.UserAgent.ParseAdd("StockLab-Updater/" + _currentVersion);
            request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true, NoStore = true };

            using var response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                return UpdateCheckResult.Failure(DescribeManifestHttpFailure(response.StatusCode));
            }

            var json = await ReadLimitedStringAsync(response.Content, MaxManifestBytes, token).ConfigureAwait(false);
            if (json is null)
            {
                return UpdateCheckResult.Failure("发布清单异常：文件过大。");
            }

            if (!TryParseManifest(json, out var manifest, out var parseError) || manifest is null)
            {
                return UpdateCheckResult.Failure(parseError);
            }

            if (!UpdateVersion.TryParse(manifest.Version, out var latest))
            {
                return UpdateCheckResult.Failure("发布清单版本号不合法：" + manifest.Version);
            }

            if (latest <= _currentVersion)
            {
                return UpdateCheckResult.Current(latest == _currentVersion
                    ? $"当前已是最新版本 v{_currentVersion}。"
                    : $"当前版本 v{_currentVersion} 已高于最新发布 v{latest}。");
            }

            if (!TryCreateUpdateInfo(manifest, latest, out var info, out var infoError) || info is null)
            {
                return UpdateCheckResult.Failure(infoError);
            }

            return UpdateCheckResult.Available($"发现新版本 v{latest}（当前 v{_currentVersion}）。", info);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return UpdateCheckResult.Failure("连接 GitHub 发布服务超时，请检查网络或代理后重试。");
        }
        catch (HttpRequestException ex)
        {
            return UpdateCheckResult.Failure("无法连接 GitHub 发布服务：" + Shorten(ex.Message));
        }
        catch (Exception ex)
        {
            return UpdateCheckResult.Failure("检查更新失败：" + Shorten(ex.Message));
        }
    }

    /// <summary>
    /// 下载、校验 SHA-256、安全解压并准备 latest.json 指向的平台安装包。
    /// 解压后的目录保持不动直到用户确认更新；任何失败返回 Success=false，不抛异常。
    /// </summary>
    public async Task<UpdatePreparationResult> DownloadAndPrepareUpdateAsync(
        UpdateInfo update,
        IProgress<UpdateProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (update is null)
        {
            return PreparationFailed("没有可安装的更新。");
        }

        if (!_canInstallInPlace)
        {
            return PreparationFailed(_installBlockedReason);
        }

        if (!IsSafeTag(update.Manifest.Tag))
        {
            return PreparationFailed("发布清单的 Git tag 不合法，已拒绝下载。");
        }

        if (!ValidateAsset(update.Asset, _assetSuffix, out var downloadUrl, out var assetError))
        {
            return PreparationFailed(assetError);
        }

        downloadUrl = ResolveAssetDownloadUrl(downloadUrl);

        var workDir = Path.Combine(_updatesRoot, update.Manifest.Tag);
        var packagePath = Path.Combine(workDir, "package.zip");
        var extractDir = Path.Combine(workDir, "package");
        var scriptPath = Path.Combine(workDir, "apply-update.ps1");

        try
        {
            // 同一 tag 重试前清掉上次失败留下的暂存；上一次已成功切换的目录不在这里。
            if (Directory.Exists(workDir))
            {
                Directory.Delete(workDir, recursive: true);
            }

            Directory.CreateDirectory(workDir);

            await DownloadAndVerifyAssetAsync(update, downloadUrl, packagePath, progress, cancellationToken)
                .ConfigureAwait(false);

            progress?.Report(new UpdateProgress(UpdateProgressStage.Extracting, update.Asset.Size, update.Asset.Size));
            Directory.CreateDirectory(extractDir);
            ValidateArchive(packagePath, extractDir);
            ZipFile.ExtractToDirectory(packagePath, extractDir, overwriteFiles: false);

            var packageRoot = FindPackageRoot(extractDir, _executableName, out var rootError);
            if (packageRoot is null)
            {
                throw new UpdateFailureException(rootError);
            }

            await File.WriteAllTextAsync(scriptPath, UpdateScript.Value, new UTF8Encoding(false), cancellationToken)
                .ConfigureAwait(false);
            var logFile = Path.Combine(workDir, "apply-update.log");

            // zip 已解压成功，留着只会每次更新多占几十 MB；日志和脚本很小，保留用于排障。
            TryDeleteFile(packagePath);

            var prepared = new PreparedUpdate
            {
                Update = update,
                InstallRoot = _installRoot,
                StagingDir = packageRoot,
                ScriptPath = scriptPath,
                LogFile = logFile,
            };

            progress?.Report(new UpdateProgress(UpdateProgressStage.Ready, update.Asset.Size, update.Asset.Size));
            return new UpdatePreparationResult { Success = true, Prepared = prepared, Message = "更新包已下载并通过 SHA-256 校验。" };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            TryDeleteDirectory(workDir);
            return PreparationFailed("已取消更新。");
        }
        catch (UpdateFailureException ex)
        {
            TryDeleteDirectory(workDir);
            return PreparationFailed(ex.Message);
        }
        catch (HttpRequestException ex)
        {
            TryDeleteDirectory(workDir);
            return PreparationFailed("下载更新失败：" + Shorten(ex.Message));
        }
        catch (Exception ex)
        {
            TryDeleteDirectory(workDir);
            return PreparationFailed("准备更新失败：" + Shorten(ex.Message));
        }
    }

    /// <summary>
    /// 下载安装包并用 latest.json 的大小与 SHA-256 校验。
    /// 支持 HTTP Range 断点续传、多连接分段下载与自动重试；网络中断时保留 .part 分片供下次继续。失败抛 UpdateFailureException。
    /// </summary>
    private async Task DownloadAndVerifyAssetAsync(
        UpdateInfo update,
        string downloadUrl,
        string packagePath,
        IProgress<UpdateProgress>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(new UpdateProgress(UpdateProgressStage.Downloading, 0, update.Asset.Size));

        // 完整文件已经存在且校验通过（例如上次解压前进程退出）：直接复用，不再重新下载。
        if (File.Exists(packagePath) &&
            new FileInfo(packagePath).Length == update.Asset.Size &&
            await MatchesExpectedHashAsync(packagePath, update.Asset.Sha256, cancellationToken).ConfigureAwait(false))
        {
            progress?.Report(new UpdateProgress(UpdateProgressStage.Downloading, update.Asset.Size, update.Asset.Size));
            progress?.Report(new UpdateProgress(UpdateProgressStage.Verifying, update.Asset.Size, update.Asset.Size));
            return;
        }

        if (File.Exists(packagePath))
        {
            TryDeleteFile(packagePath);
        }

        var useRange = await ProbeRangeAsync(downloadUrl, cancellationToken).ConfigureAwait(false);

        // 最多两次完整尝试：断点拼出的文件 SHA-256 不一致时丢弃分片、从头重下一次。
        for (var fullAttempt = 0; fullAttempt < 2; fullAttempt++)
        {
            if (useRange)
            {
                try
                {
                    var state = ReadOrCreateDownloadState(update, packagePath);
                    await DownloadChunksAsync(update, downloadUrl, packagePath, state, progress, cancellationToken)
                        .ConfigureAwait(false);
                    await MergeChunksAsync(packagePath, state, cancellationToken).ConfigureAwait(false);
                }
                catch (RangeNotSupportedException)
                {
                    // 探测时支持 Range、真正下载却返回 200：退回单流重新下载，避免把整包内容追加进分片。
                    useRange = false;
                    CleanupDownloadFiles(packagePath);
                    TryDeleteFile(packagePath);
                    await DownloadSingleStreamAsync(update, downloadUrl, packagePath, progress, cancellationToken)
                        .ConfigureAwait(false);
                }
            }
            else
            {
                await DownloadSingleStreamAsync(update, downloadUrl, packagePath, progress, cancellationToken)
                    .ConfigureAwait(false);
            }

            var downloadedLength = new FileInfo(packagePath).Length;
            if (downloadedLength != update.Asset.Size)
            {
                if (useRange) CleanupDownloadFiles(packagePath);
                TryDeleteFile(packagePath);
                throw new UpdateFailureException(
                    $"安装包大小与发布清单不一致（应为 {update.Asset.Size} 字节，实际 {downloadedLength} 字节）。");
            }

            progress?.Report(new UpdateProgress(UpdateProgressStage.Verifying, update.Asset.Size, update.Asset.Size));
            if (await MatchesExpectedHashAsync(packagePath, update.Asset.Sha256, cancellationToken).ConfigureAwait(false))
            {
                if (useRange) CleanupDownloadFiles(packagePath);
                return;
            }

            TryDeleteFile(packagePath);
            if (useRange) CleanupDownloadFiles(packagePath);
            if (fullAttempt == 0)
            {
                progress?.Report(new UpdateProgress(UpdateProgressStage.Downloading, 0, update.Asset.Size));
                continue;
            }

            throw new UpdateFailureException("安装包校验失败（SHA-256 不一致），已丢弃下载文件。");
        }
    }

    private const int StallTimeoutSeconds = 25;

    private const int ChunkDownloadAttempts = 5;

    /// <summary>下载进度按分片共享；写入用锁保护（分片并发），比例限制在 0-100。</summary>
    private static void ReportChunkProgress(IProgress<UpdateProgress>? progress, DownloadProgressState state)
    {
        long downloaded;
        lock (state)
        {
            var now = Environment.TickCount64;
            downloaded = Math.Min(state.Downloaded, state.Total);
            var percent = state.Total > 0 ? (int)(downloaded * 100L / state.Total) : 0;
            if (now - state.LastReportAt < 160 && percent != 100) return;
            state.LastReportAt = now;
        }

        progress?.Report(new UpdateProgress(UpdateProgressStage.Downloading, downloaded, state.Total));
    }

    /// <summary>探测下载源是否支持 HTTP Range；不支持时退回单流下载。</summary>
    private async Task<bool> ProbeRangeAsync(string downloadUrl, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
                request.Headers.UserAgent.ParseAdd("StockLab-Updater/" + _currentVersion);
                request.Headers.Range = new RangeHeaderValue(0, 0);
                using var response = await SendWithHeaderTimeoutAsync(request, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.PartialContent)
                {
                    var range = response.Content.Headers.ContentRange;
                    return range is not null && range.From == 0 && range.To == 0 && range.Length > 0;
                }

                if (response.StatusCode == HttpStatusCode.OK)
                {
                    return false;
                }

                if ((int)response.StatusCode < 500)
                {
                    return false;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch
            {
                // 探测失败按不支持 Range 处理；随后的单流下载会给出更准确的错误信息。
            }

            if (attempt == 0)
            {
                await Task.Delay(350, cancellationToken).ConfigureAwait(false);
            }
        }

        return false;
    }

    private async Task<HttpResponseMessage> SendWithHeaderTimeoutAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var headerTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        headerTimeout.CancelAfter(TimeSpan.FromSeconds(30));
        return await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, headerTimeout.Token).ConfigureAwait(false);
    }

    private static int SelectChunkCount(long totalSize) =>
        totalSize >= 16L * 1024 * 1024 ? 4 : totalSize >= 4L * 1024 * 1024 ? 2 : 1;

    private static long ChunkSize(long totalSize, int chunkCount) =>
        (totalSize + chunkCount - 1) / chunkCount;

    private static long ChunkLength(long totalSize, long chunkSize, int index)
    {
        var start = index * chunkSize;
        return Math.Max(0L, Math.Min(totalSize, start + chunkSize) - start);
    }

    private static string PartPath(string packagePath, int index) => packagePath + ".part" + index;

    private static string PartStatePath(string packagePath) => packagePath + ".parts.json";

    private static bool ValidatePartFiles(string packagePath, long totalSize, int chunkCount)
    {
        var chunkSize = ChunkSize(totalSize, chunkCount);
        for (var i = 0; i < chunkCount; i++)
        {
            var part = PartPath(packagePath, i);
            if (File.Exists(part) && new FileInfo(part).Length > ChunkLength(totalSize, chunkSize, i))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>读取断点状态；SHA / 大小 / 分片数不匹配或分片损坏时清空重建。</summary>
    private static DownloadState ReadOrCreateDownloadState(UpdateInfo update, string packagePath)
    {
        var expectedChunks = SelectChunkCount(update.Asset.Size);
        var statePath = PartStatePath(packagePath);
        try
        {
            if (File.Exists(statePath))
            {
                var loaded = JsonSerializer.Deserialize<DownloadState>(File.ReadAllText(statePath), JsonOptions);
                if (loaded is not null &&
                    loaded.TotalSize == update.Asset.Size &&
                    loaded.ChunkCount == expectedChunks &&
                    string.Equals(loaded.Sha256, update.Asset.Sha256.Trim(), StringComparison.OrdinalIgnoreCase) &&
                    ValidatePartFiles(packagePath, update.Asset.Size, loaded.ChunkCount))
                {
                    return loaded;
                }
            }
        }
        catch
        {
            // 状态文件损坏时重建
        }

        CleanupDownloadFiles(packagePath);
        var state = new DownloadState
        {
            Sha256 = update.Asset.Sha256.Trim(),
            TotalSize = update.Asset.Size,
            ChunkCount = expectedChunks,
        };
        try
        {
            File.WriteAllText(statePath, JsonSerializer.Serialize(state, JsonOptions));
        }
        catch
        {
            // 状态写不了仍可在本次内存里继续下载；只是下次无法恢复。
        }

        return state;
    }

    private static void CleanupDownloadFiles(string packagePath)
    {
        TryDeleteFile(PartStatePath(packagePath));
        var directory = Path.GetDirectoryName(packagePath);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
        {
            return;
        }

        var prefix = Path.GetFileName(packagePath) + ".part";
        foreach (var file in Directory.EnumerateFiles(directory, prefix + "*"))
        {
            TryDeleteFile(file);
        }
    }

    /// <summary>按分片并发下载；失败时保留分片，下一次调用从各分片已有长度继续。</summary>
    private async Task DownloadChunksAsync(
        UpdateInfo update,
        string downloadUrl,
        string packagePath,
        DownloadState state,
        IProgress<UpdateProgress>? progress,
        CancellationToken cancellationToken)
    {
        var total = update.Asset.Size;
        var chunkSize = ChunkSize(total, state.ChunkCount);
        long existing = 0;
        for (var i = 0; i < state.ChunkCount; i++)
        {
            var part = PartPath(packagePath, i);
            if (File.Exists(part)) existing += new FileInfo(part).Length;
        }

        var progressState = new DownloadProgressState
        {
            Total = total,
            Downloaded = Math.Min(existing, total),
        };
        progress?.Report(new UpdateProgress(UpdateProgressStage.Downloading, progressState.Downloaded, total));

        using var runCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var tasks = new List<Task>(state.ChunkCount);
        for (var i = 0; i < state.ChunkCount; i++)
        {
            var start = i * chunkSize;
            var length = ChunkLength(total, chunkSize, i);
            if (length <= 0) continue;
            tasks.Add(DownloadChunkAsync(update, downloadUrl, packagePath, i, start, start + length - 1,
                progressState, progress, runCts.Token, cancellationToken));
        }

        Exception? failure = null;
        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        if (failure is not null)
        {
            runCts.Cancel();
            try
            {
                await Task.WhenAll(tasks).ConfigureAwait(false);
            }
            catch
            {
                // 已记录第一个失败原因，其余任务的取消异常忽略。
            }

            if (failure is RangeNotSupportedException)
            {
                throw new RangeNotSupportedException();
            }

            throw failure;
        }

        progress?.Report(new UpdateProgress(UpdateProgressStage.Downloading, total, total));
    }

    private async Task DownloadChunkAsync(
        UpdateInfo update,
        string downloadUrl,
        string packagePath,
        int index,
        long start,
        long end,
        DownloadProgressState progressState,
        IProgress<UpdateProgress>? progress,
        CancellationToken runToken,
        CancellationToken callerToken)
    {
        var partPath = PartPath(packagePath, index);
        var chunkLength = end - start + 1;
        var downloaded = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
        if (downloaded > chunkLength)
        {
            TryDeleteFile(partPath);
            downloaded = 0;
        }

        Exception? lastError = null;
        for (var attempt = 0; attempt < ChunkDownloadAttempts; attempt++)
        {
            if (downloaded >= chunkLength) return;
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
                request.Headers.UserAgent.ParseAdd("StockLab-Updater/" + _currentVersion);
                request.Headers.Range = new RangeHeaderValue(start + downloaded, end);
                using var response = await SendWithHeaderTimeoutAsync(request, runToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.PartialContent)
                {
                    var range = response.Content.Headers.ContentRange;
                    if (range is null || range.From != start + downloaded || range.To != end ||
                        range.Length is not > 0 || range.Length != update.Asset.Size)
                    {
                        throw new UpdateFailureException("下载服务器返回的分段范围与发布清单不一致，已停止下载。");
                    }
                }
                else if (response.StatusCode == HttpStatusCode.OK)
                {
                    throw new RangeNotSupportedException();
                }
                else
                {
                    throw new UpdateFailureException(DescribeAssetHttpFailure(response.StatusCode));
                }

                await using var input = await response.Content.ReadAsStreamAsync(runToken).ConfigureAwait(false);
                await using var output = new FileStream(
                    partPath,
                    FileMode.OpenOrCreate,
                    FileAccess.Write,
                    FileShare.None,
                    81920,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                output.SetLength(downloaded);
                output.Position = downloaded;
                var buffer = new byte[81920];
                while (downloaded < chunkLength)
                {
                    int read;
                    using (var readCts = CancellationTokenSource.CreateLinkedTokenSource(runToken))
                    {
                        readCts.CancelAfter(TimeSpan.FromSeconds(StallTimeoutSeconds));
                        read = await input.ReadAsync(
                            buffer.AsMemory(0, (int)Math.Min(buffer.Length, chunkLength - downloaded)),
                            readCts.Token).ConfigureAwait(false);
                    }

                    if (read <= 0) break;
                    await output.WriteAsync(buffer.AsMemory(0, read), runToken).ConfigureAwait(false);
                    downloaded += read;
                    lock (progressState)
                    {
                        progressState.Downloaded += read;
                    }
                    ReportChunkProgress(progress, progressState);
                }

                await output.FlushAsync(runToken).ConfigureAwait(false);
                if (downloaded >= chunkLength) return;
                throw new IOException("连接提前断开");
            }
            catch (OperationCanceledException) when (callerToken.IsCancellationRequested)
            {
                throw;
            }
            catch (RangeNotSupportedException)
            {
                throw;
            }
            catch (UpdateFailureException)
            {
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;
                if (attempt == ChunkDownloadAttempts - 1) break;
                await Task.Delay(TimeSpan.FromMilliseconds(350 * (1 << Math.Min(attempt, 4))), runToken).ConfigureAwait(false);
                downloaded = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;
                if (downloaded > chunkLength) downloaded = 0;
            }
        }

        throw new UpdateFailureException(
            $"下载中断（{Shorten(lastError?.Message ?? "网络错误")}），已保留断点，下次点击可继续。");
    }

    private async Task MergeChunksAsync(string packagePath, DownloadState state, CancellationToken cancellationToken)
    {
        await using var output = new FileStream(
            packagePath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            81920,
            FileOptions.Asynchronous);
        for (var i = 0; i < state.ChunkCount; i++)
        {
            var part = PartPath(packagePath, i);
            if (!File.Exists(part))
            {
                throw new UpdateFailureException("下载分片不完整，请重新下载更新。");
            }

            await using var input = new FileStream(
                part,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            await input.CopyToAsync(output, 81920, cancellationToken).ConfigureAwait(false);
        }

        await output.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task DownloadSingleStreamAsync(
        UpdateInfo update,
        string downloadUrl,
        string packagePath,
        IProgress<UpdateProgress>? progress,
        CancellationToken cancellationToken)
    {
        Exception? lastError = null;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, downloadUrl);
                request.Headers.UserAgent.ParseAdd("StockLab-Updater/" + _currentVersion);
                using var response = await SendWithHeaderTimeoutAsync(request, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    throw new UpdateFailureException(DescribeAssetHttpFailure(response.StatusCode));
                }

                await using var input = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                await using var output = new FileStream(
                    packagePath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    81920,
                    FileOptions.Asynchronous | FileOptions.SequentialScan);
                var buffer = new byte[81920];
                long received = 0;
                var lastPercent = -1;
                var lastAt = 0L;
                while (true)
                {
                    int read;
                    using (var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
                    {
                        readCts.CancelAfter(TimeSpan.FromSeconds(StallTimeoutSeconds));
                        read = await input.ReadAsync(buffer.AsMemory(), readCts.Token).ConfigureAwait(false);
                    }

                    if (read <= 0) break;
                    received += read;
                    if (received > update.Asset.Size)
                    {
                        throw new UpdateFailureException("安装包大小超过发布清单声明，已停止下载。");
                    }

                    await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    var percent = (int)Math.Min(100L, received * 100L / update.Asset.Size);
                    var now = Environment.TickCount64;
                    if (percent != lastPercent && (now - lastAt >= 160 || percent == 100))
                    {
                        progress?.Report(new UpdateProgress(UpdateProgressStage.Downloading, received, update.Asset.Size));
                        lastPercent = percent;
                        lastAt = now;
                    }
                }

                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
                if (received != update.Asset.Size)
                {
                    throw new IOException($"安装包大小与发布清单不一致（应为 {update.Asset.Size} 字节，实际 {received} 字节）。");
                }

                progress?.Report(new UpdateProgress(UpdateProgressStage.Downloading, received, update.Asset.Size));
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                TryDeleteFile(packagePath);
                throw;
            }
            catch (UpdateFailureException)
            {
                TryDeleteFile(packagePath);
                throw;
            }
            catch (Exception ex)
            {
                lastError = ex;
                TryDeleteFile(packagePath);
                if (attempt == 2) break;
                await Task.Delay(TimeSpan.FromMilliseconds(400 * (1 << attempt)), cancellationToken).ConfigureAwait(false);
            }
        }

        throw new UpdateFailureException("下载更新失败：" + Shorten(lastError?.Message ?? "网络错误"));
    }

    private static async Task<bool> MatchesExpectedHashAsync(string path, string expectedHex, CancellationToken cancellationToken)
    {
        byte[] expectedHash;
        try
        {
            expectedHash = Convert.FromHexString(expectedHex.Trim());
        }
        catch (FormatException)
        {
            throw new UpdateFailureException("发布清单中的 SHA-256 不合法。");
        }

        byte[] actualHash;
        await using (var stream = new FileStream(
                         path,
                         FileMode.Open,
                         FileAccess.Read,
                         FileShare.Read,
                         81920,
                         FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            actualHash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        }

        return expectedHash.Length == actualHash.Length && CryptographicOperations.FixedTimeEquals(expectedHash, actualHash);
    }

    /// <summary>
    /// 供 Android 宿主使用：下载 latest.json 对应 APK 到指定文件并校验 SHA-256；不解压 zip、不启动安装器。
    /// </summary>
    public async Task<UpdatePreparationResult> DownloadUpdateFileAsync(
        UpdateInfo update,
        string destinationPath,
        IProgress<UpdateProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (update is null)
        {
            return PreparationFailed("没有可安装的更新。");
        }

        if (string.IsNullOrWhiteSpace(destinationPath))
        {
            return PreparationFailed("更新安装包的保存路径为空。");
        }

        if (!IsSafeTag(update.Manifest.Tag))
        {
            return PreparationFailed("发布清单的 Git tag 不合法，已拒绝下载。");
        }

        if (!ValidateAsset(update.Asset, _assetSuffix, out var downloadUrl, out var assetError))
        {
            return PreparationFailed(assetError);
        }

        downloadUrl = ResolveAssetDownloadUrl(downloadUrl);

        var fullPath = Path.GetFullPath(destinationPath);
        try
        {
            var directory = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(directory))
            {
                return PreparationFailed("更新安装包的保存目录不合法。");
            }

            Directory.CreateDirectory(directory);

            // 不再在开始时删除目标文件或 .part 分片：下载器会校验完整文件并复用/续传已有分片。
            await DownloadAndVerifyAssetAsync(update, downloadUrl, fullPath, progress, cancellationToken)
                .ConfigureAwait(false);

            progress?.Report(new UpdateProgress(UpdateProgressStage.Ready, update.Asset.Size, update.Asset.Size));
            return new UpdatePreparationResult
            {
                Success = true,
                Message = "更新包已下载并通过 SHA-256 校验。",
                Prepared = new PreparedUpdate { Update = update, PackagePath = fullPath },
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 保留分片：用户取消或应用被杀后，下一次点击可断点续传。
            return PreparationFailed("已取消更新（已保存下载进度，下次可继续）。");
        }
        catch (UpdateFailureException ex)
        {
            // 校验失败 / 数据损坏由下载器清理；网络中断则保留 .part 分片等待续传。
            return PreparationFailed(ex.Message);
        }
        catch (HttpRequestException ex)
        {
            return PreparationFailed("下载更新失败：" + Shorten(ex.Message));
        }
        catch (Exception ex)
        {
            return PreparationFailed("准备更新失败：" + Shorten(ex.Message));
        }
    }

    /// <summary>
    /// 启动独立的隐藏 PowerShell 更新脚本，由脚本等待当前进程退出后替换程序目录并重启。
    /// 启动成功后调用方应关闭应用；脚本失败时会把旧版本恢复并重新启动。
    /// </summary>
    public async Task<UpdateLaunchResult> LaunchInstallerAsync(PreparedUpdate prepared)
    {
        if (!_canInstallInPlace)
        {
            return LaunchFailed(_installBlockedReason);
        }

        if (prepared is null ||
            !PathsEqual(prepared.InstallRoot, _installRoot) ||
            !File.Exists(prepared.ScriptPath) ||
            !File.Exists(Path.Combine(prepared.StagingDir, _executableName)))
        {
            return LaunchFailed("更新暂存文件不完整，请重新检查并下载更新。");
        }

        try
        {
            var powershell = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.System),
                "WindowsPowerShell",
                "v1.0",
                "powershell.exe");
            if (!File.Exists(powershell))
            {
                powershell = "powershell.exe";
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = powershell,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                WorkingDirectory = Path.GetDirectoryName(prepared.ScriptPath) ?? _updatesRoot,
            };

            foreach (var argument in new[]
                     {
                         "-NoProfile",
                         "-NonInteractive",
                         "-ExecutionPolicy",
                         "Bypass",
                         "-File",
                         prepared.ScriptPath,
                         "-WaitPid",
                         Environment.ProcessId.ToString(CultureInfo.InvariantCulture),
                         "-InstallDir",
                         _installRoot,
                         "-StagingDir",
                         prepared.StagingDir,
                         "-ExeName",
                         _executableName,
                         "-LogFile",
                         prepared.LogFile,
                     })
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return LaunchFailed("无法启动更新程序。");
            }

            // PowerShell 启动 / 参数解析失败会很快退出；留一小段时间捕获这种情况，之后由脚本等待主进程退出。
            await Task.Delay(900).ConfigureAwait(false);
            if (process.HasExited)
            {
                return LaunchFailed($"更新程序提前退出（退出码 {process.ExitCode}），安装未执行。日志：{prepared.LogFile}");
            }

            return new UpdateLaunchResult
            {
                Started = true,
                Message = $"更新程序已启动，本窗口将自动关闭并重启到 v{prepared.Update.Version}。",
            };
        }
        catch (Exception ex)
        {
            return LaunchFailed("启动更新程序失败：" + Shorten(ex.Message));
        }
    }

    /// <summary>解析并校验 latest.json 的版本、tag、资产表等基础结构；不验证平台资产是否存在。</summary>
    public static bool TryParseManifest(string json, out ReleaseManifest? manifest, out string error)
    {
        manifest = null;
        error = string.Empty;

        try
        {
            manifest = JsonSerializer.Deserialize<ReleaseManifest>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            error = "发布清单不是有效 JSON：" + Shorten(ex.Message);
            return false;
        }

        if (manifest is null)
        {
            error = "发布清单为空。";
            return false;
        }

        if (!UpdateVersion.TryParse(manifest.Version, out var version))
        {
            error = "发布清单版本号不合法。";
            return false;
        }

        if (!IsSafeTag(manifest.Tag) ||
            !string.Equals(manifest.Tag, "v" + version, StringComparison.OrdinalIgnoreCase))
        {
            error = "发布清单的版本号与 Git tag 不一致。";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(manifest.ReleaseUrl) &&
            (!Uri.TryCreate(manifest.ReleaseUrl, UriKind.Absolute, out var pageUri) ||
             (pageUri.Scheme != Uri.UriSchemeHttps && pageUri.Scheme != Uri.UriSchemeHttp)))
        {
            error = "发布清单的 Release 页面地址不合法。";
            return false;
        }

        if (manifest.Assets is null || manifest.Assets.Count == 0)
        {
            error = "发布清单没有可用的安装包。";
            return false;
        }

        return true;
    }

    /// <summary>用系统默认浏览器打开发布页（优先当前版本的 Release 页面）。</summary>
    public bool TryOpenReleasesPage(UpdateInfo? update, out string error)
    {
        error = string.Empty;
        var url = update?.Manifest.ReleaseUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            url = _releasesPageUrl;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });
            return true;
        }
        catch (Exception ex)
        {
            error = Shorten(ex.Message);
            return false;
        }
    }

    public void Dispose()
    {
        if (_ownsHttp)
        {
            _http.Dispose();
        }
    }

    private UpdatePreparationResult PreparationFailed(string message) =>
        new() { Success = false, Message = message };

    private UpdateLaunchResult LaunchFailed(string message) =>
        new() { Started = false, Message = message };

    private bool TryCreateUpdateInfo(
        ReleaseManifest manifest,
        UpdateVersion version,
        out UpdateInfo? info,
        out string error)
    {
        info = null;
        error = string.Empty;

        if (!manifest.Assets.TryGetValue(_assetKey, out var asset) || asset is null)
        {
            error = $"最新发布 v{version} 没有提供当前平台（{_assetKey}）的安装包。";
            return false;
        }

        if (!ValidateAsset(asset, _assetSuffix, out var downloadUrl, out error))
        {
            return false;
        }

        info = new UpdateInfo(manifest, asset, ResolveAssetDownloadUrl(downloadUrl), version);
        return true;
    }

    private string ResolveAssetDownloadUrl(string officialUrl) =>
        _assetUrlPrefix.Length == 0 ? officialUrl : _assetUrlPrefix + officialUrl;

    private bool ValidateAsset(ReleaseAsset asset, string expectedSuffix, out string downloadUrl, out string error)
    {
        downloadUrl = string.Empty;
        error = string.Empty;

        if (asset.Size <= 0)
        {
            error = "发布清单的安装包大小不合法。";
            return false;
        }

        if (asset.Size > MaxAssetBytes)
        {
            error = "发布清单的安装包大小超出允许上限。";
            return false;
        }

        if (string.IsNullOrWhiteSpace(asset.Sha256) || !Sha256Pattern.IsMatch(asset.Sha256.Trim()))
        {
            error = "发布清单缺少合法的 SHA-256 校验值。";
            return false;
        }

        if (string.IsNullOrWhiteSpace(asset.File) ||
            !asset.File.EndsWith(expectedSuffix, StringComparison.OrdinalIgnoreCase) ||
            asset.File != Path.GetFileName(asset.File) ||
            asset.File.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            error = "发布清单的安装包文件名不合法。";
            return false;
        }

        if (!Uri.TryCreate(asset.Url?.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            error = "发布清单的安装包下载地址不合法。";
            return false;
        }

        // 第三方镜像可以伪造整份清单（包括自洽的 SHA-256），所以不能让清单把下载器指向任意主机：
        // 资产只允许在 GitHub 官方域名或清单自身来源主机上下载；明文 HTTP 仅允许与（调试用）HTTP 清单同主机。
        var sameAsManifest = string.Equals(uri.Host, _manifestUri.Host, StringComparison.OrdinalIgnoreCase);
        var officialGithub = string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase);
        if (!sameAsManifest && !officialGithub)
        {
            error = "发布清单的安装包下载地址不在受信任的下载域名内。";
            return false;
        }

        var needsHttp = string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);
        var debugFeed = sameAsManifest && string.Equals(_manifestUri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase);
        if (needsHttp && !debugFeed)
        {
            error = "发布清单的安装包下载地址必须使用 HTTPS。";
            return false;
        }

        downloadUrl = uri.AbsoluteUri;
        return true;
    }

    private bool CheckCanInstallInPlace(out string reason)
    {
        reason = string.Empty;

        if (!OperatingSystem.IsWindows())
        {
            reason = "应用内自动更新只支持 Windows 绿色版；其他系统请在 GitHub Releases 手动下载。";
            return false;
        }

        if (!Directory.Exists(_installRoot) || !File.Exists(Path.Combine(_installRoot, _executableName)))
        {
            reason = "当前程序文件不完整，无法自动更新；请从 GitHub Releases 重新下载完整绿色包。";
            return false;
        }

        var driveRoot = Path.GetPathRoot(_installRoot);
        if (!string.IsNullOrEmpty(driveRoot) &&
            string.Equals(driveRoot.TrimEnd('\\', '/'), _installRoot.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
        {
            reason = "不能把磁盘根目录当作程序目录，请解压到独立的绿色版文件夹。";
            return false;
        }

        var normalized = _installRoot.Replace('/', '\\');
        if (normalized.IndexOf("\\bin\\debug\\", StringComparison.OrdinalIgnoreCase) >= 0 ||
            normalized.IndexOf("\\bin\\release\\", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            reason = "开发构建（bin\\Debug 或 bin\\Release）不执行自动替换，请用发布 zip 解压后的绿色目录验证更新。";
            return false;
        }

        if (IsSameOrChild(_updatesRoot, _installRoot) || IsSameOrChild(_installRoot, _updatesRoot))
        {
            reason = "更新缓存目录必须与程序目录分离，不能互相嵌套。";
            return false;
        }

        if (!CanWriteDirectory(_installRoot))
        {
            reason = "程序目录不可写；请把绿色版解压到有写入权限的文件夹，或从 Releases 手动下载更新。";
            return false;
        }

        try
        {
            Directory.CreateDirectory(_updatesRoot);
            if (!CanWriteDirectory(_updatesRoot))
            {
                reason = "更新缓存目录不可写；请检查程序所在文件夹的权限，或从 Releases 手动下载更新。";
                return false;
            }
        }
        catch (Exception ex)
        {
            reason = "无法创建更新缓存目录：" + Shorten(ex.Message);
            return false;
        }

        return true;
    }

    private static bool CanWriteDirectory(string directory)
    {
        var probe = Path.Combine(directory, ".stocklab-write-probe-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            try
            {
                if (File.Exists(probe)) File.Delete(probe);
            }
            catch
            {
                // 忽略探测清理失败
            }

            return false;
        }
    }

    private static void ValidateArchive(string packagePath, string extractDir)
    {
        var root = Path.GetFullPath(extractDir);
        if (!root.EndsWith(Path.DirectorySeparatorChar)) root += Path.DirectorySeparatorChar;

        using var archive = ZipFile.OpenRead(packagePath);
        long total = 0;
        var count = 0;
        foreach (var entry in archive.Entries)
        {
            count++;
            if (count > MaxArchiveEntries)
            {
                throw new UpdateFailureException("安装包内文件数量异常，已拒绝解压。");
            }

            total += entry.Length;
            if (total > MaxExtractedBytes)
            {
                throw new UpdateFailureException("安装包解压后体积异常，已拒绝解压。");
            }

            var destination = Path.GetFullPath(Path.Combine(extractDir, entry.FullName));
            if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                throw new UpdateFailureException("安装包包含越界路径，已拒绝解压。");
            }
        }
    }

    private static string? FindPackageRoot(string extractDir, string executableName, out string error)
    {
        error = string.Empty;
        if (File.Exists(Path.Combine(extractDir, executableName)))
        {
            return extractDir;
        }

        var matches = Directory.EnumerateDirectories(extractDir)
            .Where(directory => File.Exists(Path.Combine(directory, executableName)))
            .ToArray();
        if (matches.Length == 1)
        {
            return matches[0];
        }

        error = matches.Length == 0
            ? $"安装包内没有找到 {executableName}，无法更新。"
            : "安装包内有多个候选程序目录，无法确定要安装的版本。";
        return null;
    }

    private static async Task<string?> ReadLimitedStringAsync(HttpContent content, int maxBytes, CancellationToken token)
    {
        await using var stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        while (true)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(), token).ConfigureAwait(false);
            if (read <= 0) break;
            if (memory.Length + read > maxBytes) return null;
            memory.Write(buffer, 0, read);
        }

        return Encoding.UTF8.GetString(memory.GetBuffer(), 0, (int)memory.Length);
    }

    private static string LoadUpdateScript()
    {
        using var stream = typeof(GitHubReleasesUpdater).Assembly.GetManifestResourceStream("StockLab.Core.Updates.apply-update.ps1")
            ?? throw new InvalidOperationException("缺少内嵌的 apply-update.ps1 资源。");
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    private static string DescribeManifestHttpFailure(HttpStatusCode statusCode)
    {
        if (statusCode == HttpStatusCode.NotFound)
        {
            return "没有找到发布清单（HTTP 404）：请确认仓库已设为 Public，并且已发布带 latest.json 的 Release。";
        }

        if (statusCode == HttpStatusCode.Forbidden)
        {
            return "GitHub 拒绝读取发布清单（HTTP 403），请稍后重试。";
        }

        return $"无法读取 GitHub 发布清单（HTTP {(int)statusCode}）。";
    }

    private static string DescribeAssetHttpFailure(HttpStatusCode statusCode)
    {
        if (statusCode == HttpStatusCode.NotFound)
        {
            return "安装包下载失败（HTTP 404）：Release 资产可能尚未上传完整，请稍后重试或从 Releases 手动下载。";
        }

        return $"安装包下载失败（HTTP {(int)statusCode}）。";
    }

    private static bool IsSafeTag(string? tag) => !string.IsNullOrEmpty(tag) && TagPattern.IsMatch(tag);

    private static string CurrentAssetKey()
    {
        var os = OperatingSystem.IsWindows() ? "win"
            : OperatingSystem.IsMacOS() ? "osx"
            : OperatingSystem.IsLinux() ? "linux" : "unknown";
        var arch = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X64 => "x64",
            Architecture.Arm64 => "arm64",
            Architecture.X86 => "x86",
            Architecture.Arm => "arm",
            _ => "unknown",
        };
        return os + "-" + arch;
    }

    private static string NormalizeDirectory(string path)
    {
        var full = Path.GetFullPath(path);
        if (full.Length > 3)
        {
            full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        return full;
    }

    private static bool PathsEqual(string left, string right) =>
        string.Equals(NormalizeDirectory(left), NormalizeDirectory(right), StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrChild(string candidate, string parent)
    {
        if (string.Equals(candidate, parent, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string Shorten(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "未知错误";
        var singleLine = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return singleLine.Length <= 180 ? singleLine : singleLine[..180] + "…";
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // 清理失败不影响更新
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch
        {
            // 失败残留由下次同 tag 下载前清理
        }
    }

    private sealed class UpdateFailureException : Exception
    {
        public UpdateFailureException(string message) : base(message)
        {
        }
    }

    /// <summary>断点下载状态（与 .partN 分片同目录存放）。</summary>
    private sealed class DownloadState
    {
        public string Sha256 { get; set; } = string.Empty;

        public long TotalSize { get; set; }

        public int ChunkCount { get; set; }
    }

    private sealed class DownloadProgressState
    {
        public long Downloaded;

        public long Total;

        public long LastReportAt;
    }

    /// <summary>服务器对 Range 请求返回 200（忽略分段）：退回单流下载。</summary>
    private sealed class RangeNotSupportedException : Exception
    {
    }
}
