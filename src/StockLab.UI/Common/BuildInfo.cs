// ********************************************
//  ClassName：       BuildInfo.cs
//  CreateTime：      2026-12-01  10:34
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  10:35
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Reflection;

namespace StockLab.UI.Common;

/// <summary>
/// 构建标识：把程序集写入时间显示在界面上，方便确认「当前跑的到底是不是刚编译的这一版」。
/// </summary>
public static class BuildInfo
{
    /// <summary>形如 BUILD 12-01 10:34。</summary>
    public static string Text { get; } = Create();

    private static string Create()
    {
        try
        {
            var location = typeof(BuildInfo).Assembly.Location;
            if (!string.IsNullOrEmpty(location) && File.Exists(location))
            {
                return "BUILD " + File.GetLastWriteTime(location).ToString("MM-dd HH:mm");
            }

            return "BUILD " + typeof(BuildInfo).Assembly.GetName().Version;
        }
        catch (Exception)
        {
            return "BUILD ?";
        }
    }
}
