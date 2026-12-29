using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StockLab.Core.Updates;
using Xunit;

namespace StockLab.Tests;

/// <summary>GitHub Releases 更新器单测：版本比较、清单校验、下载 / 哈希 / 解压与安全拒绝。</summary>
public class UpdateTests
{
    private const string ExeName = "StockLab.Test.exe";

    private const string ManifestUrl = "https://updates.test/latest.json";

    private const string AssetUrl = "https://updates.test/download/v1.0.1/StockLab-1.0.1-win-x64.zip";

    [Fact]
    public void UpdateVersion_ShouldParseThreePartVersionsAndCompare()
    {
        Assert.True(UpdateVersion.TryParse("v1.2.3", out var version));
        Assert.Equal(new UpdateVersion(1, 2, 3), version);
        Assert.Equal("1.2.3", version.ToString());
        Assert.True(UpdateVersion.TryParse("0.0.0", out _));

        Assert.False(UpdateVersion.TryParse(null, out _));
        Assert.False(UpdateVersion.TryParse("", out _));
        Assert.False(UpdateVersion.TryParse("1.0", out _));
        Assert.False(UpdateVersion.TryParse("1.0.0.0", out _));
        Assert.False(UpdateVersion.TryParse("1.0.0-beta", out _));
        Assert.False(UpdateVersion.TryParse("1.0.0+meta", out _));
        Assert.False(UpdateVersion.TryParse("1.-1.0", out _));
        Assert.False(UpdateVersion.TryParse("a.b.c", out _));

        Assert.True(new UpdateVersion(1, 2, 3) > new UpdateVersion(1, 2, 2));
        Assert.True(new UpdateVersion(1, 3, 0) > new UpdateVersion(1, 2, 99));
        Assert.True(new UpdateVersion(2, 0, 0) > new UpdateVersion(1, 99, 99));
        Assert.False(new UpdateVersion(1, 2, 3) < new UpdateVersion(1, 2, 3));
    }

    [Fact]
    public void Manifest_ShouldRejectMismatchedTagAndBadJson()
    {
        var badTag = "{\"version\":\"1.0.1\",\"tag\":\"v9.9.9\",\"assets\":{}}";
        Assert.False(GitHubReleasesUpdater.TryParseManifest(badTag, out _, out var error));
        Assert.Contains("tag", error);

        Assert.False(GitHubReleasesUpdater.TryParseManifest("{ not json", out _, out _));
        Assert.False(GitHubReleasesUpdater.TryParseManifest("{}", out _, out _));
    }

    [Fact]
    public async Task Check_WhenNewerRelease_ShouldReturnPlatformAsset()
    {
        using var temp = new TempDirectory();
        var (zip, hash) = CreatePackage();
        var handler = new FakeHandler();
        handler.AddJson(ManifestUrl, ManifestJson("1.0.1", AssetUrl, zip.Length, hash));

        using var updater = CreateUpdater(temp, handler);
        var result = await updater.CheckForUpdatesAsync();

        Assert.True(result.Success, result.Message);
        Assert.True(result.IsUpdateAvailable);
        Assert.Equal("1.0.1", result.Update!.Version.ToString());
        Assert.Equal(AssetUrl, result.Update.DownloadUrl);
        Assert.Contains(ManifestUrl, handler.Requests);
    }

    [Fact]
    public async Task Check_WhenSameOrOlderRelease_ShouldReportUpToDate()
    {
        using var temp = new TempDirectory();
        var (zip, hash) = CreatePackage();

        foreach (var released in new[] { "1.0.0", "0.9.9" })
        {
            var handler = new FakeHandler();
            handler.AddJson(ManifestUrl, ManifestJson(released, AssetUrl, zip.Length, hash));
            using var updater = CreateUpdater(temp, handler);
            var result = await updater.CheckForUpdatesAsync();
            Assert.True(result.Success, result.Message);
            Assert.False(result.IsUpdateAvailable);
            Assert.Null(result.Update);
        }
    }

    [Fact]
    public async Task Check_When404_ShouldExplainNotPublicOrNotPublished()
    {
        using var temp = new TempDirectory();
        var handler = new FakeHandler();
        using var updater = CreateUpdater(temp, handler);

        var result = await updater.CheckForUpdatesAsync();

        Assert.False(result.Success);
        Assert.Contains("404", result.Message);
        Assert.Contains("Public", result.Message);
    }

    [Fact]
    public async Task Check_WhenNoAssetForThisPlatform_ShouldFailGracefully()
    {
        using var temp = new TempDirectory();
        var handler = new FakeHandler();
        var json = "{\"version\":\"1.0.1\",\"tag\":\"v1.0.1\",\"assets\":{\"nonexistent-rid\":{\"file\":\"a.zip\",\"size\":10,\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\",\"url\":\"https://updates.test/a.zip\"}}}";
        handler.AddJson(ManifestUrl, json);
        using var updater = CreateUpdater(temp, handler);

        var result = await updater.CheckForUpdatesAsync();

        Assert.False(result.Success);
        Assert.Contains("当前平台", result.Message);
    }

    [Fact]
    public async Task DownloadAndPrepare_ShouldVerifyHashExtractAndEmbedScript()
    {
        using var temp = new TempDirectory();
        var (zip, hash) = CreatePackage();
        var handler = new FakeHandler();
        handler.AddJson(ManifestUrl, ManifestJson("1.0.1", AssetUrl, zip.Length, hash));
        handler.AddBytes(AssetUrl, zip);
        using var updater = CreateUpdater(temp, handler);
        var check = await updater.CheckForUpdatesAsync();
        Assert.True(check.Success, check.Message);

        var progress = new CollectingProgress();
        var prepared = await updater.DownloadAndPrepareUpdateAsync(check.Update!, progress);

        Assert.True(prepared.Success, prepared.Message);
        var update = Assert.IsType<PreparedUpdate>(prepared.Prepared);
        Assert.True(File.Exists(Path.Combine(update.StagingDir, ExeName)));
        Assert.True(File.Exists(update.ScriptPath));
        Assert.Contains("param(", File.ReadAllText(update.ScriptPath));
        Assert.Contains("WaitPid", File.ReadAllText(update.ScriptPath));
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(update.ScriptPath)!, "package.zip")));
        Assert.Contains(progress.Items, p => p.Stage == UpdateProgressStage.Downloading);
        Assert.Contains(progress.Items, p => p.Stage == UpdateProgressStage.Verifying);
        Assert.Contains(progress.Items, p => p.Stage == UpdateProgressStage.Extracting);
        Assert.Equal(UpdateProgressStage.Ready, progress.Items[^1].Stage);
        Assert.Equal(zip.Length, progress.Items[^1].BytesReceived);
    }

    [Fact]
    public async Task DownloadAndPrepare_WhenHashMismatch_ShouldFailAndCleanUp()
    {
        using var temp = new TempDirectory();
        var (zip, hash) = CreatePackage();
        var wrongHash = new string('0', 64);
        Assert.NotEqual(hash, wrongHash);
        var handler = new FakeHandler();
        handler.AddJson(ManifestUrl, ManifestJson("1.0.1", AssetUrl, zip.Length, wrongHash));
        handler.AddBytes(AssetUrl, zip);
        using var updater = CreateUpdater(temp, handler);
        var check = await updater.CheckForUpdatesAsync();
        Assert.True(check.Success, check.Message);

        var prepared = await updater.DownloadAndPrepareUpdateAsync(check.Update!);

        Assert.False(prepared.Success);
        Assert.Null(prepared.Prepared);
        Assert.Contains("SHA-256", prepared.Message);
        Assert.False(Directory.Exists(Path.Combine(updater.UpdatesRoot, "v1.0.1")));
    }

    [Fact]
    public async Task DownloadAndPrepare_WhenArchiveEscapesRoot_ShouldRefuseExtraction()
    {
        using var temp = new TempDirectory();
        byte[] zip;
        using (var memory = new MemoryStream())
        {
            using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
            {
                var evil = archive.CreateEntry("../outside.txt");
                using (var writer = new StreamWriter(evil.Open(), Encoding.UTF8))
                {
                    writer.Write("should not exist");
                }

                var exe = archive.CreateEntry("StockLab/" + ExeName);
                using (var writer = new StreamWriter(exe.Open(), Encoding.UTF8))
                {
                    writer.Write("exe");
                }
            }

            zip = memory.ToArray();
        }

        var hash = Convert.ToHexString(SHA256.HashData(zip)).ToLowerInvariant();
        var handler = new FakeHandler();
        handler.AddJson(ManifestUrl, ManifestJson("1.0.1", AssetUrl, zip.Length, hash));
        handler.AddBytes(AssetUrl, zip);
        using var updater = CreateUpdater(temp, handler);
        var check = await updater.CheckForUpdatesAsync();
        Assert.True(check.Success, check.Message);

        var prepared = await updater.DownloadAndPrepareUpdateAsync(check.Update!);

        Assert.False(prepared.Success);
        Assert.Contains("越界", prepared.Message);
        Assert.False(File.Exists(Path.Combine(updater.UpdatesRoot, "outside.txt")));
    }

    [Fact]
    public async Task AndroidAsset_ShouldCheckAndDownloadApkWithoutZipExtraction()
    {
        using var temp = new TempDirectory();
        var apk = Encoding.UTF8.GetBytes("fake-android-apk-payload-for-updater-test");
        var hash = Convert.ToHexString(SHA256.HashData(apk)).ToLowerInvariant();
        const string apkUrl = "https://updates.test/download/v1.0.1/StockLab-1.0.1-android.apk";
        var handler = new FakeHandler();
        handler.AddJson(ManifestUrl, ManifestJson("1.0.1", apkUrl, apk.Length, hash, "android"));
        handler.AddBytes(apkUrl, apk);

        var install = Path.Combine(temp.FullPath, "android-cache");
        Directory.CreateDirectory(install);
        using var updater = new GitHubReleasesUpdater(
            new UpdateVersion(1, 0, 0),
            install,
            Path.Combine(install, "work"),
            "StockLab-Android.apk",
            manifestUri: new Uri(ManifestUrl),
            httpClient: new HttpClient(handler),
            assetKey: "android");

        var check = await updater.CheckForUpdatesAsync();
        Assert.True(check.Success, check.Message);
        Assert.True(check.IsUpdateAvailable);
        Assert.EndsWith(".apk", check.Update!.Asset.File, StringComparison.OrdinalIgnoreCase);

        var destination = Path.Combine(install, "updates", check.Update.Asset.File);
        var progress = new CollectingProgress();
        var prepared = await updater.DownloadUpdateFileAsync(check.Update, destination, progress);

        Assert.True(prepared.Success, prepared.Message);
        Assert.NotNull(prepared.Prepared);
        Assert.Equal(destination, prepared.Prepared!.PackagePath);
        Assert.Equal(apk, await File.ReadAllBytesAsync(destination));
        Assert.Contains(progress.Items, p => p.Stage == UpdateProgressStage.Downloading);
        Assert.Contains(progress.Items, p => p.Stage == UpdateProgressStage.Verifying);
        Assert.Equal(UpdateProgressStage.Ready, progress.Items[^1].Stage);
        Assert.DoesNotContain(progress.Items, p => p.Stage == UpdateProgressStage.Extracting);
    }

    [Fact]
    public async Task AndroidAsset_WithProxyPrefix_ShouldUseMirroredManifestAndAssetUrl()
    {
        using var temp = new TempDirectory();
        var apk = Encoding.UTF8.GetBytes("mirrored-android-apk");
        var hash = Convert.ToHexString(SHA256.HashData(apk)).ToLowerInvariant();
        const string prefix = "https://mirror.test/";
        var mirrorManifest = prefix + ManifestUrl;
        // 镜像清单中的资产地址仍必须指向 GitHub 官方域名；镜像只负责传输，不能把下载器指向任意主机。
        const string officialAssetUrl = "https://github.com/Zjl-shanxi/StockLab/releases/download/v1.0.1/StockLab-1.0.1-android.apk";
        var mirrorAsset = prefix + officialAssetUrl;
        var handler = new FakeHandler();
        handler.AddJson(mirrorManifest, ManifestJson("1.0.1", officialAssetUrl, apk.Length, hash, "android"));
        handler.AddBytes(mirrorAsset, apk);
        var install = Path.Combine(temp.FullPath, "android-cache");
        Directory.CreateDirectory(install);
        using var updater = new GitHubReleasesUpdater(
            new UpdateVersion(1, 0, 0),
            install,
            Path.Combine(install, "work"),
            "StockLab-Android.apk",
            manifestUri: new Uri(mirrorManifest),
            httpClient: new HttpClient(handler),
            assetKey: "android",
            assetUrlPrefix: prefix);

        var check = await updater.CheckForUpdatesAsync();
        Assert.True(check.Success, check.Message);
        Assert.Equal(mirrorAsset, check.Update!.DownloadUrl);

        var destination = Path.Combine(install, "updates", check.Update.Asset.File);
        var prepared = await updater.DownloadUpdateFileAsync(check.Update, destination);

        Assert.True(prepared.Success, prepared.Message);
        Assert.Contains(mirrorManifest, handler.Requests);
        Assert.Contains(mirrorAsset, handler.Requests);
        Assert.False(handler.Requests.Contains(officialAssetUrl));
    }

    [Fact]
    public async Task Check_WhenAssetHostIsNotTrusted_ShouldReject()
    {
        using var temp = new TempDirectory();
        var (zip, hash) = CreatePackage();
        var handler = new FakeHandler();
        handler.AddJson(ManifestUrl, ManifestJson("1.0.1", "https://evil.test/StockLab-1.0.1-win-x64.zip", zip.Length, hash));
        using var updater = CreateUpdater(temp, handler);

        var check = await updater.CheckForUpdatesAsync();

        Assert.False(check.Success);
        Assert.Contains("域名", check.Message);
        Assert.Empty(handler.Requests.Where(u => u.Contains("evil.test")));
    }

    [Fact]
    public async Task Check_WhenAssetUrlIsPlainHttp_ShouldReject()
    {
        using var temp = new TempDirectory();
        var (zip, hash) = CreatePackage();
        var handler = new FakeHandler();
        handler.AddJson(ManifestUrl, ManifestJson("1.0.1", "http://updates.test/StockLab-1.0.1-win-x64.zip", zip.Length, hash));
        using var updater = CreateUpdater(temp, handler);

        var check = await updater.CheckForUpdatesAsync();

        Assert.False(check.Success);
        Assert.Contains("HTTPS", check.Message);
    }

    [Fact]
    public async Task Check_WhenAssetSizeExceedsLimit_ShouldReject()
    {
        using var temp = new TempDirectory();
        var (zip, hash) = CreatePackage();
        var handler = new FakeHandler();
        handler.AddJson(ManifestUrl, ManifestJson("1.0.1", AssetUrl, 600L * 1024 * 1024, hash));
        using var updater = CreateUpdater(temp, handler);

        var check = await updater.CheckForUpdatesAsync();

        Assert.False(check.Success);
        Assert.Contains("上限", check.Message);
    }

    [Fact]
    public void CanInstall_WhenRunningFromBinDebug_ShouldBeFalseWithReason()
    {
        using var temp = new TempDirectory();
        var install = Path.Combine(temp.FullPath, "bin", "Debug", "net10.0");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, ExeName), "exe");
        using var updater = new GitHubReleasesUpdater(
            new UpdateVersion(1, 0, 0), install, Path.Combine(temp.FullPath, ".updates"), ExeName);

        Assert.False(updater.CanInstallInPlace);
        Assert.Contains("开发构建", updater.InstallBlockedReason);
    }

    [Fact]
    public void CanInstall_WhenPortableFolderAndTempCache_ShouldBeTrue()
    {
        using var temp = new TempDirectory();
        var (install, _) = CreateInstall(temp);
        using var updater = new GitHubReleasesUpdater(
            new UpdateVersion(1, 0, 0), install, Path.Combine(temp.FullPath, ".updates"), ExeName);

        Assert.True(updater.CanInstallInPlace, updater.InstallBlockedReason);
        Assert.True(updater.CanInstallUpdate);
        Assert.EndsWith("/StockLab/releases", updater.ReleasesPageUrl, StringComparison.Ordinal);
    }

    private static GitHubReleasesUpdater CreateUpdater(TempDirectory temp, FakeHandler handler)
    {
        var (install, root) = CreateInstall(temp);
        var http = new HttpClient(handler);
        return new GitHubReleasesUpdater(
            new UpdateVersion(1, 0, 0),
            install,
            root,
            ExeName,
            manifestUri: new Uri(ManifestUrl),
            httpClient: http);
    }

    private static (string InstallRoot, string UpdatesRoot) CreateInstall(TempDirectory temp)
    {
        var install = Path.Combine(temp.FullPath, "install");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, ExeName), "old-version");
        return (install, Path.Combine(temp.FullPath, ".updates"));
    }

    private static (byte[] Zip, string Sha256) CreatePackage()
    {
        using var memory = new MemoryStream();
        using (var archive = new ZipArchive(memory, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry("StockLab/" + ExeName, CompressionLevel.NoCompression);
            using var stream = entry.Open();
            var payload = Encoding.UTF8.GetBytes("new-version-payload");
            stream.Write(payload, 0, payload.Length);
        }

        var bytes = memory.ToArray();
        return (bytes, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }

    private static string ManifestJson(string version, string assetUrl, long size, string hash, string assetKey = "win-x64")
    {
        var tag = "v" + version;
        var file = Path.GetFileName(new Uri(assetUrl).LocalPath);
        return JsonSerializer.Serialize(new
        {
            version,
            tag,
            releaseUrl = "https://updates.test/releases/" + tag,
            publishedAt = "2026-12-28T00:00:00Z",
            assets = new Dictionary<string, object>
            {
                [assetKey] = new { file, size, sha256 = hash, url = assetUrl },
            },
        });
    }

    private sealed class CollectingProgress : IProgress<UpdateProgress>
    {
        public List<UpdateProgress> Items { get; } = new();

        public void Report(UpdateProgress value) => Items.Add(value);
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, Func<HttpResponseMessage>> _responses = new(StringComparer.OrdinalIgnoreCase);

        public List<string> Requests { get; } = new();

        public void AddJson(string url, string json) =>
            _responses[url] = () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json"),
            };

        public void AddBytes(string url, byte[] bytes) =>
            _responses[url] = () => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(bytes),
            };

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var url = request.RequestUri!.AbsoluteUri;
            Requests.Add(url);
            if (_responses.TryGetValue(url, out var response))
            {
                return Task.FromResult(response());
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            FullPath = Path.Combine(Path.GetTempPath(), "stocklab-update-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(FullPath);
        }

        public string FullPath { get; }

        public void Dispose()
        {
            try
            {
                Directory.Delete(FullPath, recursive: true);
            }
            catch
            {
                // 测试临时目录清理失败不影响断言结果
            }
        }
    }
}
