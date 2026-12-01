// ********************************************
//  ClassName：       IRealtimeQuoteSource.cs
//  CreateTime：      2026-11-30  20:58
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  01:12
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Data.Realtime;

/// <summary>实时行情数据源：一次请求批量拉取多个标的的最新价。</summary>
public interface IRealtimeQuoteSource
{
    /// <summary>平台标识，用于配置与展示。</summary>
    string Id { get; }

    /// <summary>平台名称。</summary>
    string Name { get; }

    /// <summary>批量抓取实时报价；失败时在 <see cref="RealtimeQuoteFetch.Error"/> 里说明原因。</summary>
    Task<RealtimeQuoteFetch> FetchAsync(IReadOnlyList<SymbolInfo> symbols, CancellationToken cancellationToken);
}
