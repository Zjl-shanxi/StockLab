// ********************************************
//  ClassName：       IBarSource.cs
//  CreateTime：      2026-11-30  16:22
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  16:22
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Data;

/// <summary>数据源偏好。</summary>
public enum DataSourceMode
{
    /// <summary>在线源优先，失败自动回退离线演示数据。</summary>
    Auto = 0,

    /// <summary>只允许在线源。</summary>
    Online = 1,

    /// <summary>只使用离线演示数据。</summary>
    Offline = 2,
}

/// <summary>一次行情加载的结果。</summary>
public sealed class MarketLoadResult
{
    public BarSeries Series { get; init; } = BarSeries.Empty;

    /// <summary>实际使用的数据源名称，用于界面展示。</summary>
    public string SourceName { get; init; } = string.Empty;

    public bool IsDemo { get; init; }

    /// <summary>降级原因，例如「腾讯行情超时，已切换东方财富」。</summary>
    public string? FallbackReason { get; set; }
}

/// <summary>
/// 行情数据源抽象。所有实现均返回按日期升序、已去重的前复权日线。
/// </summary>
public interface IBarSource
{
    /// <summary>数据源显示名称。</summary>
    string Name { get; }

    /// <summary>是否为离线数据源。</summary>
    bool IsOffline { get; }

    /// <summary>
    /// 拉取日线。
    /// </summary>
    /// <param name="symbol">标准化标的。</param>
    /// <param name="from">起始日期（含）。</param>
    /// <param name="to">截止日期（含）。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    Task<BarSeries> GetDailyBarsAsync(SymbolInfo symbol, DateTime from, DateTime to, CancellationToken cancellationToken = default);
}
