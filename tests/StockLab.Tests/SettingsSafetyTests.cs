// ********************************************
//  ClassName：       SettingsSafetyTests.cs
//  CreateTime：      2026-12-01  03:16
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  03:20
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Models;
using StockLab.Core.Storage;
using Xunit;

namespace StockLab.Tests;

/// <summary>
/// 配置存储测试：固定落在「程序目录\Settings」、原子写入、备份与损坏回退。
/// 这些用例防止再次出现「重新编译后持仓变回默认」的问题。
/// </summary>
public class SettingsSafetyTests
{
    /// <summary>主配置目录不能在 bin 下（否则清理 bin 就丢配置），并同步一份镜像到调试目录。</summary>
    [Fact]
    public void Resolve_ShouldAvoidBinAndUseDebugAsMirror()
    {
        var baseDirectory = NewDirectory();
        try
        {
            Directory.CreateDirectory(baseDirectory);

            var location = SettingsLocator.Resolve(baseDirectory);

            Assert.True(location.IsPersistent);
            Assert.NotNull(location.Directory);
            Assert.DoesNotContain(
                Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar,
                location.Directory!,
                StringComparison.OrdinalIgnoreCase);
            Assert.Equal(Path.Combine(baseDirectory, "Settings"), location.MirrorDirectory);
        }
        finally
        {
            TryDelete(baseDirectory);
        }
    }

    /// <summary>保存时主文件与镜像都要写；主文件被删后应从镜像恢复。</summary>
    [Fact]
    public void Save_ShouldWriteMirrorAndRestoreWhenPrimaryDeleted()
    {
        var root = NewDirectory();
        try
        {
            var primary = Path.Combine(root, "primary");
            var mirror = Path.Combine(root, "mirror");
            var store = new SettingsStore(primary, mirror);

            Assert.True(store.Save(WithHolding("sh600839", 5.5, 1000)), store.LastError);
            Assert.True(File.Exists(Path.Combine(primary, "settings.json")));
            Assert.True(File.Exists(Path.Combine(mirror, "settings.json")));

            // 模拟清理 bin：删掉主文件
            File.Delete(Path.Combine(primary, "settings.json"));

            var reloaded = new SettingsStore(primary, mirror);
            var settings = reloaded.Load();

            Assert.Single(settings.Portfolio.Holdings);
            Assert.Equal("sh600839", settings.Portfolio.Holdings[0].Symbol);
            Assert.True(File.Exists(Path.Combine(primary, "settings.json")));
        }
        finally
        {
            TryDelete(root);
        }
    }

    /// <summary>保存后应能原样读回持仓（这是「编译后持仓消失」的直接回归点）。</summary>
    [Fact]
    public void SaveAndLoad_ShouldKeepHoldings()
    {
        var directory = NewDirectory();
        try
        {
            var store = new SettingsStore(directory);
            Assert.True(store.Save(WithHolding("sh600839", 5.5, 1000)), store.LastError);

            var reloaded = new SettingsStore(directory).Load();

            Assert.Single(reloaded.Portfolio.Holdings);
            Assert.Equal("sh600839", reloaded.Portfolio.Holdings[0].Symbol);
            Assert.Equal(5.5d, reloaded.Portfolio.Holdings[0].Cost);
            Assert.Equal(1000d, reloaded.Portfolio.Holdings[0].Shares);
        }
        finally
        {
            TryDelete(directory);
        }
    }

    /// <summary>第二次保存时，应把上一版留成 settings.json.bak。</summary>
    [Fact]
    public void Save_ShouldKeepPreviousVersionAsBackup()
    {
        var directory = NewDirectory();
        try
        {
            var store = new SettingsStore(directory);

            Assert.True(store.Save(WithHolding("sh600839", 5.5, 1000)), store.LastError);
            Assert.True(store.Save(WithHolding("sh600127", 8.8, 200)), store.LastError);

            var backup = Path.Combine(directory, "settings.json.bak");
            Assert.True(File.Exists(backup));

            var restored = new SettingsStore(directory).Load();
            Assert.Equal("sh600127", restored.Portfolio.Holdings[0].Symbol);
        }
        finally
        {
            TryDelete(directory);
        }
    }

    /// <summary>主文件损坏时，应自动从 .bak 恢复并标记来源。</summary>
    [Fact]
    public void Load_WhenMainCorrupted_ShouldFallbackToBackup()
    {
        var directory = NewDirectory();
        try
        {
            var store = new SettingsStore(directory);
            Assert.True(store.Save(WithHolding("sh600839", 5.5, 1000)), store.LastError);
            Assert.True(store.Save(WithHolding("sh600127", 8.8, 200)), store.LastError);

            File.WriteAllText(Path.Combine(directory, "settings.json"), "{ broken json");

            var reloaded = new SettingsStore(directory);
            var settings = reloaded.Load();

            Assert.True(reloaded.LoadedFromBackup);
            Assert.Contains(settings.Portfolio.Holdings, h => h.Symbol == "sh600839");
        }
        finally
        {
            TryDelete(directory);
        }
    }

    /// <summary>主文件与备份都损坏时，应保留损坏副本并以默认值启动。</summary>
    [Fact]
    public void Load_WhenAllCorrupted_ShouldPreserveCorruptCopy()
    {
        var directory = NewDirectory();
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "settings.json"), "not json");
            File.WriteAllText(Path.Combine(directory, "settings.json.bak"), "also not json");

            var store = new SettingsStore(directory);
            var settings = store.Load();

            Assert.NotNull(settings.Portfolio);
            Assert.Contains(
                Directory.GetFiles(directory),
                f => f.Contains(".corrupt-", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            TryDelete(directory);
        }
    }

    /// <summary>旧版直接把 settings.json 放在程序目录根下时，应能迁移到 Settings 里。</summary>
    [Fact]
    public void Load_ShouldMigrateLegacyRootFile()
    {
        var baseDirectory = NewDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(baseDirectory, "Settings"));

            // 把配置写到程序目录根下（旧行为），再用 Settings 目录打开
            var legacyStore = new SettingsStore(baseDirectory);
            Assert.True(legacyStore.Save(WithHolding("sh600839", 5.5, 1000)), legacyStore.LastError);

            var store = new SettingsStore(Path.Combine(baseDirectory, "Settings"));
            var settings = store.Load();

            Assert.Single(settings.Portfolio.Holdings);
            Assert.True(File.Exists(Path.Combine(baseDirectory, "Settings", "settings.json")));
        }
        finally
        {
            TryDelete(baseDirectory);
        }
    }

    private static AppSettings WithHolding(string symbol, double cost, double shares)
    {
        var settings = new AppSettings();
        settings.Portfolio.Holdings.Add(new HoldingEntry { Symbol = symbol, Cost = cost, Shares = shares });
        return settings;
    }

    private static string NewDirectory() =>
        Path.Combine(AppContext.BaseDirectory, "settings-test-" + Guid.NewGuid().ToString("N"));

    private static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception)
        {
            // 清理失败不影响结论
        }
    }
}
