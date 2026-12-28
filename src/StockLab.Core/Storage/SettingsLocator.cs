// ********************************************
//  ClassName：       SettingsLocator.cs
//  CreateTime：      2026-11-30  23:56
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  05:10
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Storage;

/// <summary>配置目录解析结果。</summary>
public sealed class SettingsLocation
{
    /// <summary>主配置目录（不会被编译清理的位置）。</summary>
    public string? Directory { get; init; }

    /// <summary>镜像目录（调试时就是 bin\Debug\net8.0\Settings，方便本地查看）。</summary>
    public string? MirrorDirectory { get; init; }

    /// <summary>解析说明。</summary>
    public string? Note { get; init; }

    public bool IsPersistent => !string.IsNullOrEmpty(Directory);

    /// <summary>主配置文件完整路径。</summary>
    public string? FilePath => Directory is null ? null : Path.Combine(Directory, "settings.json");
}

/// <summary>
/// 配置目录定位。
/// <para>
/// 主目录放在**解决方案根目录**下的 <c>Settings</c>（例如 <c>D:\VS\Avalonia\StockLab\Settings</c>），
/// 它不在 <c>bin</c> 里，所以 <c>dotnet build</c> / <c>Rebuild</c> / VS 清理都不会动它；
/// 同时每次保存会往 <c>bin\Debug\net8.0\Settings</c> 同步一份镜像，方便在调试目录里直接看到。
/// 发布后没有 .sln 时，主目录退化为 exe 同级的 <c>Settings</c>。
/// </para>
/// </summary>
public static class SettingsLocator
{
    private const string FolderName = "Settings";

    private const string FileName = "settings.json";

    /// <summary>解析配置目录。</summary>
    /// <param name="baseDirectory">程序目录（测试用）；为空时取 <see cref="AppContext.BaseDirectory"/>。</param>
    public static SettingsLocation Resolve(string? baseDirectory = null)
    {
        string basePath;
        try
        {
            basePath = string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory;
        }
        catch (Exception)
        {
            return new SettingsLocation { Directory = null, Note = "无法确定程序目录，配置仅在本次运行内生效" };
        }

        // 移动端/浏览器：程序目录不可写，退到系统给应用的私有目录（Android 上是 /data/user/0/<pkg>/files）
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || OperatingSystem.IsBrowser())
        {
            var personal = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            if (!string.IsNullOrWhiteSpace(personal))
            {
                var mobileFolder = Path.Combine(personal, FolderName);
                if (CanWrite(mobileFolder))
                {
                    return new SettingsLocation
                    {
                        Directory = mobileFolder,
                        MirrorDirectory = null,
                        Note = "移动端配置目录：" + mobileFolder,
                    };
                }
            }
        }

        var debugFolder = Path.Combine(basePath, FolderName);
        var durableFolder = TryFindProjectRootFolder(basePath) ?? debugFolder;

        if (!CanWrite(durableFolder))
        {
            // 项目根不可写时退回调试目录（并在界面提示）
            return CanWrite(debugFolder)
                ? new SettingsLocation
                {
                    Directory = debugFolder,
                    MirrorDirectory = null,
                    Note = "项目目录不可写，配置暂存于程序目录（清理 bin 会丢失，建议检查权限）",
                }
                : new SettingsLocation
                {
                    Directory = null,
                    Note = $"配置目录不可写（{debugFolder}），配置仅在本次运行内生效",
                };
        }

        var mirror = string.Equals(durableFolder, debugFolder, StringComparison.OrdinalIgnoreCase)
            ? null
            : (CanWrite(debugFolder) ? debugFolder : null);

        return new SettingsLocation
        {
            Directory = durableFolder,
            MirrorDirectory = mirror,
            Note = mirror is null ? null : "配置同时同步到调试目录 Settings",
        };
    }

    /// <summary>旧版位置：程序目录根下的 settings.json。</summary>
    public static string? LegacyFilePath(string? baseDirectory = null)
    {
        try
        {
            var basePath = string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory;
            var path = Path.Combine(basePath, FileName);
            return File.Exists(path) ? path : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 从程序目录向上找到包含 .sln 的项目根，用其下的 Settings 作为主目录；
    /// 找不到（例如已发布）则返回 null。
    /// </summary>
    private static string? TryFindProjectRootFolder(string baseDirectory)
    {
        try
        {
            var directory = new DirectoryInfo(baseDirectory);
            for (var depth = 0; depth < 8 && directory is not null; depth++, directory = directory.Parent)
            {
                if (directory.GetFiles("*.sln").Length > 0 || directory.GetFiles("*.slnx").Length > 0)
                {
                    return Path.Combine(directory.FullName, FolderName);
                }
            }
        }
        catch (Exception)
        {
            // 忽略
        }

        return null;
    }

    /// <summary>探测目录是否可写（只创建目标目录）。</summary>
    private static bool CanWrite(string directory)
    {
        try
        {
            Directory.CreateDirectory(directory);
            var probe = Path.Combine(directory, ".write-probe");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
