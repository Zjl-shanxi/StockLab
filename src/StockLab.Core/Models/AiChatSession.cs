// ********************************************
//  ClassName：       AiChatSession.cs
//  CreateTime：      2026-12-02  15:20
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  15:24
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Models;

/// <summary>对话中的一条消息。</summary>
public sealed class AiChatMessage
{
    /// <summary>角色：user / assistant / system。</summary>
    public string Role { get; set; } = "user";

    /// <summary>内容。</summary>
    public string Content { get; set; } = string.Empty;

    /// <summary>时间。</summary>
    public DateTime At { get; set; } = DateTime.Now;
}

/// <summary>一次 AI 对话（可多轮），可保存到本地历史。</summary>
public sealed class AiChatSession
{
    /// <summary>会话 Id。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];

    /// <summary>标题（取第一条用户消息前 20 字）。</summary>
    public string Title { get; set; } = "新对话";

    /// <summary>创建时间。</summary>
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    /// <summary>最近更新时间。</summary>
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    /// <summary>使用的服务商 Id。</summary>
    public string ProviderId { get; set; } = string.Empty;

    /// <summary>消息列表。</summary>
    public List<AiChatMessage> Messages { get; set; } = new();

    /// <summary>把快照上下文塞进首轮（后续轮次沿用历史）。</summary>
    public bool ContextInjected { get; set; }

    /// <summary>由首条用户消息生成标题。</summary>
    public void RefreshTitle()
    {
        var first = Messages.FirstOrDefault(m => m.Role == "user");
        if (first is null || string.IsNullOrWhiteSpace(first.Content))
        {
            return;
        }

        Title = first.Content.Length <= 20 ? first.Content : first.Content[..20] + "…";
    }
}
