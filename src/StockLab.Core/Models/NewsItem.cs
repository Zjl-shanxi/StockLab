// ********************************************
//  ClassName：       NewsItem.cs
//  CreateTime：      2026-12-02  12:20
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  12:24
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Models;

/// <summary>与某只标的相关的资讯 / 热点条目。</summary>
public sealed class NewsItem
{
    /// <summary>标题。</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>发布时间。</summary>
    public DateTime Time { get; init; }

    /// <summary>来源媒体。</summary>
    public string Media { get; init; } = string.Empty;

    /// <summary>原文链接。</summary>
    public string Url { get; init; } = string.Empty;

    /// <summary>摘要（去掉 HTML 标签后的正文片段）。</summary>
    public string Summary { get; init; } = string.Empty;
}
