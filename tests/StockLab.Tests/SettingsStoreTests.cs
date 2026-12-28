// ********************************************
//  ClassName：       SettingsStoreTests.cs
//  CreateTime：      2026-11-30  21:20
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  21:24
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Models;
using StockLab.Core.Storage;
using Xunit;

namespace StockLab.Tests;

/// <summary>配置持久化测试：自选股与参数的写入、读回与容错。</summary>
public class SettingsStoreTests
{
    /// <summary>保存后应能原样读回自选股与参数。</summary>
    [Fact]
    public void SaveAndLoad_ShouldRoundTrip()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new SettingsStore(directory);
            Assert.True(store.IsPersistent);

            var settings = new AppSettings
            {
                ProviderId = "ths",
                Parameters = new BacktestRequest
                {
                    Symbol = "sh600519",
                    MaPeriod = 30,
                    BuyDeviation = -5,
                    SellDeviation = 6,
                    Start = new DateTime(2023, 1, 3),
                    End = new DateTime(2024, 12, 31),
                },
            };
            settings.Watchlist.Add(new WatchlistEntry { Symbol = "sh510500", Name = "中证500ETF", Selected = true });
            settings.Watchlist.Add(new WatchlistEntry { Symbol = "sz000001", Name = "平安银行", Selected = false });

            Assert.True(store.Save(settings), store.LastError);

            var loaded = store.Load();

            Assert.Equal("ths", loaded.ProviderId);
            Assert.Equal(2, loaded.Watchlist.Count);
            Assert.Equal("sh510500", loaded.Watchlist[0].Symbol);
            Assert.False(loaded.Watchlist[1].Selected);
            Assert.Equal(30, loaded.Parameters!.MaPeriod);
            Assert.Equal(-5d, loaded.Parameters.BuyDeviation);
        }
        finally
        {
            TryDelete(directory);
        }
    }

    /// <summary>文件不存在时应返回空配置，并在首次运行时落盘。</summary>
    [Fact]
    public void Load_WhenMissing_ShouldReturnEmptyDefaults()
    {
        var directory = CreateTempDirectory();
        try
        {
            var store = new SettingsStore(directory);

            var settings = store.Load();

            Assert.Empty(settings.Portfolio.Holdings);
            Assert.True(File.Exists(Path.Combine(directory, "settings.json")));
        }
        finally
        {
            TryDelete(directory);
        }
    }

    /// <summary>配置文件损坏时应静默回退默认值。</summary>
    [Fact]
    public void Load_WhenCorrupted_ShouldFallbackToDefaults()
    {
        var directory = CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, "settings.json"), "{ this is not json");
            var store = new SettingsStore(directory);

            var settings = store.Load();

            Assert.NotNull(settings.Portfolio);
            Assert.Empty(settings.Portfolio.Holdings);
        }
        finally
        {
            TryDelete(directory);
        }
    }

    /// <summary>默认配置应为空：不预置示例持仓，也不种示例自选股。</summary>
    [Fact]
    public void CreateDefault_ShouldBeEmpty()
    {
        var settings = AppSettings.CreateDefault();

        Assert.Empty(settings.Portfolio.Holdings);
        Assert.Empty(settings.Watchlist);
    }

    /// <summary>没有可用目录时应标记为非持久化，且读写不抛异常。</summary>
    [Fact]
    public void Store_WithoutDirectory_ShouldBeNonPersistent()
    {
        var store = new SettingsStore(null);

        Assert.False(store.IsPersistent);
        Assert.False(store.Save(new AppSettings()));
        Assert.NotNull(store.Load());
    }

    [Fact]
    public void ShowHelpHints_ShouldDefaultTrue_AndRoundTrip()
    {
        Assert.True(new AppSettings().ShowHelpHints);

        var directory = CreateTempDirectory();
        try
        {
            var store = new SettingsStore(directory);
            var settings = new AppSettings { ShowHelpHints = false };
            Assert.True(store.Save(settings), store.LastError);
            Assert.False(store.Load().ShowHelpHints);

            // 旧版配置没有这个字段：保持默认打开，不能因为反序列化成 false
            File.WriteAllText(store.FilePath!, "{\"Version\":1}");
            Assert.True(store.Load().ShowHelpHints);
        }
        finally
        {
            TryDelete(directory);
        }
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "test-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void TryDelete(string directory)
    {
        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception)
        {
            // 清理失败不影响测试结论
        }
    }
}
